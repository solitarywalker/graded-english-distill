#!/usr/bin/env bash
# Converts Hugging Face weights to .litertlm. It runs in a systemd scope capped at a share of the physical memory, so the PC does not freeze.
# The last stage of the unquantized export goes over 50 GB, so what goes over the cap is pushed to swap (MemorySwapMax is unlimited by default).
# Usage: ./convert.sh [weights (default work/hf/gemma-4-E4B-it)] [output (default work/out)]
#   1. export_hf writes an unquantized .litertlm (<output>/fp32/model.litertlm).
#      The quantization of export_hf (dynamic_wi4_afp32) broke the replies (writing thoughts on from <|channel>thought, repeating a sentence).
#   2. aeq quantizes it with gemma4_mixed48_hr (<output>/hr/): 8 bits for the per_layer layers, 4-bit channelwise for the rest,
#      with Hadamard rotation. The replies did not break.
#      gemma4_mixed48_b32 (blocks of 32) took about twice as long to load on a phone (about 24 seconds), because the blockwise
#      weights are converted at every start.
#   3. The model is rebuilt with prefer_activation_type: fp16 on prefill_decode (<output>/model.litertlm), as in the official model.
#      It made the phone GPU faster.
set -euo pipefail
cd "$(dirname "$0")"
export SRC="${1:-work/hf/gemma-4-E4B-it}" OUT="${2:-work/out}"
[ -f work/official-dump/LlmMetadataProto.pbtext ] || { echo "work/official-dump is missing. Run ./fetch.sh first." >&2; exit 1; }
swapon --show --noheadings | grep -q . || { echo "There is no swap. The last stage would run out of memory." >&2; exit 1; }
mkdir -p "$OUT"
exec systemd-run --user --scope --unit="graded-english-convert-$$" -p MemoryMax=80% -p MemoryHigh=75% \
  ./run.sh '
    set -euo pipefail
    cg=/sys/fs/cgroup$(cut -d: -f3 /proc/self/cgroup)
    start=$(date +%s)
    step() { echo "== $1 ($(( $(date +%s) - start )) s, memory.peak=$(cat $cg/memory.peak) memory.swap.peak=$(cat $cg/memory.swap.peak))"; }
    step export_hf
    work/venv/bin/litert-torch export_hf "$SRC" "$OUT/fp32" \
      --task=text_generation --externalize_embedder=True \
      --quantization_recipe=none --prefill_lengths=128,1024 --cache_length=32003 \
      --export_vision_encoder=False --export_audio_encoder=False --bundle_litert_lm=True \
      --use_v2=True --delete_in_memory_params=True \
      --litert_lm_llm_metadata_override=work/official-dump/LlmMetadataProto.pbtext
    step aeq
    mkdir -p "$OUT/hr"
    work/venv/bin/aeq --model_file "$OUT/fp32/model.litertlm" --recipe gemma4_mixed48_hr --output_dir "$OUT/hr" --overwrite_outputs
    step fp16
    q=$(ls "$OUT"/hr/*.litertlm | head -1)
    rm -rf "$OUT/hr-dump"
    work/venv/bin/litert-lm-peek --litertlm_file "$q" --dump_files_dir "$OUT/hr-dump"
    python3 - "$OUT/hr-dump/model.toml" <<PY
import sys
p = sys.argv[1]
s = open(p).read()
old = "[[section]]\nmodel_type = \"prefill_decode\""
assert old in s, "the prefill_decode section was not found"
s = s.replace(old, "[[section]]\nadditional_metadata = [\n  { key = \"prefer_activation_type\", value_type = \"String\", value = \"fp16\" },\n]\nmodel_type = \"prefill_decode\"")
open(p.replace("model.toml", "model-fp16.toml"), "w").write(s)
PY
    (cd "$OUT/hr-dump" && "$OLDPWD/work/venv/bin/litert-lm-builder" toml --path model-fp16.toml output --path "$OLDPWD/$OUT/model.litertlm")
    step done
    ls -l "$OUT/model.litertlm"
  '

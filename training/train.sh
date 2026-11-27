#!/usr/bin/env bash
# Trains E4B with LoRA on the made conversations, merges it into the original weights, and writes them to work/hf-<name>.
# Convert them with ./convert.sh work/hf-<name> work/out-<name>.
# Usage: ./train.sh <name> <conversation directory...>
set -euo pipefail
cd "$(dirname "$0")"
name=$1; shift
mkdir -p "work/train-$name"
python3 -I prepare.py "work/train-$name/data.jsonl" "$@"
./run.sh "
  set -euo pipefail
  # The NVIDIA driver libraries on NixOS (missing elsewhere, which does no harm)
  export LD_LIBRARY_PATH=/run/opengl-driver/lib
  work/train-venv/bin/python train.py work/train-$name/data.jsonl work/train-$name/lora
  work/train-venv/bin/python merge.py work/train-$name/lora work/hf-$name
"

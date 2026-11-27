#!/usr/bin/env bash
# Downloads the original weights (google/gemma-4-E4B-it on Hugging Face, at a fixed revision) into work/hf,
# and dumps the metadata of the official .litertlm into work/official-dump, so the converted model uses the same settings.
# Usage: ./fetch.sh <the official gemma-4-E4B-it.litertlm>
set -euo pipefail
cd "$(dirname "$0")"
official=$(realpath "$1")
revision=4ecc2ba63bcac23ba4a767fc87025b1450f84c9c
hf download google/gemma-4-E4B-it --revision "$revision" --local-dir work/hf/gemma-4-E4B-it
rm -rf work/official-dump
./run.sh "work/venv/bin/litert-lm-peek --litertlm_file '$official' --dump_files_dir work/official-dump"

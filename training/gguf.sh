#!/usr/bin/env bash
# Converts Hugging Face weights to a Q4_0 GGUF for llama.cpp, to measure them with llama-server.
# Convert both the original and the trained weights with it, so that they are quantized in the same way
# (the ggml-org GGUF of the original model keeps other tensors in Q8_0).
# It uses convert_hf_to_gguf.py of llama.cpp at the commit of the llama-server it was checked with, and llama-quantize from PATH.
# Usage: ./gguf.sh <weights (such as work/hf-stage1)> <output .gguf>
set -euo pipefail
cd "$(dirname "$0")"
src=$1 out=$2
commit=620d222
if [ ! -d work/llama.cpp ]; then
  git clone --quiet --filter=blob:none https://github.com/ggml-org/llama.cpp work/llama.cpp
fi
git -C work/llama.cpp checkout --quiet "$commit"
./run.sh "work/train-venv/bin/python work/llama.cpp/convert_hf_to_gguf.py '$src' --outtype bf16 --outfile '$out.bf16.gguf'"
llama-quantize "$out.bf16.gguf" "$out" Q4_0
rm "$out.bf16.gguf"
ls -l "$out"

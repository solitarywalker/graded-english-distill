#!/usr/bin/env bash
# Makes the training venv in work/train-venv. It is separate from the conversion venv because their transformers versions differ.
# The versions are the ones that trained Gemma 4 E4B. torch is the CUDA 13.0 wheel, for an RTX 5080 (sm_120).
set -euo pipefail
cd "$(dirname "$0")"
./run.sh '
  set -euo pipefail
  export UV_CACHE_DIR="$PWD/work/uv-cache"
  uv venv --python python3.12 work/train-venv
  uv pip install --python work/train-venv/bin/python \
    --index-url https://pypi.org/simple --extra-index-url https://download.pytorch.org/whl/cu130 \
    --index-strategy unsafe-best-match \
    torch==2.14.1+cu130 torchvision==0.29.2 unsloth==2026.11.12 unsloth-zoo==2026.11.12 \
    transformers==5.17.0 peft==0.22.0 trl==1.15.0 bitsandbytes==0.50.2
'

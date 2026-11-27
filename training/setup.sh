#!/usr/bin/env bash
# Makes the conversion venv in work/venv (and, on NixOS, builds the FHS environment first).
# The versions are the ones that worked together with litert-torch 0.10.0:
# - tf-nightly 2.23.0.dev20261019: the day before 0.10.0 came out. Newer ones cannot read the exported MLIR (BlockScalingConfigAttr).
# - jax and jaxlib 0.11.2: from 0.12, erf uses fma, which the older StableHLO cannot export (vhlo.fma_v1).
# - litert-lm-builder 0.18.1: 0.19 lacks TfLiteModelType, which litert-torch 0.10.0 uses.
set -euo pipefail
cd "$(dirname "$0")"
if command -v nix-build >/dev/null; then
  nix-build --impure fhs.nix -o fhs
fi
mkdir -p work
./run.sh '
  set -euo pipefail
  export UV_CACHE_DIR="$PWD/work/uv-cache"
  uv venv --python python3.12 work/venv
  uv pip install --python work/venv/bin/python \
    --index-url https://pypi.org/simple --extra-index-url https://download.pytorch.org/whl/cpu \
    --index-strategy unsafe-best-match \
    torch==2.13.0+cpu transformers==5.24.1 \
    tf-nightly==2.23.0.dev20261019 jax==0.11.2 jaxlib==0.11.2 \
    litert-torch==0.10.0 litert-converter==0.5.0 ai-edge-litert==2.3.0 \
    ai-edge-quantizer==0.10.1 litert-lm-builder==0.18.1
'

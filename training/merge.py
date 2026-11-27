"""Merges the LoRA into the original bf16 weights on the CPU and writes them in a form convert.sh reads.

Usage: python merge.py <LoRA> <output> [original weights (default work/hf/gemma-4-E4B-it)]
  Training loads the weights in 4 bits, but the LoRA is merged into the unquantized original weights
  (merging into dequantized 4-bit weights would spread the quantization error over the whole model).
  The files other than the weights (config, tokenizer, template) are copied from the original.
"""
import shutil
import sys
from pathlib import Path

import torch
from peft import PeftModel
from safetensors import safe_open
from safetensors.torch import load_file, save_file
from transformers import AutoModelForImageTextToText

lora, out = sys.argv[1], Path(sys.argv[2])
src = Path(sys.argv[3] if len(sys.argv) > 3 else "work/hf/gemma-4-E4B-it")

model = AutoModelForImageTextToText.from_pretrained(src, dtype=torch.bfloat16, device_map="cpu")
model = PeftModel.from_pretrained(model, lora).merge_and_unload()
out.mkdir(parents=True, exist_ok=True)
model.save_pretrained(out, max_shard_size="50GB")
# The later layers reuse the KV of earlier layers, so transformers does not save their unused k_proj, v_proj, and k_norm.
# They are added back from the original, so the conversion reads the same set of weights as the original
merged = load_file(out / "model.safetensors")
with safe_open(src / "model.safetensors", "pt") as original:
    missing = [k for k in original.keys() if k not in merged]
    merged.update({k: original.get_tensor(k) for k in missing})
save_file(merged, out / "model.safetensors", metadata={"format": "pt"})
print(f"weights added back from the original: {len(missing)}")
for f in src.iterdir():
    if f.is_file() and f.suffix != ".safetensors" and f.name != "model.safetensors.index.json":
        shutil.copy2(f, out / f.name)
print(sorted(p.name for p in out.iterdir()))

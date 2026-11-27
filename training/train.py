"""Trains E4B with LoRA (Unsloth, loaded in 4 bits). Only the replies (the model turns) are trained.

Usage: python train.py <JSONL from prepare.py> <LoRA output> [original weights (default work/hf/gemma-4-E4B-it)]
"""
import sys

from unsloth import FastModel
from unsloth.chat_templates import train_on_responses_only
from datasets import load_dataset
from trl import SFTConfig, SFTTrainer

data, out = sys.argv[1], sys.argv[2]
src = sys.argv[3] if len(sys.argv) > 3 else "work/hf/gemma-4-E4B-it"

model, tokenizer = FastModel.from_pretrained(src, max_seq_length=4096, load_in_4bit=True)
model = FastModel.get_peft_model(
    model, finetune_vision_layers=False, finetune_language_layers=True,
    finetune_attention_modules=True, finetune_mlp_modules=True,
    r=16, lora_alpha=16, lora_dropout=0, bias="none", random_state=1)

# The tokenizer adds <bos>, so the one from the template is removed
dataset = load_dataset("json", data_files=data, split="train").map(lambda row: {
    "text": tokenizer.apply_chat_template(row["messages"], tokenize=False).removeprefix("<bos>")})

trainer = SFTTrainer(
    model=model, tokenizer=tokenizer, train_dataset=dataset,
    args=SFTConfig(
        dataset_text_field="text", per_device_train_batch_size=1, gradient_accumulation_steps=4,
        num_train_epochs=2, learning_rate=2e-4, warmup_steps=2, lr_scheduler_type="linear",
        optim="adamw_8bit", weight_decay=0.01, logging_steps=1, seed=1, output_dir=f"{out}/checkpoints",
        save_strategy="no", report_to="none"))
trainer = train_on_responses_only(trainer, instruction_part="<|turn>user\n", response_part="<|turn>model\n")
stats = trainer.train()
print(stats)
model.save_pretrained(out)
tokenizer.save_pretrained(out)

"""Turns the made conversations (<seed>.json from GradedEnglish.Distill) into training data: one JSON line of messages per conversation.

Usage: python prepare.py <output JSONL> <conversation directory...>
  - No system prompt: the model learns to speak within the range without being told to.
  - Each conversation is cut before the first teacher reply that still has words outside the range (remainingWords),
    together with the learner message it answers. A conversation with no reply left is skipped.
"""
import json
import sys
from pathlib import Path


def main(argv: list[str]) -> None:
    out, dirs = Path(argv[0]), [Path(d) for d in argv[1:]]
    conversations = replies = cut = skipped = 0
    with out.open("w") as w:
        for path in sorted(p for d in dirs for p in d.glob("*.json")):
            messages = []
            for message in json.loads(path.read_text())["messages"]:
                if message["role"] == "assistant" and message.get("remainingWords"):
                    messages.pop()
                    cut += 1
                    break
                messages.append({"role": message["role"], "content": message["content"]})
            if not any(m["role"] == "assistant" for m in messages):
                skipped += 1
                continue
            w.write(json.dumps({"messages": messages}) + "\n")
            conversations += 1
            replies += sum(m["role"] == "assistant" for m in messages)
    print(f"{conversations} conversations, {replies} replies ({cut} cut, {skipped} skipped) -> {out}")


if __name__ == "__main__":
    main(sys.argv[1:])

"""Counts the words outside the range in the teacher replies of made conversations (<seed>.json), for comparing models.

Usage: python report.py <conversation directory...>
  For each directory: the replies, the replies with words outside the range, those words per 100 words, and the most common ones.
  With --measure, remainingWords holds every word outside the range in the reply.
"""
import collections
import json
import re
import sys
from pathlib import Path


def main(dirs: list[str]) -> None:
    for d in dirs:
        replies = bad = words = 0
        found = collections.Counter()
        for path in sorted(Path(d).glob("*.json")):
            for m in json.loads(path.read_text())["messages"]:
                if m["role"] != "assistant":
                    continue
                replies += 1
                words += len(re.findall(r"[A-Za-z']+", m["content"]))
                bad += bool(m.get("remainingWords"))
                found.update(w.lower() for w in m.get("remainingWords", []))
        print(f"{d}: {replies} replies, {bad} with words outside the range ({100 * bad / max(replies, 1):.1f}%), "
              f"{100 * sum(found.values()) / max(words, 1):.2f} per 100 words, {words / max(replies, 1):.1f} words per reply")
        print("  " + ", ".join(f"{w} {c}" for w, c in found.most_common(20)))


if __name__ == "__main__":
    main(sys.argv[1:])

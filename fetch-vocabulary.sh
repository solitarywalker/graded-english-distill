#!/usr/bin/env bash
# Downloads the vocabulary data listed in vocabulary-files.txt into data/ and checks each file's SHA-256.
# Files that are already there are not downloaded again. Sources and licenses are in the README of the repository the files come from.
#
# Usage: ./fetch-vocabulary.sh
set -euo pipefail

root="$(cd "$(dirname "$0")" && pwd)"
manifest="$root/vocabulary-files.txt"
base="$(awk '$1 == "base" { print $2 }' "$manifest")"

# Download every missing file in one curl call, so the connection is reused
args=()
while read -r sha path; do
  if [ -f "$root/data/$path" ]; then
    echo "Already fetched: data/$path"
    continue
  fi

  mkdir -p "$(dirname "$root/data/$path")"
  args+=(-o "$root/data/$path.part" "$base/$path")
done < <(awk '$1 !~ /^#/ && $1 != "base" && NF == 2' "$manifest")

if [ ${#args[@]} -gt 0 ]; then
  echo "Downloading from $base"
  curl -sfL "${args[@]}"
fi

status=0
while read -r sha path; do
  part="$root/data/$path.part"
  if [ -f "$part" ]; then
    if [ "$(sha256sum "$part" | cut -d' ' -f1)" != "$sha" ]; then
      echo "The downloaded file does not match the list: data/$path (left as data/$path.part)" >&2
      status=1
      continue
    fi

    mv "$part" "$root/data/$path"
    echo "Fetched: data/$path"
  fi
done < <(awk '$1 !~ /^#/ && $1 != "base" && NF == 2' "$manifest")

exit $status

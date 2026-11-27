#!/usr/bin/env bash
# Runs a command line in the FHS environment when it was built (NixOS), or in bash otherwise.
# Usage: ./run.sh '<commands>'
set -euo pipefail
cd "$(dirname "$0")"
if [ -x fhs/bin/graded-english-fhs ]; then
  exec fhs/bin/graded-english-fhs -c "$1"
fi
exec bash -c "$1"

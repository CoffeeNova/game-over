#!/usr/bin/env bash
# Asks a cheap model which story to take next. MODEL overrides the model, for example MODEL=claude-agent/sonnet.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
# Git Bash on Windows would rewrite the "/next-story" argument into a file system path.
MSYS2_ARG_CONV_EXCL="*" opencode run -m "${MODEL:-claude-agent/haiku}" --title "Next story" "/next-story $*"

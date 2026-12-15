#!/usr/bin/env bash
# Asks a cheap model which story to take next. MODEL overrides the model, for example MODEL=claude-agent/sonnet.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
opencode run -m "${MODEL:-claude-agent/haiku}" --title "Next story" "Use the next-story skill. $*"

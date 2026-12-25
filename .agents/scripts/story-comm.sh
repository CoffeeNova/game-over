#!/usr/bin/env bash
# Message channel between the design session and the developer session of a story.
# Messages live in one file on the branch comm/<story-id>. The script never touches the working tree or the current branch.
#
#   story-comm.sh init <story-id> [--local]         create the branch with an empty file
#   story-comm.sh send <story-id> <role> <kind>     append a message read from stdin, push
#   story-comm.sh wait <story-id> <role> [seconds]  wait for a message from the other role, print unread messages
#
# role: designer | developer. kind: ready | questions | answers | done.
# wait exits 0 with the unread messages, 2 on timeout (run it again), 1 on error.
# --local keeps the channel in this clone and never pushes: both sessions must use this clone or its worktrees.
# send and wait find a local channel on their own.
set -euo pipefail

readonly FILE="communication.md"
readonly POLL_SECONDS=10
readonly PUSH_ATTEMPTS=5

fail() { echo "story-comm: $*" >&2; exit 1; }

[[ $# -ge 2 ]] || fail "usage: story-comm.sh init|send|wait <story-id> ..."
command="$1"
story="${2,,}"
branch="comm/$story"
remote_ref="refs/remotes/origin/$branch"
local_ref="refs/heads/$branch"

# Without --local the script never creates the local branch, so its existence marks a local channel.
is_local() { git show-ref --verify --quiet "$local_ref"; }

fetch_tip() {
  if is_local; then
    git rev-parse "$local_ref"
    return
  fi
  git fetch --quiet origin "+refs/heads/$branch:$remote_ref" 2>/dev/null || true
  git rev-parse -q --verify "$remote_ref" || true
}

commit_file() {
  local content="$1" parent="$2" message="$3" blob tree args=()
  blob=$(printf '%s' "$content" | git hash-object -w --stdin)
  tree=$(printf '100644 blob %s\t%s\n' "$blob" "$FILE" | git mktree)
  [[ -n "$parent" ]] && args=(-p "$parent")
  git commit-tree "$tree" "${args[@]}" -m "$message"
}

# Fails when another message arrived since $2 was read.
publish() {
  if is_local; then
    git update-ref "$local_ref" "$1" "$2" 2>/dev/null
  else
    git push --quiet origin "$1":"$local_ref" 2>/dev/null
  fi
}

last_role() { grep -E '^## M[0-9]+ ' <<<"$1" | tail -n 1 | awk '{print $3}' || true; }

unread() {
  awk -v me="$2" '/^## M[0-9]+ /{ skip = ($3 == me); if (skip) buf = "" } !skip { buf = buf $0 "\n" } END { printf "%s", buf }' <<<"$1"
}

init() {
  local mode="${3:-}"
  [[ -z "$mode" || "$mode" == --local ]] || fail "unknown option $mode"
  [[ -z "$(fetch_tip)" ]] || fail "branch $branch already exists"
  if [[ "$mode" == --local ]]; then
    git update-ref "$local_ref" "$(commit_file '' '' "chore: Open $story communication")" ''
    echo "created local $branch"
    return
  fi
  git push --quiet origin "$(commit_file '' '' "chore: Open $story communication")":"refs/heads/$branch"
  echo "created $branch"
}

send() {
  local role="${3:-}" kind="${4:-}" body tip old count content attempt
  [[ "$role" == designer || "$role" == developer ]] || fail "role must be designer or developer"
  [[ "$kind" =~ ^(ready|questions|answers|done)$ ]] || fail "kind must be ready, questions, answers, or done"
  body=$(cat)
  for ((attempt = 1; attempt <= PUSH_ATTEMPTS; attempt++)); do
    tip=$(fetch_tip)
    [[ -n "$tip" ]] || fail "branch $branch does not exist: the design session runs init first"
    old=$(git show "$tip:$FILE")
    count=$(grep -cE '^## M[0-9]+ ' <<<"$old" || true)
    content="$old"
    [[ -z "$old" ]] || content+=$'\n\n'
    content+="## M$((count + 1)) $role $kind $(date -u +%Y-%m-%dT%H:%MZ)"$'\n\n'"$body"$'\n'
    if publish "$(commit_file "$content" "$tip" "chore: $role $kind $story")" "$tip"; then
      echo "sent M$((count + 1)) $role $kind"
      return
    fi
  done
  fail "push rejected $PUSH_ATTEMPTS times"
}

wait_for_message() {
  local role="${3:-}" limit="${4:-90}" deadline tip content last
  [[ "$role" == designer || "$role" == developer ]] || fail "role must be designer or developer"
  deadline=$((SECONDS + limit))
  while true; do
    tip=$(fetch_tip)
    if [[ -n "$tip" ]]; then
      content=$(git show "$tip:$FILE")
      last=$(last_role "$content")
      if [[ -n "$last" && "$last" != "$role" ]]; then
        unread "$content" "$role"
        return 0
      fi
    fi
    ((SECONDS + POLL_SECONDS < deadline)) || exit 2
    sleep "$POLL_SECONDS"
  done
}

case "$command" in
  init) init "$@" ;;
  send) send "$@" ;;
  wait) wait_for_message "$@" ;;
  *) fail "unknown command $command" ;;
esac

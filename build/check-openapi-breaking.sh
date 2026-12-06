#!/usr/bin/env bash
# Fails when the committed OpenAPI document has breaking changes against a base ref (ADR-0017).
# Usage: build/check-openapi-breaking.sh <base-ref>   (for example origin/main)
# Environment:
#   API_BREAKING_APPROVED=true  breaking changes are reported but pass (pull request label api-breaking-approved)
#   GITHUB_STEP_SUMMARY         optional file that receives a Markdown summary
# Needs oasdiff on PATH. build/openapi-severity-levels.txt raises the removal of an optional response property to an
# error, so every removed field fails.
set -euo pipefail

document=src/server/host/openapi/gameover-api-v1.json
severity_levels=build/openapi-severity-levels.txt
base_ref=${1:?Usage: $0 <base-ref>}
summary=${GITHUB_STEP_SUMMARY:-/dev/null}

if ! git rev-parse --verify --quiet "$base_ref^{commit}" > /dev/null; then
    echo "Base ref '$base_ref' not found. Fetch it first (git fetch origin)." >&2
    exit 2
fi

base_document=$(mktemp)
trap 'rm -f "$base_document"' EXIT

if ! git cat-file -e "$base_ref:$document" 2> /dev/null; then
    echo "No OpenAPI document on $base_ref; nothing to compare." | tee -a "$summary"
    exit 0
fi
git show "$base_ref:$document" > "$base_document"

# Without --fail-on, oasdiff exits non-zero only when it cannot read a document; that never counts as approved.
report=$(oasdiff breaking "$base_document" "$document" --severity-levels "$severity_levels")
changelog=$(oasdiff changelog "$base_document" "$document" --severity-levels "$severity_levels" --format markdown)
echo "$report"
{
    echo "## API contract against $base_ref"
    echo
    echo "$changelog"
    echo
} >> "$summary"

if oasdiff breaking "$base_document" "$document" --severity-levels "$severity_levels" --fail-on ERR > /dev/null; then
    echo "No breaking changes." | tee -a "$summary"
    exit 0
fi

if [[ ${API_BREAKING_APPROVED:-false} == true ]]; then
    echo "Breaking changes approved with the label api-breaking-approved." | tee -a "$summary"
    exit 0
fi

message="Breaking changes in /api/v1. Make the change additive, add /api/v2, or get the owner's approval (label api-breaking-approved)."
echo "$message" | tee -a "$summary" >&2
exit 1

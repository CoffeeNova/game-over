---
name: review-loop
description: Use when the owner asks to run review and fix rounds on a GitHub pull request of this repository with subagents. The owner passes the PR URL or number.
disable-model-invocation: true
---

# Review loop

You run review rounds on a pull request until the owner stops them. Each round a fresh reviewer subagent reviews the PR with the `pr-review` skill, and a fixer subagent addresses the review with the `pr-feedback` skill. You never review or fix code yourself: you dispatch, show the owner the results, and post to GitHub after the owner's explicit yes in every round.

Input: a PR URL or number. Without one, use `gh pr view --json number` for the current branch. Extra text from the owner is a focus for the reviewer; pass it on. Talk to the owner in the language they write in.

## Models

- Reviewer: the strongest Claude Opus available (in OpenCode `claude-agent/opus`). This deliberately overrides the user-level default of cheaper subagents: review quality is the reason this subagent exists. If no Opus model is available, stop and ask the owner which model to use.
- Fixer: a mid-tier model (in OpenCode `claude-agent/sonnet`).
- Always pass the model explicitly; never let a subagent inherit yours.

## Set up

1. `gh pr view <n> --json number,url,headRefName,headRefOid,state`. Stop if the PR is not open.
2. The PR branch must be checked out locally (the fixer commits there) and in sync with the remote: `git status -sb`. If another branch is checked out with uncommitted changes, or the local branch is behind or ahead of the remote, stop and tell the owner.
3. Note the session scratch directory: the subagents write their files there.

## Round

### 1. Review

Dispatch a new reviewer subagent every round, never continue an old one: a fresh context is the point of the loop. Prompt:

> Use the `pr-review` skill from `.agents/skills/pr-review/SKILL.md` on PR <n> of this repository. <owner's focus, if any>. Follow steps 1 to 7 and step 8.1 (the draft) and 8.3 (the payload). Do not ask anyone for confirmation and do not post: write the payload, with every inline `line` already checked against the diff hunks, to `<scratch>/review-round-<k>.json` and return the full draft (Sources, inline comments grouped by file with `path:line`, review body) as your answer.

### 2. Confirm and post the review

Show the owner the reviewer's draft as it is, with the number of findings by severity. Stop and wait.

- The owner edits or removes findings: apply that to the payload file.
- The owner rejects the whole draft: post nothing and ask whether to run another review round or stop.
- After an explicit yes: post it as `pr-review` step 8.4 says (`gh api 'repos/{owner}/{repo}/pulls/<n>/reviews' --method POST --input <payload file>`), including its handling of a 422. Report the review URL.

If the posted review has no inline findings and no findings outside the diff, the loop is done: go to Finish.

### 3. Fix

Dispatch a fixer subagent. Prompt:

> Use the `pr-feedback` skill from `.agents/skills/pr-feedback/SKILL.md` on PR <n> of this repository. Follow steps 1 to 4: fix, run the checks, commit, do not push. Do not post replies and do not resolve threads. Instead, write `<scratch>/feedback-round-<k>.json`, an array with one entry per comment you handled: `{"kind":"inline"|"review-body"|"issue","commentId":<id or null>,"threadId":"<GraphQL thread id or null>","resolve":true|false,"body":"<reply text>"}`, following step 5 for the reply texts and for when a thread may be resolved. Return the step 6 report as your answer.

### 4. Confirm, push, and post the replies

Show the owner the fixer's report: the table of comments with their outcome, the checks and results, and the commits (`git log --oneline origin/<headRefName>..HEAD`). Stop and wait.

After an explicit yes:

1. Push, or let the owner push if they say so: `git push`. Replies name commit SHAs, so the commits must be on GitHub before the replies.
2. Post every reply from the feedback file: inline replies with `gh api 'repos/{owner}/{repo}/pulls/<n>/comments/<commentId>/replies' --method POST -F body=@<file>`, review-body and issue replies with `gh pr comment <n> --body-file <file>`. Write each body to its own file in the scratch directory first.
3. Resolve the threads marked `resolve: true` with the GraphQL mutation from `pr-feedback` step 5.

If the owner says no, ask what to change: they may give the fixer instructions (dispatch it again with them) or stop the loop.

### 5. Next round

Start the next round with a new reviewer. After the third round, ask the owner whether to continue.

## Finish

Report a table of rounds: round, findings by severity, outcome (fixed, argued, answered, asked), commits, review URL. Then the threads still open, with a link each, and the rule gaps the reviewers proposed, as pending for the owner. Do not edit `.agents/` or ADRs for those gaps unless the owner asks.

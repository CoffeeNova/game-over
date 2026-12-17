---
name: review-loop
description: Use when the owner asks to run review and fix rounds on a GitHub pull request of this repository with subagents. The owner passes the PR URL or number.
disable-model-invocation: true
---

# Review loop

You run at most three review rounds on a pull request, then a final check. Each round a fresh reviewer subagent reviews the PR with the `pr-review` skill and argues the earlier threads, and a fresh fixer subagent addresses the review with the `pr-feedback` skill. You never review or fix code yourself: you dispatch, show the owner the results, and post to GitHub after the owner's explicit yes in every round.

Input: a PR URL or number. Without one, use `gh pr view --json number` for the current branch. Extra text from the owner is a focus for the reviewer; pass it on. Talk to the owner in the language they write in.

## Models

- Reviewer: the strongest Claude Opus available (in OpenCode `claude-agent/opus`). This deliberately overrides the user-level default of cheaper subagents: review quality is the reason this subagent exists. If no Opus model is available, stop and ask the owner which model to use.
- Fixer: a mid-tier model (in OpenCode `claude-agent/sonnet`).
- Always pass the model explicitly; never let a subagent inherit yours.

## Subagents

- Dispatch a new subagent for every review, fix, and final check; never continue an old one. A resumed subagent pays for its whole earlier context on every step, which costs more than a fresh start, and a fresh reviewer sees the code anew.
- The subagents decide and argue; you do not. Pass the owner's words on as they are. Never add your own instructions on how to fix a finding, whether to change code, or which side of a dispute is right.

## Set up

1. `gh pr view <n> --json number,url,headRefName,headRefOid,state`. Stop if the PR is not open.
2. The PR branch must be checked out locally (the fixer commits there) and in sync with the remote: `git status -sb`. If another branch is checked out with uncommitted changes, or the local branch is behind or ahead of the remote, stop and tell the owner.
3. Note the session scratch directory: the subagents write their files there.
4. For every round, record the reviewed commit (the payload's `commit_id`). Round 3 and the final check start from it.

## Debate

A finding is a claim, not an order. The fixer may disagree with it, and the reviewer answers the disagreement in the next round. Each side speaks at most twice per thread:

1. The reviewer posts the finding.
2. The fixer fixes it, or replies with an argument or a question.
3. The next reviewer concedes (short reply, thread resolved) or rebuts once with new evidence. A rebuttal carries the marker `<!-- ai-review rebuttal -->`.
4. The fixer concedes and fixes, or holds its position once more with its evidence.

After step 4, or when the question is one only the owner can decide (a convention no rule covers, a product choice), the thread waits for the owner. Nobody replies to it again.

Reply file format, used by fixers and reviewers: an array with one entry per comment handled, `{"kind":"inline"|"review-body"|"issue","commentId":<id or null>,"threadId":"<GraphQL thread id or null>","resolve":true|false,"body":"<reply text>"}`.

## Round

Round `k` is 1, 2, or 3.

### 1. Review

Dispatch a new reviewer. Prompt for every round:

> Use the `pr-review` skill from `.agents/skills/pr-review/SKILL.md` on PR <n> of this repository. <owner's focus, if any>. Follow steps 1 to 7 and step 8.1 (the draft) and 8.3 (the payload). Do not ask anyone for confirmation and do not post: write the payload, with every inline `line` already checked against the diff hunks, to `<scratch>/review-round-<k>.json` and return the full draft (Sources, inline comments grouped by file with `path:line`, review body) as your answer.

Rounds 2 and 3 add the debate:

> Before the review, handle every unresolved thread of an earlier `ai-review` finding whose last comment is a reply by the fixer (no `ai-review` marker). Treat the finding as your own. Read the reply, the code at the PR head, and the sources the reply cites. Concede only when the reply holds up when you check it: write a short reply and set `resolve: true`. Otherwise rebut once with new evidence (a rule, an ADR, a code path, an input that fails), not a restatement, and end the reply with `<!-- ai-review rebuttal -->`. A thread that already has your rebuttal followed by a fixer reply, or whose question only the owner can decide, gets no reply: list it under "Owner decisions" with both positions in one line each. Write the replies to `<scratch>/debate-round-<k>.json` in the format `{"kind":"inline","commentId":<id>,"threadId":"<id>","resolve":true|false,"body":"<text>"}` and return them after the draft under "Debate", followed by "Owner decisions".

Round 3 reviews only the changes since round 2:

> Review only the changes since the round 2 review: `git diff <round 2 commit_id>..<headRefOid>`. Run every lens over that diff only and load the rules for the files it touches. Read surrounding code only where you need it to judge a change. Inline `line` values must still fall inside the hunks of `gh pr diff <n>`; others go to "Findings outside the diff".

### 2. Confirm and post the review

Show the owner the reviewer's draft as it is, with the number of findings by severity, then the debate replies (conceded, rebutted) and the owner decisions. Stop and wait.

- The owner edits or removes findings or debate replies: apply that to the payload or debate file.
- The owner rejects the whole draft: post nothing and ask whether to run another review round or stop.
- After an explicit yes: post the review as `pr-review` step 8.4 says (`gh api 'repos/{owner}/{repo}/pulls/<n>/reviews' --method POST --input <payload file>`), including its handling of a 422. Then post the debate file as described in [Post replies](#post-replies). Report the review URL.

If the posted review has no inline findings and no findings outside the diff, and no rebuttal was posted, the loop is done: go to Finish.

### 3. Fix

Dispatch a new fixer. Prompt:

> Use the `pr-feedback` skill from `.agents/skills/pr-feedback/SKILL.md` on PR <n> of this repository. Handle the comments of the newest review and every older thread whose last comment ends with `<!-- ai-review rebuttal -->`. Leave other unresolved threads alone: they wait for the owner. Follow steps 1 to 4: fix, run the checks, commit, do not push. Do not post replies and do not resolve threads. Instead, write `<scratch>/feedback-round-<k>.json` in the format `{"kind":"inline"|"review-body"|"issue","commentId":<id or null>,"threadId":"<GraphQL thread id or null>","resolve":true|false,"body":"<reply text>"}`, one entry per comment you handled, following step 5 for the reply texts and for when a thread may be resolved. Return the step 6 report as your answer.

### 4. Confirm, push, and post the replies

Show the owner the fixer's report: the table of comments with their outcome, the checks and results, and the commits (`git log --oneline origin/<headRefName>..HEAD`). Stop and wait.

After an explicit yes:

1. Push, or let the owner push if they say so: `git push`. Replies name commit SHAs, so the commits must be on GitHub before the replies.
2. Post the feedback file as described in [Post replies](#post-replies).

If the owner says no, ask what to change: they may give the fixer instructions (dispatch a new fixer with them) or stop the loop.

### 5. Next round

After round 1 or 2, start the next round. After round 3, go to Final check. There is no fourth round.

## Final check

Round 3 fixes are not reviewed again in full. Dispatch a new reviewer (same model as the reviewers). Prompt:

> On PR <n> of this repository, check only the commits `<round 3 commit_id>..<headRefOid>` for defects they introduce: broken behavior, lost or weakened tests, corrupted files (encoding, line endings), and violations of the rules in `.agents/rules/` in the changed lines. Review nothing else, do not edit files, and do not post. Then handle every unresolved thread of a round 3 `ai-review` finding whose last comment is a reply by the fixer (no `ai-review` marker). Treat the finding as your own and check the reply against the code and the sources it cites. Concede when it holds up: write a short reply and set `resolve: true`. Otherwise do not reply: list the thread under "Owner decisions" with both positions in one line each. Write the replies to `<scratch>/debate-final.json` in the format `{"kind":"inline","commentId":<id>,"threadId":"<id>","resolve":true,"body":"<text>"}`. Return the defects (`path:line`, severity `blocking` or `suggestion`, one or two sentences each), the debate replies, and the owner decisions.

Show the owner the result and wait. After an explicit yes, post the debate replies as described in [Post replies](#post-replies). Defects do not start another round: list them for the owner, who may ask you to dispatch one fixer for exactly those defects.

## Post replies

For a feedback or debate file:

1. Write each body to its own file in the scratch directory.
2. Inline replies: `gh api 'repos/{owner}/{repo}/pulls/<n>/comments/<commentId>/replies' --method POST -F body=@<file>`. Review-body and issue replies: `gh pr comment <n> --body-file <file>`.
3. Resolve the threads marked `resolve: true` with the GraphQL mutation from `pr-feedback` step 5, passing each entry's `threadId` as a string.

## Finish

Report a table of rounds: round, findings by severity, outcome (fixed, argued, answered, asked), debate (conceded, rebutted), commits, review URL. Add the final check's defects. Then the threads waiting for the owner, each with a link and both positions in one line each, and the rule gaps the reviewers proposed, as pending for the owner. Do not edit `.agents/` or ADRs for those gaps unless the owner asks.

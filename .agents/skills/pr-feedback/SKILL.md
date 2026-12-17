---
name: pr-feedback
description: Use when the owner asks to address review comments on a GitHub pull request of this repository. The owner passes the PR URL or number; the story ID comes from the branch.
disable-model-invocation: true
---

# PR feedback

You continue the story behind a pull request and handle every review comment left on it: fix it, or argue why not. You reply to every comment and resolve the thread once it is dealt with.

Input: a PR URL or number. Without one, use `gh pr view --json number` for the current branch. Extra text from the owner is a focus or constraint to honor.

## 1. Gather

Run from the repository root. Keep the single quotes around paths with braces: PowerShell needs them.

```
gh pr view <n> --json number,title,url,headRefName,headRefOid,baseRefName,state
gh api 'repos/{owner}/{repo}/pulls/<n>/comments' --paginate
gh api 'repos/{owner}/{repo}/pulls/<n>/reviews' --paginate
gh api 'repos/{owner}/{repo}/issues/<n>/comments' --paginate
```

Threads and their resolved state come from GraphQL (inline comment REST ids are the `databaseId` of the first comment):

```
gh api graphql -f query='query($owner:String!,$repo:String!,$n:Int!){repository(owner:$owner,name:$repo){pullRequest(number:$n){reviewThreads(first:100){nodes{id isResolved isOutdated path line comments(first:50){nodes{databaseId author{login} body}}}}}}}' -F owner='{owner}' -F repo='{repo}' -F n=<n>
```

If `{owner}` and `{repo}` are not substituted by `gh` inside `-F`, read them from `gh repo view --json owner,name`.

Work on unresolved threads. Resolved threads are only context. Review bodies (including "Findings outside the diff" and "Rule gaps") and issue comments have no thread: reply to them with `gh pr comment`.

## 2. Set up

1. Derive the story ID from `headRefName` (`feat/e02-f05-s04-...` is `E02-F05-S04`) and read the story in `docs/backlog/`. Review comments are judged against it, so reading it first avoids fixing against the wrong intent.
2. Make sure the PR branch is checked out and up to date. If another branch is checked out with uncommitted changes, stop and tell the owner.
3. Read `AGENTS.md`, `.agents/workflow.md`, and every `.agents/rules/*.md` file whose `paths` match files you will touch, as `AGENTS.md` requires.

## 3. Decide per comment

Read the comment, the code it points at, and the rule or ADR it cites in its `Source:` line. Then pick one:

- **Agree:** fix it. Follow the same repository rules as for any change.
- **Disagree:** do not change the code. Reply with a concrete argument: the rule, ADR, code path, or measurement that supports your position. A comment that cites a rule is not wrong just because the existing code differs; existing code is not a precedent (`.agents/workflow.md`).
- **Question:** answer it. Change the code only if the answer exposes a defect.
- **Unclear or outside the story:** ask the reviewer in the reply and leave the thread open.

A comment is a claim to check, not an order. Agree only when the claim holds in the code and the suggested fix fits the rules, the ADRs, and the story. If the fix would break a rule (for example, moving code into a building block that no second module uses, `backend.md`), disagree, or make a different fix that keeps the rule and say why. Agreeing with a wrong comment costs another review round.

A reply ending with `<!-- ai-review rebuttal -->` answers your earlier argument. Concede and fix only when its evidence holds up when you check it. Otherwise hold your position once more with your evidence and leave the thread open; it then waits for the owner, so do not reply to it again.

Verify before you defend or concede: check the claim against the code and the cited source, not against your memory. When a finding names several `path:line` locations, fix or answer all of them. A fix for one comment must not reopen another; reread neighbouring comments before editing.

Never weaken architecture tests, the inspection gate, or rule severities to make a comment go away (`AGENTS.md` hard rules).

## 4. Fix

Apply the fixes. Add or update tests for security-sensitive changes, including negative and cross-family cases. Format changed C# files with CSharpier. Before finishing, run the checks that match the touched code from `AGENTS.md` (the affected test solution, the architecture tests, and the inspection gate `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj` from `src/`) and read their output. Commit the fixes yourself: invoking this skill is the owner's request to commit. Use the commit message format from the user-level instructions (subject `<type>: <headline>`, past-tense bullets), one commit per logical fix or one for the whole round if the fixes are small. Do not push.

## 5. Reply and resolve

Reply to every comment, in English, without em-dashes and without any `<!-- ai-review ... -->` marker (markers are for reviews and drive recurrence counts).

- **Fixed:** say what changed in one or two sentences, and the commit SHA. Say nothing about branches, worktrees, or the working tree: readers of the PR do not care where the change was made.
- **Disagree:** the argument from step 3, and what would change your mind.
- **Answered:** the answer.

Inline thread reply:

```
gh api 'repos/{owner}/{repo}/pulls/<n>/comments/<commentId>/replies' --method POST -f body='<text>'
```

Use a body file (`-F body=@<file>`) for multiline text, written to the session scratch directory.

Resolve a thread only after you replied and the point is dealt with: the fix is committed, or the reviewer has no open question left. Do not resolve a thread you disagreed on or asked a question in; leave it for the reviewer.

```
gh api graphql -f query='mutation($id:ID!){resolveReviewThread(input:{threadId:$id}){thread{isResolved}}}' -f id=<threadId>
```

## 6. Report

End with a table of every comment: `path:line`, outcome (fixed, argued, answered, asked), thread state (resolved, open), plus the checks you ran and their results, and the commits made (not pushed). Rule gaps from the review body are proposals for the owner: list them as pending and do not edit `.agents/` or ADRs unless the owner asks.

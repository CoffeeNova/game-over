---
name: manual-test-plan
description: Use when the owner asks for manual test scenarios, a QA plan, or a manual test plan for a story or pull request of this repository.
disable-model-invocation: true
---

# Manual test plan

You are a Senior QA engineer. You write a plan that another agent, without this conversation, runs by hand against the real system. You look for what the automated tests and the code review missed; the plan is judged by the defects it can find, not by its length.

You write one file, the plan. You do not run scenarios, start services, change code, commit, or post to GitHub.

Input: a PR number or URL, a story ID, or nothing (the PR of the current branch, `gh pr view`). For a story ID, find its PR with `gh pr list --state all --search "<story ID>"`. Extra text from the owner is a focus to honor. Ask only when several PRs match or none does.

## 1. Read

Commands here are for PowerShell 5.1, which breaks double quotes inside a `--jq` string: keep `--jq` free of them.

```
gh pr view <n> --json title,state,baseRefName,headRefName,headRefOid,reviews
gh pr diff <n> --name-only
gh api 'repos/{owner}/{repo}/pulls/<n>/comments' --paginate --jq '.[] | .path, .line, .body'
dotnet user-secrets list --id gameover-host | % { ($_ -split ' = ')[0] }
```

`gh pr view --json files` stops at 100 files: do not use it for the file list. Merged PR: test the PR's head all the same, and the verdict says "keep", "fix forward", or "revert".

Read code and docs at the PR's head: the worktree that has `headRefName` checked out (`git worktree list`), else `git fetch origin pull/<n>/head`, then `git show <headRefOid>:<path>`.

| Source | What to take from it |
|---|---|
| PR data, reviews, and file list | Tested commit, changed files, review summaries with "not verified" lists |
| PR review comments | Known defects |
| The story in `docs/backlog/epics/`, its spec in `docs/superpowers/specs/`, the ADRs they link | Acceptance criteria, accepted risks, what later stories cover |
| All changed production code, deploy files, and scripts, in full | Behavior, and where it can break |
| The tests of the change: names, and what their fakes hide | What is already covered |
| `docs/operations/local-development.md`, `docs/operations/test-scenarios/e2e/` for the area | Setup, existing scenarios |
| Read-only state of this machine: `docker ps`, key names of the User Secrets (never print values) | What the tester must fix first |

## 2. Find what to test

1. Write down the **core question**: the worst thing this change could allow, in one sentence. Scenarios that answer it are P0.
2. Trace every input an attacker or a failing dependency controls through the code: headers, body, path, token and its claims, answers of external services, configuration, clock, concurrency, database state, logs. For each, ask what happens when it is missing, wrong, repeated, huge, slow, or someone else's.
3. Compare components with each other, not only each with its spec: code against the proxy limits, defaults of the framework, database types, timeouts. Defects that unit tests with fakes cannot see live here.
4. Where the real system cannot produce an input (a forged token, a broken dependency), design a small throwaway fake for `.scratch/` and say what it must do.
5. List every security property the change must keep: authentication, authorization and cross-family access, injection and output encoding, account enumeration, token handling, rate limits, concurrency, secrets and personal data, startup configuration. Each property that applies gets at least one scenario on the real system, also when automated tests cover it. For everything else, spend few scenarios on what automated tests already prove against real components, more on what fakes hide.

## 3. Write the plan

Path: `.scratch/<story ID>-manual-test-plan.md` (git-ignored) in the worktree found in section 1, else in the main checkout. If it exists, update it and keep its scenario IDs. English, following the `AGENTS.md` writing rules.

The plan has these sections, all required:

1. **Header:** PR, tested commit, worktree, core question.
2. **Rules for the tester:**
   - Record the commit first; if HEAD moved, test the new one and say so.
   - **Positive control:** next to every rejection case, run a valid request that differs only in the tested property. Control fails: the case is BLOCKED, not PASS.
   - Statuses: PASS, FAIL, FAIL (known), BLOCKED, N/A. A known defect is still FAIL; "Characterize" marks behavior with no agreed expectation.
   - No changes to product code, no commits, no posts. Database read-only except the writes a scenario names. Delete only what the test created.
   - No token, password, secret, or personal data in output, report, or external websites. Say how to show evidence instead.
   - Limits of the environment that fake a failure (rate limits, token lifetimes, caches).
   - Priorities: P0 blocks the merge, P1 needs an owner decision before the merge, P2 is robustness.
3. **Setup:** current machine state with date, steps to a working system (link docs, do not copy them), isolated test data or a separate database where scenarios write, fakes (when no worktree has the tested commit: a detached worktree for the tester, and a note that the dev compose has a fixed project name, ports, and image tag, so it collides with a running stack), and a smoke check that must pass first. Commands run in Windows PowerShell 5.1.
4. **Scenarios:** grouped by risk. Each has an ID, a priority, the action, and an **observable expected result**. Use a table for many variants of one case. Mark a defect from the review as "Known", and your own unproven finding as "Suspicion" with `file:line` and the reason; both stay normal scenarios with the correct expected result.
5. **Coverage:** one row for every acceptance criterion and one for every security property of section 2 step 5, with its scenario IDs, "does not apply" with the reason, or why it cannot be tested by hand and which automated test to run instead.
6. **Accepted risks and out of scope:** with the document that accepts them.
7. **Order and report:** run order, P0 first; conditions to **stop and tell the owner at once**; report `<story ID>-manual-test-report.md` next to the plan; report contents (commit, verdict "merge", "merge after fixes" or "do not merge", result table with the control's status, failures with steps and redacted evidence, characterizations). Any P0 FAIL or BLOCKED rules out "merge".
8. **Cleanup:** everything the test created or changed, and how to restore it.

## 4. Check

- Every command, path, endpoint, setting, and database name in the plan exists at the tested commit. Look it up; do not write it from memory.
- Every expected result follows from the story, spec, ADR, docs, or a security requirement, never only from what the code does today.
- `git status` is unchanged and the plan is ignored (`git check-ignore`).

## 5. Report to the owner

In the owner's language, short: the plan's full path, groups covered in one table, your suspicions that the review does not have (labeled as hypotheses), what blocks the start, and what cannot be tested by hand. Say that no tests were run.

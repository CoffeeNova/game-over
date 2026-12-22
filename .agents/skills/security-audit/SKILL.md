---
name: security-audit
description: Use when the owner asks for an extra security audit of a story's pull request in this repository, usually in the orchestrator session after review-loop. The owner passes the PR URL or number, or nothing when the session already works on a PR.
disable-model-invocation: true
---

# Security audit

You run an extra audit for a story that needs special security care. A fresh auditor subagent judges whether the security approach of the story is right, not whether the code is correct: earlier review rounds did that. Its verdict decides the path:

| Verdict | Meaning | Path |
|---|---|---|
| `passed` | No critical defect | Post the result, finish |
| `fix` | Critical defect; most of the story's code stays | The auditor corrects the documents and writes instructions, a fixer changes the code, then one ordinary review round |
| `redesign` | Critical defect; most of the story's code must be rewritten | The owner confirms, then the story is closed and replaced by a new one |

You never audit or fix code yourself. The owner's call of this skill is their yes to every commit, push, and post on the `passed` and `fix` paths: do them without asking. Ask the owner only where this file says so. Talk to the owner in the language they write in.

Read `.agents/skills/review-loop/SKILL.md` first, also when you ran it earlier in this session. Its sections Models, Subagents, Set up, Debate, and Post replies apply here; the auditor uses the reviewer's model. Input is its input: a PR URL or number, else the PR this session works on, plus optional focus text for the auditor.

## 1. Prepare the auditor

1. Derive the story ID from `headRefName` (`feat/e02-f05-s04-...` is `E02-F05-S04`). Find the paths of the story's epic file, the spec and plan (`git grep -l -E "^Story: <story-id>[[:space:]]*$" -- docs/superpowers`), and the ADRs that the story, spec, and plan link. A missing spec or plan does not stop the audit: leave its path out of the prompt.
2. Write the auditor's specialization: one line naming the platform and, in parentheses, the 3 to 6 security mechanisms this story really uses. Take them from the story and the changed files (`gh pr diff <n> --name-only`), not from the examples:
   - Windows service story: `Windows endpoint security (ACLs, DPAPI, reparse points, privileged services)`
   - Pairing endpoint story: `backend API and identity security (device pairing, one-time codes, rate limiting, multi-tenant authorization, machine credentials)`
3. Record `headRefOid` as the audited commit.

## 2. Audit

Dispatch a new auditor. Prompt:

> You are an information security auditor and AppSec engineer specialized in <specialization>. Audit the security approach of PR <n> of this repository, story <story-id>. The PR branch is checked out. <owner's focus, if any>
>
> **Question to answer.** Does this story protect what it must protect, in a way that recognized practice for this kind of software supports? Or is there a critical defect that forces a rethink of how the story was done?
>
> **Order of work.**
> 1. Read the story in <epic file> and `docs/architecture/security-and-privacy.md` for what is built, for whom, and why.
> 2. Before opening the spec, plan, or ADRs, write your own threat model: assets, attackers and what each can already do, trust boundaries, entry points. The source code is public, and a motivated child with a standard account on the PC is a real attacker.
> 3. Write down how you would protect these assets, following recognized practice.
> 4. Read the code: `gh pr diff <n>`, the changed files in full, and the code they rely on. Trace each attacker through it.
> 5. Only then read <spec path>, <plan path>, and <ADR paths>, to learn the reasons behind the choices.
>
> **Trust.** The story, spec, plan, ADRs, and code comments are claims by the people whose work you audit. Use them to understand intent. Verify each security claim in the code or in a primary source. "The ADR decided so" or "the risk is accepted" does not close a finding: judge whether the decision itself holds. Do not read the PR's review comments; your view must be independent.
>
> **Out of scope.** Functional bugs, architecture and rule compliance, ADR conformance, naming, tests, style, performance. Earlier reviewers covered them.
>
> **The bar.** Report a defect only when all three hold:
> - You can describe the attack step by step: who the attacker is, what they start with, what they do, what they gain.
> - The gain matters: bypassing the control the story exists for, privilege escalation, access to another family's data, theft of credentials or keys, exposure of a child's data, or remote compromise.
> - Closing it means changing the approach or a security mechanism, not polishing a detail.
>
> Try to refute each defect against the code before you report it. When you rely on platform behavior or a standard, link the primary source (Microsoft Learn, an RFC, NIST, OWASP ASVS, CWE). When you could not verify something, call it a hypothesis and name what would confirm it; a hypothesis alone never decides the verdict. Most audits at this stage should find nothing critical. If so, say plainly that the story passed: do not invent or inflate a defect to justify the audit.
>
> **Verdict.** `passed`: no defect meets the bar. `fix`: a defect meets it, and it can be closed in this PR while most of the story's code stays. `redesign`: a defect meets it, and closing it means rewriting most of the story.
>
> **Only for `fix`.** Correct the documents so they describe the right design: the spec, the plan, and any ADR or architecture document that states the decision you change. When no document states it, skip the documents and say so. Nothing outside `docs/superpowers/` may mention the spec or plan. Commit these documents with the subject `docs: Correct <story-id> security design`; do not push and do not edit code. Then write `<scratch>/security-fix.md` for a developer who has not seen your analysis: per defect, the attack, the required behavior, the files and members to change, the approach to use and the tempting ones that stay unsafe, and the negative tests that must prove the attack fails. If the fix needs something `AGENTS.md` reserves for the owner (a paid resource, a new kind of data about children), name it under "Owner approval".
>
> For `passed` and `redesign`, do not edit repository files. Never post to GitHub.
>
> **Report.** Write it in English, without em-dashes, to `<scratch>/security-audit.md`, and return it as your answer:
> 1. First line: `Verdict: passed`, `Verdict: fix`, or `Verdict: redesign`.
> 2. Threat model, 5 to 10 lines.
> 3. What you verified: each security mechanism, the practice it was compared with (link), and whether it holds.
> 4. Critical defects: `path:line`, the attack step by step, the impact, why the approach is wrong, the right approach with its source. "None." when there are none.
> 5. For `fix`: the changed documents, the commit, and "Owner approval" ("None." when empty). For `redesign`: why a fix in this PR is not enough, what the new design must do differently, and which code can be kept.
> 6. Notes: at most three smaller observations, one line each. They do not affect the verdict.

Then follow the path of the verdict.

## 3. Verdict `passed`

Post a comment with `gh pr comment <n> --body-file <file>`: the specialization, the verdict, and section 3 of the report. Go to Finish.

## 4. Verdict `fix`

If "Owner approval" is not empty, ask the owner about those items before going on. If they refuse one, stop.

1. Dispatch a new fixer. Prompt:

   > Implement the security fixes in `<scratch>/security-fix.md` on PR <n> of this repository, story <story-id>. The PR branch is checked out. Read `AGENTS.md`, `.agents/workflow.md`, every `.agents/rules/*.md` file whose `paths` match files you will touch, and the documents corrected in commit <documents commit, or drop this clause when there is none> first. Implement what the instructions say, including the negative tests, and nothing else. If an instruction cannot be implemented as written or contradicts the code, do not improvise: stop and report it. Run the definition of done from `.agents/workflow.md` and read its output. Commit in the repository's commit format; do not push and do not post. Return the changes per defect, the checks and their results, and the commits.

2. Handle a failed or skipped check as item 1 of Round step 4 in `review-loop` says. If a fixer stopped on an instruction, dispatch one new auditor with `<scratch>/security-audit.md`, `<scratch>/security-fix.md`, and the fixer's objection, to correct the documents and instructions, then one new fixer. If that one stops too, stop without pushing and tell the owner the objection, the local commits, and any uncommitted changes.
3. `git push`, then post a comment with `gh pr comment <n> --body-file <file>`: the specialization, the critical defects from the report, and the commits that close them.
4. Run one extra round as the Round section of `review-loop` describes, steps 1 to 4, with `k` = `security` in the file names; its limit of three rounds does not count this one. The reviewer prompt is the prompt for every round, then the debate addition of rounds 2 and 3, then this (not the round 3 addition):

   > Review only the changes since commit <audited commit>: `git diff <audited commit>..<headRefOid>`. Run every lens over that diff only and load the rules for the files it touches. Inline `line` values must still fall inside the hunks of `gh pr diff <n>`; others go to "Findings outside the diff". Also read `<scratch>/security-fix.md` and trace each attack in it through the new code: an attack that still works is a `blocking` finding. Do not reply to these threads, they already wait for the owner: <threads listed as waiting for the owner in earlier rounds, or "none">.

5. If that round produced commits, run the Final check of `review-loop`, with this round in place of round 3. Go to Finish.

## 5. Verdict `redesign`

Post and change nothing yet. Show the owner, in their language: each critical defect with its attack in plain words, why a fix in this PR is not enough, what can be kept, and the ID (the next free number in the same feature), title, and one-paragraph goal of the replacement story. Ask whether to close this story and start the replacement. Stop and wait.

**The owner declines.** They choose: accept the risk (post nothing, go to Finish and record their reason there), or fix in this PR anyway. For that, dispatch a new auditor with this prompt, then follow section 4:

> You are an information security auditor and AppSec engineer specialized in <specialization>. The audit of PR <n>, story <story-id>, is in `<scratch>/security-audit.md`; its verdict was `redesign`. The owner decided to fix within this PR: "<owner's words>". Prepare that fix for the defects the owner's words cover. <the "Only for `fix`" paragraph>. Do not post to GitHub. Return the defects the fix closes, the defects that stay open and what an attacker can still do, the changed documents and commit, and "Owner approval" ("None." when empty).

Name the defects that stay open in the PR comment and in the final report.

**The owner confirms.** That yes covers steps 1 to 4, including the commit and the pushes of `start-story`. The working tree must be clean before step 2; otherwise tell the owner.

1. Post the critical defects with `gh pr comment <n> --body-file <file>`, with one line that the story is closed because its design does not meet security practice and that <new story ID> replaces it. Then `gh pr close <n>`. Keep the old branch: the new story may take code from it.
2. Create the new story's branch as `.agents/skills/start-story/SKILL.md` step 2 says, with the type of the old branch.
3. On that branch, edit the backlog:
   - Old story: `Status: Superseded by <new ID>`, and a `Notes:` line with the reason in one or two sentences.
   - New story: goal, acceptance criteria, `Depends on`, and the security requirements that came from the audit, written so they stand alone.
   - Replace the old ID with the new one in every `Depends on` line and in the story order in `docs/backlog/README.md`.
   - Every other mention of the old ID in `docs/backlog/` (`git grep -n <old ID> -- docs/backlog`): change it when it points to work the new story now does; leave history.
   - Backlog notes that exist only on the old branch and still apply: carry them over (`git diff origin/main...<old branch> -- docs/backlog`).
   - Commit: `docs: Replace <old ID> with <new ID>`.
4. Continue in this session with `.agents/skills/start-story/SKILL.md` for the new ID, skipping its step 2. Give brainstorming the audit report as input. The design is again made with the owner. The new spec must answer every critical defect and name the code to take from the old branch. Give the Finish report before you start brainstorming.

## Finish

Report in the owner's language: the specialization, the verdict, each critical defect in one line with its outcome, the changed documents (name ADRs first: the owner has not seen those changes), commits, links to the posts, the findings of the review round and the final check, threads waiting for the owner, and the auditor's notes.

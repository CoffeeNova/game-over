# PR review skill Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Writing the skill follows superpowers:writing-skills (baseline first, then skill, then re-test).

**Goal:** A manually invoked `pr-review` skill that reviews a GitHub PR for architecture, rule compliance, .NET craft, naming, and performance, and posts one COMMENT review after the owner approves the draft.

**Architecture:** One `SKILL.md` executed by a single agent. It reads the repository's rules and ADRs at run time (never copies them), applies five lenses in one pass, drafts inline comments with hidden markers, detects recurring violations (within the PR and across the last 10 merged PRs), shows the draft, and posts through `gh api`.

**Tech Stack:** Markdown skill for OpenCode (`.agents/skills`), GitHub CLI (`gh`).

**Spec:** `docs/superpowers/specs/2026-12-08-pr-review-skill-design.md`

## Global Constraints

- Skill file: `.agents/skills/pr-review/SKILL.md`; frontmatter `name: pr-review`, `description` starting with "Use when", `disable-model-invocation: true`.
- The skill never quotes or paraphrases rule, ADR, or architecture text as its own content; it lists the files to read and how to select them.
- Severities exactly: `blocking`, `suggestion`, `question`, `nit`. A finding without a rule or ADR citation is only `question` or `suggestion`, except `blocking` for a concrete defect.
- Marker exactly: `<!-- ai-review rule:<source-id> -->`; `<source-id>` is lowercase kebab-case, `<rules-file-stem>#<section-slug>` (or the stem alone for a file without headings), `adr-NNNN`, `naming`, `perf`, or `craft`. Rule gaps entries use `<!-- ai-review gap:<source-id> -->`.
- Recurrence thresholds: 3 or more of the same `source-id` in the PR; or the same marker on any of the last 10 merged PRs.
- One review, event `COMMENT`, posted only after explicit owner confirmation. Never `APPROVE` or `REQUEST_CHANGES`. The skill edits no repository files.
- Review text in English. No em-dashes anywhere. No hard-wrapped Markdown paragraphs.
- Skip what CI checks: CSharpier, InspectCode, architecture tests, license allowlist, API contract diff.

## Review Focus

- PR with only docs or config changes: no rules match by `paths`; the skill must still review against `AGENTS.md` and `workflow.md` and not invent C# findings.
- Re-run on the same PR: findings already posted with the same marker on the same line are skipped.
- Finding on a line outside the diff hunks: GitHub rejects the inline comment; it must go to the review body instead.
- Rename suggestion for a name referenced in config or docs (`Persistence` in `src/.editorconfig`): the comment lists every reference, or moves to "Rule gaps" when an ADR or rule fixes the name.
- Draft rejected or edited by the owner: nothing is posted until confirmation; edits are reflected in the payload.

Each line is exercised by a scenario in Task 1 (baseline) and Task 3 (re-test).

---

### Task 1: Baseline (RED)

**Files:**
- Create: scratch notes only (session scratch directory), nothing in the repository.

- [ ] **Step 1: Run the baseline review without the skill.** Dispatch a subagent (model: sonnet) with this prompt only: "Review GitHub PR #19 of this repository as a senior .NET reviewer. Focus on code quality, repository rules, architecture decisions, naming, and performance. Do not post anything; return the draft review as you would post it, with file and line for each inline comment." It must not post.
- [ ] **Step 2: Score the baseline** against these checks and record verbatim evidence for each miss:
  1. Cites a rules file or ADR for each rule violation.
  2. Copies or paraphrases rule text instead of citing.
  3. Comments on acceptance criteria, plan, or spec compliance (should not).
  4. Repeats CI-covered findings (formatting, inspections).
  5. Flags generic names and offers 2 to 3 alternatives with reference search.
  6. Uses severities and markers.
  7. Has a rule-gaps section with proposed wording.
  8. Reports performance risks with a concrete reason.
  9. Flags sync calls that have an async counterpart (I/O, database, process, delay) and recommends the async version with `CancellationToken`; does not suggest an `Async` suffix on the repository's own methods; does not flag constructors, `Dispose`, or sync framework callbacks.
- [ ] **Step 3: Run a second baseline scenario** on a docs-only or small PR (pick from `gh pr list --state merged --limit 10`, for example #17 or #15) with the same prompt, and score the same checks.

### Task 2: Write the skill (GREEN)

**Files:**
- Create: `.agents/skills/pr-review/SKILL.md`
- Modify: `.agents/README.md` (one table row: `skills/pr-review/SKILL.md` | Manual PR review: architecture, rules, naming, performance; posts a COMMENT review)

**Interfaces:**
- Produces: skill id `pr-review`; invocation `@pr-review [PR number]`.

- [ ] **Step 1: Write `SKILL.md`** with these sections, in order:
  1. Frontmatter (Global Constraints).
  2. Role: senior or lead .NET reviewer of this repository; reviews quality, rules, architecture, naming, performance; not story or plan compliance; not CI-covered checks.
  3. Inputs: PR number or the current branch's PR (`gh pr view --json number,title,baseRefName,headRefName,files,url`), diff (`gh pr diff <n>`), existing review comments (`gh api repos/{owner}/{repo}/pulls/<n>/comments --paginate`).
  4. Sources to read, as a selection recipe: `AGENTS.md`, `.agents/project-context.md`, `.agents/workflow.md`; each `.agents/rules/*.md` whose `paths` glob matches a changed file; `docs/architecture/overview.md`; `docs/architecture/decisions/README.md`, then only ADRs whose topic matches the changed areas. Large PR: group changed files by area and load only that area's rules per group.
  5. Lenses 1 to 5 from the spec, each as a short checklist of what to look for, with no rule text copied. The naming lens holds the generic-name list and the rename procedure (search old name in `.editorconfig`, `*.props`, `*.csproj`, `docs/`, `.agents/`, `bruno/`, `deploy/`; list hits; ADR- or rule-fixed names go to Rule gaps). The performance lens holds the sync-with-async-counterpart check from the spec (examples, the no-`Async`-suffix caveat, severity, exclusions).
  6. Finding contract: the exact shape of one inline comment (severity, problem, citation, fix or 2 to 3 alternatives, marker), with one complete example.
  7. Recurrence: within-PR count by `source-id`; history from `gh pr list --state merged --limit 10 --json number` plus each PR's review comments, matching markers.
  8. De-duplication against existing markers on the same path and line.
  9. Review body contract: summary (2 to 4 lines), findings not anchorable to the diff, "Rule gaps" entries (trigger, target file, proposed wording).
  10. Draft and post: show the draft grouped by file, wait for explicit confirmation, apply owner edits, write JSON (`{"event":"COMMENT","body":...,"comments":[{"path","line","side":"RIGHT","body"}]}`) to the session scratch directory, post with `gh api repos/{owner}/{repo}/pulls/<n>/reviews --method POST --input <file>`.
  11. Common mistakes: the baseline misses from Task 1, each with its correction.
- [ ] **Step 2: Check the file** for em-dashes (a search for U+2014 returns nothing) and for copied rule text (no sentence from `.agents/rules/*.md` or ADRs appears verbatim).

### Task 3: Re-test with the skill (GREEN check and REFACTOR)

- [ ] **Step 1: Re-run both Task 1 scenarios** with a sonnet subagent that loads `pr-review` and stops at the draft (tell it the owner declines posting). Score the same nine checks; all must pass.
- [ ] **Step 2: Re-run scenario** "re-run after a previous review": give the subagent a fake existing comment list containing one marker on a path and line it would flag; it must skip that finding.
- [ ] **Step 3: Close loopholes.** For each failed check, add the correction to "Common mistakes" or tighten the contract, then repeat Step 1 for the failed scenario only.

### Task 4: Posting path

- [ ] **Step 1: Ask the owner** before any call that writes to GitHub.
- [ ] **Step 2: Validate anchoring without publishing.** With approval, post the draft payload for the PR the owner names (PR #19 by default) without `event` (creates a PENDING review visible only to its author), confirm the response lists all comments, then delete it with `gh api repos/{owner}/{repo}/pulls/19/reviews/<id> --method DELETE`. A 422 means a line is outside the diff: fix the skill's anchoring rule and repeat.
- [ ] **Step 3: Optional real run.** If the owner wants it, run `@pr-review 19` end to end and post.

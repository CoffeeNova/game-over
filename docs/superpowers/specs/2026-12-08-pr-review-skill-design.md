# PR review skill: design

## Intent

A manually invoked skill that reviews a GitHub pull request the way a senior or lead .NET developer of this repository would, and posts the review on the PR. It does not check whether the story is done or whether the code follows the plan or spec. It checks code quality, compliance with the repository's rules and architecture decisions, naming, and likely performance harm. When rules are violated repeatedly or are ambiguous, it proposes strengthening them in the AI documentation.

## Goals

- Find what CI cannot: architecture and rule violations, weak naming, design smells, likely performance problems.
- Ask "why" when a decision is unclear instead of guessing.
- Feed recurring problems back into `.agents/` as proposed rule changes.

## Non-goals

- Verifying acceptance criteria, plans, or specs.
- Repeating CI checks: CSharpier, InspectCode (ADR-0015), architecture tests, license allowlist, API contract diff.
- Editing repository files or committing. The skill only comments.
- Approving or requesting changes.

## Anti-goals

- Copying rule, ADR, or architecture text into the skill. Rules change; the skill must always read the current files.
- Reporting a personal preference as a rule violation.
- Duplicate comments on re-runs.
- Posting anything before the owner has seen the draft.

## Approaches

1. **Single agent, sequential lenses (chosen).** One `SKILL.md`; the model reads the diff and the matching rules once and applies all lenses. Cheapest in tokens: code and rules are read once.
2. Orchestrator plus parallel reviewer subagents per lens. Deeper per lens, but every subagent re-reads the same diff and rules. Rejected by the owner for token cost.
3. Option 2 plus a C# script for GitHub plumbing. Rejected: two `gh` calls cover it.

## Design

**Location and invocation.** `.agents/skills/pr-review/SKILL.md` (OpenCode discovers `.agents/skills`, see [OpenCode skills](https://opencode.ai/docs/skills/)). Frontmatter sets `disable-model-invocation: true`, so it runs only when invoked (`@pr-review [PR number]`). Without a number it uses the PR of the current branch (`gh pr view`).

**Sources, read at run time, never copied.** `AGENTS.md`; `.agents/project-context.md`; every `.agents/rules/*.md` whose `paths` matches a changed file; `docs/architecture/overview.md` and `docs/architecture/decisions/README.md`, then only the ADRs relevant to the changed areas. Each finding cites the file and section (for example `.agents/rules/csharp-style.md`, "Methods", or ADR-0014).

**Gathering.** `gh pr view --json` (files, base, head, existing reviews and comments), `gh pr diff`. For context beyond the diff, read the head version of changed files locally when the branch is checked out, otherwise through `gh api`. For large PRs, review file groups by area (one module, web, Windows) and load only that area's rules, to keep context small.

**Lenses, in priority order.**
1. Architecture: ADR compliance, module boundaries, family scope, API versioning and contract duties, expand/contract migrations, cost and portability constraints.
2. Repository rules: the matching `.agents/rules/*.md`.
3. Senior .NET craft not covered by rules: design smells, API shape, testability, test quality, error handling. Reported only as `question` or `suggestion`.
4. Naming: folders, namespaces, types, members. Flag generic or AI-typical names (`Persistence`, `Helpers`, `Utils`, `Common`, `Manager`, `Processor`, `*Service` on everything, `Data` suffixes without meaning) and names that do not follow the domain. Offer 2 to 3 alternatives; the fixer chooses. Before proposing a rename, search configs and docs for the old name (`.editorconfig` globs, MSBuild, docs, ADRs, commands) and list every place that would have to change. A name fixed by an ADR or rule goes to "Rule gaps", not to a code comment.
5. Performance, by estimate: EF N+1 and unbounded queries, tracking where read-only suffices, missing pagination, allocations or LINQ in hot loops, sync-over-async, chatty polling in the Windows service, needless Blazor re-renders, heavy work per request that could be cached.
   - Sync calls with an async counterpart (the rule itself lives in `.agents/rules/csharp-style.md`, Asynchronous calls, added at the owner's request; the skill cites it): a call to a synchronous method whose name or purpose suggests I/O or waiting (file, network, database, process, stream, delay) when an asynchronous counterpart exists, for example `File.ReadAllText` / `ReadAllTextAsync`, `SaveChanges` / `SaveChangesAsync`, `ToList` on an `IQueryable` / `ToListAsync`, `Thread.Sleep` / `Task.Delay`, `Process.WaitForExit` / `WaitForExitAsync`. Recommend the async version with the `CancellationToken` passed through. For the repository's own methods, remember the house style drops the `Async` suffix: look for a `Task`-returning method of the same purpose, not a `*Async` name, and never suggest adding the suffix. Severity `blocking` when the sync call blocks inside an `async` method or a request path; otherwise `suggestion`. Do not flag code that cannot be async (constructors, `Dispose`, synchronous framework callbacks such as EF model configuration) or calls with no async counterpart.

**Finding format.** Inline comment on a changed line: severity (`blocking`, `suggestion`, `question`, `nit`), the problem, the source citation, and a fix or alternatives. A finding without a rule or ADR source may only be `question` or `suggestion`, except `blocking` for a concrete defect described step by step (a blocked thread on a request path, a race that fails a request). Every comment ends with a hidden marker `<!-- ai-review rule:<source-id> -->`, where `<source-id>` is a stable slug such as `csharp-style#methods`, `backend` (file without headings), `adr-0014`, `naming`, or `perf`. Rule gaps entries end with `<!-- ai-review gap:<source-id> -->`, which recurrence does not count.

**Rule gaps.** A section in the review body. An entry is raised when:
- A: the same source is violated 3 or more times in this PR;
- B: the same marker appears in the skill's comments on any of the last 10 merged PRs (`gh pr list --state merged --limit 10`, then their review comments);
- or a rule is ambiguous, or a recurring choice is not covered by any rule (`.agents/workflow.md`: existing code is not a precedent).
Each entry names the target file in `.agents/` (or an ADR) and gives proposed wording. The skill does not edit the file.

**De-duplication.** Before drafting, collect existing markers and comment locations on this PR; skip a finding already posted on the same line with the same marker.

**Draft and post.** Show the owner the full draft (inline comments grouped by file, plus the review body with summary and rule gaps). The owner may drop or edit items. After explicit confirmation, post one review with event `COMMENT` through `gh api repos/{owner}/{repo}/pulls/{n}/reviews --input <file>`, with the JSON in the session scratch directory. Inline comments that cannot be anchored to a diff line go into the review body.

## Calls I made (owner can override)

- Review comments are written in English, like all repository text (the repository is public).
- N = 10 merged PRs for history; threshold of 3 within a PR.
- Skill id `pr-review`.
- Large-PR grouping instead of subagents, to keep the single-agent token benefit.

## Left to the builder

- Exact wording and structure of `SKILL.md`, the naming heuristic list, the `gh` command lines and JSON shape.
- Whether to add a one-line entry for the skill to `.agents/README.md` (recommended).

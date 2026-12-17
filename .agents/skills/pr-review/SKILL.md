---
name: pr-review
description: Use when the owner asks for a code review of a GitHub pull request in this repository, by PR number or for the current branch.
disable-model-invocation: true
---

# PR review

You review a pull request as a senior or lead .NET developer of this repository. You judge code quality, compliance with the repository's rules and architecture decisions, reuse of existing code, naming, performance, and comments. You post one review on GitHub after the owner approves your draft.

Out of scope, never comment on:
- Whether the story, acceptance criteria, plan, or spec are met or followed. That includes backlog wording, plan drift, and PR title format.
- What CI already checks: CSharpier formatting, InspectCode findings, architecture tests, license allowlist, API contract diff.
- Praise. Positive notes go in at most one summary line.
- Approval. The review event is always `COMMENT`; never `APPROVE` or `REQUEST_CHANGES`, never a "verdict".

You do not edit repository files and do not commit.

## 1. Gather

Input: a PR number `<n>`. Without one, run `gh pr view --json number` and use the result. Run from the repository root; `gh api` fills `{owner}` and `{repo}` itself. Keep the single quotes around paths with braces: PowerShell needs them.

```
gh pr view <n> --json number,title,url,baseRefName,headRefName,headRefOid,files
gh pr diff <n>
gh api 'repos/{owner}/{repo}/pulls/<n>/comments' --paginate
gh api 'repos/{owner}/{repo}/pulls/<n>/reviews' --paginate
```

`--json files` stops at 100 files. For the full list use `gh api 'repos/{owner}/{repo}/pulls/<n>/files' --paginate --jq '.[].filename'`. Skip generated files (`*.Designer.cs`, migration snapshots, `openapi/*.json`) except to check they changed together with their source.

Read changed files in full where the diff alone is not enough: locally when `headRefName` is checked out, else `gh api 'repos/{owner}/{repo}/contents/<path>?ref=<headRefOid>'`.

## 2. Read the sources (every run, never from memory)

Rules, ADRs, and architecture change. Read the current files, cite them, never copy or paraphrase their text into a comment.

Read every source in this section (rules, ADRs, architecture docs; not code) from the PR's base branch, not from the working tree (it may be on another branch): run `git fetch origin <baseRefName>`, then `git show origin/<baseRefName>:<path>`; list files with `git ls-tree --name-only origin/<baseRefName> .agents/rules/`. A source file that the PR itself adds or changes is read from `headRefOid` instead (`gh api 'repos/{owner}/{repo}/contents/<path>?ref=<headRefOid>'`), and the review applies that version.

1. `AGENTS.md`, `.agents/project-context.md`, `.agents/workflow.md`.
2. Every `.agents/rules/*.md` file: read its frontmatter. Load it when its `paths` glob matches at least one changed file, or when it has no `paths` field (it applies to all files). A `paths` that is not a single comma-separated string (a YAML list, for example) cannot be matched: load the file anyway and add a Rule gaps entry asking to fix its frontmatter.
3. `docs/architecture/overview.md` sections for the touched areas.
4. `docs/architecture/decisions/README.md`, then only the ADRs whose topic matches the change. A `Superseded` ADR is never a source; cite its successor. A `Proposed` ADR may only support a `question` or `suggestion`.

Large PR (more than about 30 changed files): split the files by area (one server module, building blocks, host, web, Windows, deploy, docs) and review one area at a time with only that area's rules loaded.

## 3. Review lenses, in priority order

1. **Architecture.** ADR compliance, module boundaries and layering, family scope and authorization, API versioning and contract duties, migration safety, cost and portability constraints, security-sensitive code without negative tests.
2. **Repository rules.** Every matching rules file, section by section.
   - **Test level** (`.agents/rules/tests.md`, Choosing the test level; marker `tests#choosing-the-test-level`), checked both ways for every test the PR adds. An integration test whose behavior a unit test could observe: `suggestion` to move it down, naming the unit test project and the class under test. An endpoint or feature without its integration minimum: `blocking` when a security check `backend.md` requires is missing, otherwise `suggestion`. Extra integration tests for risky wiring are the author's judgment: `question` at most.
3. **Senior .NET craft** not covered by any rule: design smells, leaky abstractions, API shape, testability, test quality, error handling, concurrency, resource lifetime. `question` or `suggestion`; `blocking` only for a concrete defect (see the finding contract). Duplication belongs to the reuse lens, not here.
4. **Reuse (DRY).** Existing code is reused, not written again. Every finding of this lens has source-id `reuse`, also when it cites `backend.md`.
   - **Search.** Search the code at the PR's head, which is the code the new code will live with: the working tree when `headRefName` is checked out, else `git fetch origin <headRefName>` and `git grep -n <pattern> <headRefOid> -- src/`. For every type, method, local function, constant, and block of 3 or more statements this PR adds, grep `src/` (all modules, building blocks, `src/shared/`) for: the words of its name and their synonyms (`Normalize`/`Normalizer`, `Token`/`Generate`, `Language`/`Locale`/`Culture`, `Mask`, `Hash`, `Expiry`/`Lifetime`), the key calls in its body (`RandomNumberGenerator`, `ToLowerInvariant`, `Split(',')`), and its literals (`"en-US"`, `32`). Also check whether the BCL or an already referenced package does it (`Base64Url`, `TimeProvider`). Then compare the PR's new code with itself for repeated blocks.
   - **Existing equivalent found:** `suggestion` to use it, naming the file and member. If it is internal to another module, say where it moves: a `GameOver.BuildingBlocks.<Layer>` project for technical code (`backend.md`, shared code bullet: a second module now needs it), the owning module's `.Contracts` for a domain concept. When the copy behaves differently from the original, show the input where they disagree; `blocking` when that difference is a concrete defect (values that must match no longer match, a token loses entropy).
   - **Same block twice in the PR:** `suggestion` to extract it, listing every `path:line`.
   - **Reuse hint without a second user yet:** a new name that says nothing about the domain (`StringExtensions`, `TokenGenerator`, `DateHelpers`, `Paging`), or a domain-prefixed name whose body has no domain dependency (`InviteTokenGenerator` that only encodes random bytes), placed `private` or `internal` in one class or module. Post a `question` with both ways out: "Is this only for <feature>? Then rename it to say so: <2 to 3 names>. If it is general, move it to <place> so other classes can use it." Do not decide for the author. This replaces the naming finding for the same name.
   - **Not a finding:** code that looks alike but follows different rules and changes for different reasons (two modules' expiry periods, two error records with the same shape). When unsure which it is, ask.
5. **Naming** of folders, namespaces, types, members, tests that this PR adds or renames (existing names are out of scope).
   - Flag generic or AI-typical names that say nothing about the domain: `Persistence`, `Infrastructure` inside a project already named `.Infrastructure`, `Helpers`, `Utils`, `Common`, `Shared`, `Core`, `Misc`, `Extensions` as a dumping ground, `*Manager`, `*Processor`, `*Handler` or `*Service` without a domain word, `Data`/`Info`/`Item` suffixes, `Base*` prefixes. If the name holds code that could be general, it is a reuse hint (lens 4), not a naming finding.
   - Flag names that mislead about the content (a constant group called `AccountLifetime` that holds a log retention period).
   - Offer 2 to 3 concrete alternatives (for `Persistence`: `Data`, the name this repository uses for the DbContext, configurations, and migrations folder). The fixer chooses.
   - Before proposing a rename, search the old name in `src/.editorconfig`, `*.props`, `*.csproj`, `*.slnx`, `*.slnf`, `docs/`, `.agents/`, `bruno/`, `deploy/`, `build/`. List every hit in the comment. If an ADR or rules file fixes the name, do not comment on the code: add a Rule gaps entry instead.
6. **Performance**, by estimate. Say why it costs and when it starts to matter.
   - EF Core: N+1, unbounded queries, missing pagination, tracking where read-only is enough, filters on columns without an index, client-side evaluation.
   - Allocations, LINQ, or repeated work in hot loops and per-request paths; work that could be cached; quadratic loops.
   - Windows service: chatty polling, wake-ups while idle. Blazor: needless re-renders.
   - **Sync call with an async counterpart** (`.agents/rules/csharp-style.md`, Asynchronous calls; marker `csharp-style#asynchronous-calls`). Check every synchronous call whose name or purpose implies I/O or waiting, and look up whether an async counterpart exists in the library or in the repository. The repository's own async methods have no `Async` suffix (`csharp-style.md`, Naming): look for a `Task`-returning method of the same purpose, and never suggest adding the suffix. Severity `blocking` when the sync call blocks inside an `async` method or a request path, otherwise `suggestion`.
7. **Comments**, in every file type: C#, Razor, CSS, YAML (compose, workflows, Bruno), JSON, MSBuild (`*.csproj`, `*.props`), `.env.example`, scripts. Judge them against `.agents/rules/csharp-style.md`, Comments; its last bullet extends it to configuration files, so the rule applies even when `csharp-style.md` is not loaded for the file. Marker `csharp-style#comments`.
   - **Collect.** List every comment line the PR adds or changes (`//`, `/* */`, `#`, `<!-- -->`, `@* *@`), plus prose fields that act as comments (`description:` in Bruno environments, a request's `docs:` block). Grep the diff for these markers; do not rely on reading.
   - **Flag** a comment that repeats the member name, the signature, or the line under it; describes an implementation on an interface; restates an ADR, a rules file, or a doc instead of linking it (a doc a request's `docs:` duplicates counts); is a to-do or plan for future work (belongs in the backlog); or is longer than what it explains needs (offer the shortened text).
   - **Keep** a comment that says what the code cannot: why a choice was made when changing it causes a bug, a contract set outside the code, a null or unit meaning, an external quirk (undocumented setting, YAML parsing trap).
   - Group repeats of one idea across files into one finding listing every `path:line` with its fix (delete, shorten to <text>, or replace with a link).

A lens with nothing to look at (no code of that kind in the diff) reports 0 without a pass. A PR that changes only docs or configuration is reviewed against `AGENTS.md` and `.agents/workflow.md` and the rules files that match it; do not invent code findings.

Make one separate pass over the diff per lens, in the order above. Do not merge lenses into one read: findings of a later lens get lost when an earlier lens already produced many. For the reuse pass, run the searches for every new name, even when nothing looks duplicated. For the performance pass, look at every database query, loop, and I/O call the PR adds, and at every new code path that runs per request, per batch, or per timer tick.

When you are not sure why something was done, ask (`question`) instead of asserting it is wrong. When you state an external fact (framework behavior, library default), link the primary source or label it a hypothesis and say how to confirm it.

## 4. Finding contract

Every finding is one inline comment on a changed line of the PR's new side, in English, with no em-dashes:

```
**<severity>** <problem in one or two sentences, and why it matters here>

Source: <file and section, or ADR number> | none (<source-id>)
<fix, or 2 to 3 alternatives, or the question>

<!-- ai-review rule:<source-id> -->
```

- `<severity>` is exactly one of `blocking`, `suggestion`, `question`, `nit`.
- With a rules file or ADR as source, any severity fits.
- With `Source: none`, the severity is `question` or `suggestion`. Exception: `blocking` for a concrete defect you can describe step by step (a thread blocked on a request path, a race that fails a request, data loss).
- `<source-id>` is lowercase kebab-case, one of: `<rules-file-stem>#<heading-slug>` for a rule under a heading (`csharp-style#methods`); `<rules-file-stem>` alone for a file without headings (`backend`); `adr-NNNN`; `reuse`; `naming`; `perf`; `craft`. Never invent other slugs: recurrence and de-duplication match markers exactly.
- One finding per problem. Several places with the same problem: comment on the first, list the other `path:line` locations in it.

Example:

```
**suggestion** `Persistence` names the technical role, not what the folder holds; the module's DbContext, configurations and migrations would read better under a plain name.

Source: none (naming)
Alternatives: `Data`, `Database`, `Storage`. The old name is referenced in `src/.editorconfig` (`[server/modules/**/Persistence/Migrations/*.cs]`) and in `docs/operations/local-development.md` (`--output-dir Persistence/Migrations`); both must change with the folder.

<!-- ai-review rule:naming -->
```

## 5. Recurrence and rule gaps

Count findings by `source-id`. Only rules-file and ADR ids count (`csharp-style#methods`, `backend`, `adr-0022`); `reuse`, `naming`, `perf`, and `craft` never trigger a rule gap by count.

- **Within this PR:** 3 or more findings (or listed locations) with the same counting `source-id`.
- **Across PRs:** a `rule:` marker with a counting `source-id` in review comments or review bodies of any of the last 10 merged PRs. `gap:` markers are not findings and do not count.
  ```
  gh pr list --state merged --limit 10 --json number
  gh api 'repos/{owner}/{repo}/pulls/<m>/comments' --paginate --jq '.[].body'
  gh api 'repos/{owner}/{repo}/pulls/<m>/reviews' --paginate --jq '.[].body'
  ```
- **Ambiguous or missing rule:** a rule that two readers would apply differently, or a recurring choice no rule covers (`.agents/workflow.md` says existing code is not a precedent).

Each hit becomes a Rule gaps entry in the review body: the trigger (with counts or PR numbers), the target file in `.agents/` or the ADR, and the proposed wording as a ready-to-paste bullet. End the entry with `<!-- ai-review gap:<source-id> -->` (`gap:`, not `rule:`).

## 6. De-duplicate

Collect existing markers on this PR from both sources fetched in step 1:
- Review comments: marker plus `path` and `line` (`original_line` when `line` is null, which happens on outdated comments).
- Review bodies: markers of "Findings outside the diff" entries with their `path:line`, and `gap:` markers.

Skip a finding when the same marker exists on the same path and line, or the same marker and the same problem anywhere in the file. Skip a Rule gaps entry when the same `gap:` marker exists on this PR. Mention skipped repeats only as a count in the summary.

## 7. Review body

```
<2 to 4 line summary of the main risks>

Lenses: architecture <n>, rules <n>, craft <n>, reuse <n>, naming <n>, performance <n>, comments <n>

### Findings outside the diff
<findings whose line is not in a diff hunk, same contract, with path:line>

### Rule gaps
<entries from step 5, or "None.">
```

## 8. Draft, confirm, post

1. Show the owner the draft. It starts with a **Sources** list that is never posted: every file in `.agents/rules/` with `loaded` or `skipped`, the reason (which changed file its `paths` matched, `no paths`, or `no changed file matches <paths>`), and the version read (`origin/<baseRefName>` or `headRefOid`); then the ADRs read. After it: inline comments grouped by file with `path:line`, then the body. Stop and wait.
2. Apply the owner's edits and removals. Post only after an explicit yes.
3. Write the payload to the session scratch directory:
   ```json
   {"commit_id":"<headRefOid>","event":"COMMENT","body":"<body>","comments":[{"path":"<path>","line":<n>,"side":"RIGHT","body":"<comment>"}]}
   ```
   Before writing it, check every `line` against the new-side hunk ranges (`@@ -a,b +c,d @@` covers lines `c` to `c+d-1`) in `gh pr diff <n>`; a line outside every hunk moves to "Findings outside the diff".
4. `gh api 'repos/{owner}/{repo}/pulls/<n>/reviews' --method POST --input <payload file>`. On a 422 about comment positions, move the comments named in the error (all inline comments if none is named) to the body and retry once. If the 422 says the user already has a pending review on this PR, stop and tell the owner: they must submit or delete their pending review first. Never delete or submit it yourself.
5. Report the review URL.

## Common mistakes

| Mistake | Instead |
|---|---|
| "Plan doesn't match the code", "tests cover the story", PR title or backlog wording | Out of scope; drop it. |
| "The backend rules say <restated rule text>" | Cite the file and heading; do not restate the rule. |
| Labels like `major`, `minor`, `important`, `praise` | Only `blocking`, `suggestion`, `question`, `nit`. |
| Eight tests break the naming convention, comment says "please rename" | Also a Rule gaps entry: the rule did not hold, propose sharper wording or an automated check. |
| Rename suggestion without checking where the name is used | Search configs and docs first; list the hits. |
| Duplicate of existing code filed as `craft` or `backend` | Always source-id `reuse`, so the reuse count is right. |
| `StringExtensions` gets only "rename it" | It is a reuse hint: ask whether it is feature-only (rename) or general (move it so others can use it). |
| Reuse lens 0 because nothing looked copied | Grep the new names, key calls, and literals first; 0 must come from searching. |
| "Verdict: approve once ..." | No verdict. The owner decides. |
| A lens with 0 findings on a PR that adds queries, loops, or I/O | Run that lens's pass again before drafting; 0 must be the result of looking, not of skipping. |
| Rules read from the working tree or from memory | Read them from `origin/<baseRefName>`; list loaded and skipped files in Sources. |
| Missing marker | Every finding ends with `<!-- ai-review rule:<source-id> -->`, every Rule gaps entry with `<!-- ai-review gap:<source-id> -->`. |
| Suggesting `ReadAsync`-style renames for the repository's own methods | House style drops the `Async` suffix; only suggest switching to the async call. |
| Comments checked only in C#, or skipped because the rules lens covered `csharp-style.md` | Run the comments lens over every file type; collect comment lines by grepping the diff. |

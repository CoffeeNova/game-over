# Formatting check in CI Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A `Formatting` job in `.github/workflows/ci.yml` runs `dotnet csharpier check .` and fails the pull request on misformatted C#.

**Architecture:** One new job in the existing `CI` workflow, parallel to the test jobs, no build. Story text and docs updated to drop `dotnet format` (build already enforces style and analyzers).

**Tech Stack:** GitHub Actions, .NET SDK from `global.json`, CSharpier 1.4.2 (local tool).

**Spec:** `docs/superpowers/specs/2026-12-03-formatting-check-design.md`

## Global Constraints

- Every action pinned by full commit SHA with a version comment; reuse the SHAs already in `ci.yml`.
- Every job and step has an explicit plain-words `name` ([deploy.md](../../../.agents/rules/deploy.md)).
- `permissions` stay `contents: read`; CI never writes to the repository.
- YAML indent 2 spaces (`.editorconfig`). Markdown: no hard wraps, no em-dashes.
- Commits, push, and a pull request are owner-approved for this story's verification only.

## Review Focus

- Tool restore pulls `JetBrains.ReSharper.GlobalTools` too: if the step takes over about 1 minute on the runner, add the cache from the spec (Task 1 Step 4).
- `csharpier check .` must see the same files as locally: no `.csharpierignore` changes; a misformatted file under `tests/` or `src/` must fail it (Task 2 plant).
- The final PR run must contain no planted commit's effect: the plant is reverted with a new commit, and the last run is green.

---

### Task 1: Formatting job

**Files:**
- Modify: `.github/workflows/ci.yml` (add job after `linux-integration`)

- [ ] **Step 1: Baseline locally.** Run `dotnet tool restore; dotnet csharpier check .`. Expected: exit 0.

- [ ] **Step 2: Add the job.**

```yaml
  formatting:
    name: Formatting
    runs-on: ubuntu-latest
    timeout-minutes: 15
    steps:
      - name: Check out repository
        uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1

      - name: Set up .NET SDK
        uses: actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73 # v6.1.0
        with:
          global-json-file: global.json

      - name: Restore .NET tools
        run: dotnet tool restore

      - name: Check formatting
        run: dotnet csharpier check .
```

- [ ] **Step 3: Lint.** Run `actionlint .github/workflows/ci.yml` if installed; otherwise parse the YAML (`python -c "import yaml,sys; yaml.safe_load(open(sys.argv[1]))" .github/workflows/ci.yml`). Expected: no errors.

- [ ] **Step 4 (conditional, after Task 2 first run):** if `Restore .NET tools` takes over about 1 minute, add before it a step `Cache .NET tools` with the pinned `actions/cache` SHA from `ci.yml`, `path: ~/.nuget/packages`, `key: dotnet-tools-${{ runner.os }}-${{ hashFiles('.config/dotnet-tools.json') }}`. Record the measured times in the story notes.

### Task 2: Verify on GitHub

- [ ] **Step 1:** Commit the workflow, spec, and plan (`ci: Add CSharpier formatting check`), push `feature/e01-f04-s03-format-analyzers`, open a pull request to `main`. Expected: `Formatting` job green, other jobs green.
- [ ] **Step 2:** Throwaway commit `test: Plant misformatted file (revert before merge)`: add 5 spaces of indentation to one line of a `.cs` file under `src/`. Push. Expected: `Formatting` fails at `Check formatting` naming that file; build jobs pass.
- [ ] **Step 3:** `git revert` the plant commit, push. Expected: all jobs green. Save the three run links.

### Task 3: Docs and story status

**Files:**
- Modify: `docs/backlog/epics/E01-platform.md` (S03, around line 190)
- Modify: `docs/architecture/deployment.md:26`

- [ ] **Step 1:** S03: status `Done`; acceptance criterion becomes: CI runs `dotnet csharpier check .` in a `Formatting` job; a misformatted file fails the pull request. Notes: design link; owner decision to drop `dotnet format style` and `analyzers` because `EnforceCodeStyleInBuild` plus `TreatWarningsAsErrors` already fail the build on the same rules (probe results: IDE0161, IDE0005, IDE1006 failed the build; only a whitespace plant passed the build and only CSharpier caught it; `dotnet format` took 80 to 90 s per command on `linux.slnf`); tool restore time and cache outcome; run links.
- [ ] **Step 2:** `deployment.md`: list the formatting check among what runs today; remove "formatting and analyzer checks (E01-F04-S03)" from the later-stories list.
- [ ] **Step 3:** Grep `*.md` for `E01-F04-S03` and "formatting" as future CI work; fix any stale mention. Expected: none left besides history in older specs and plans.
- [ ] **Step 4:** Commit docs (`docs: Mark E01-F04-S03 done`), push; PR stays open for the owner to merge.

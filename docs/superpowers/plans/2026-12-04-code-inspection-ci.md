# Code inspection in CI Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A `Code inspection` job in `.github/workflows/ci.yml` runs the `GameOver.QualityTests` gate on Ubuntu and fails the pull request on any `inspectcode` finding at warning level or above.

**Architecture:** One new job in the existing `CI` workflow, parallel to the other jobs, with its own NuGet cache that includes the ReSharper tool. No test or rule changes; the spike showed the full `GameOver.slnx` works on Linux.

**Tech Stack:** GitHub Actions, .NET SDK from `global.json`, `JetBrains.ReSharper.GlobalTools` 2026.3.0.2 (local tool), NUnit on Microsoft.Testing.Platform.

**Spec:** `docs/superpowers/specs/2026-12-04-code-inspection-ci-design.md`

## Global Constraints

- Every action pinned by full commit SHA with a version comment; reuse the SHAs already in `ci.yml`.
- Every job and step has an explicit plain-words `name` ([deploy.md](../../../.agents/rules/deploy.md)).
- `permissions` stay `contents: read`.
- YAML indent 2 spaces (`.editorconfig`). Markdown: no hard wraps, no em-dashes.
- Do not change `tests/GameOver.QualityTests`, `.editorconfig` severities, or the other jobs.
- Branch `feature/e01-f04-s06-code-inspection-ci`. Commits, push, and the pull request only after the owner says so.

## Review Focus

- Cache key must include `.config/dotnet-tools.json`, or a tool version bump keeps restoring the old 1.1 GB package set (Task 1 Step 2).
- A cold-cache run must still finish under 10 minutes on the runner; the spike measured 6 min 38 s in a local container, not on GitHub (Task 2 Step 1).
- A finding must fail the job, not only print: the job's exit code comes from `dotnet test`, so no `continue-on-error` and no `|| true` (Task 2 Step 2).
- The plant must sit in a project the other jobs build cleanly, so only `Code inspection` fails (Task 2 Step 2).
- The final pull request run must contain no plant: revert with a new commit, last run green (Task 2 Step 3).

---

### Task 1: Code inspection job

**Files:**
- Modify: `.github/workflows/ci.yml` (add job after `licenses`, before `windows-unit`)

- [ ] **Step 1: Baseline locally.** Run `dotnet test --project tests/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: passes, no findings.

- [ ] **Step 2: Add the job.**

```yaml
  code-inspection:
    name: Code inspection
    runs-on: ubuntu-latest
    timeout-minutes: 15
    steps:
      - name: Check out repository
        uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1

      - name: Set up .NET SDK
        uses: actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73 # v6.1.0
        with:
          global-json-file: global.json

      - name: Cache NuGet packages and .NET tools
        uses: actions/cache@55cc8345863c7cc4c66a329aec7e433d2d1c52a9 # v6.1.0
        with:
          path: ~/.nuget/packages
          key: nuget-inspection-${{ runner.os }}-${{ hashFiles('global.json', 'Directory.Packages.props', '**/Directory.Build.props', '**/*.csproj', '.config/dotnet-tools.json') }}
          restore-keys: nuget-inspection-${{ runner.os }}-

      - name: Restore .NET tools
        run: dotnet tool restore

      - name: Code inspection
        run: dotnet test --project tests/GameOver.QualityTests/GameOver.QualityTests.csproj
```

- [ ] **Step 3: Lint.** Run `actionlint .github/workflows/ci.yml` if installed; otherwise parse the YAML with a one-off script. Expected: no errors.

### Task 2: Verify on GitHub (owner's go required)

- [ ] **Step 1:** With the owner's approval, commit the workflow, spec, and plan, push the branch, open a pull request to `main`. Expected: `Code inspection` green, other jobs green. Note the job duration (cold cache).
- [ ] **Step 2:** Throwaway commit: add `src/Server/Host/GameOver.Host/PlantedInspection.cs` with `namespace Wrong.Place;` and `internal static class PlantedInspection { public const int Value = 1; }`. Push. Expected: `Code inspection` fails at step `Code inspection`, log lists `warning CheckNamespace src/Server/Host/GameOver.Host/PlantedInspection.cs:1`; all other jobs pass.
- [ ] **Step 3:** `git revert` the plant, push. Expected: all jobs green; note the job duration (warm cache). Save the three run links.

### Task 3: Docs and story status

**Files:**
- Modify: `docs/backlog/epics/E01-platform.md` (S06 around line 240; line 86)
- Modify: `docs/backlog/epics/E09-web-panel.md` (E09-F01-S01 acceptance criteria)
- Modify: `docs/architecture/decisions/0015-code-inspection.md` (lines 13, 31, 32)
- Modify: `docs/architecture/deployment.md:26`

- [ ] **Step 1:** S06: status `Done`. Acceptance: keep the Ubuntu criterion as written (the outcome, full solution on Ubuntu with no fallback, goes into the notes and ADR-0015), remove the `.razor` criterion and note that it moved to E09-F01-S01 (owner decision). Notes: spec link; spike results (full `GameOver.slnx` on Linux, planted `CheckNamespace` in Agent and Host both reported, local cold 6 min 38 s, warm 2 min 37 s, cache 2.7 GB with the tool at 1.1 GB); separate cache key and why; runner durations and run links from Task 2.
- [ ] **Step 2:** E01 line 86: replace "CI wiring is E01-F04-S06" with "CI runs it in the `Code inspection` job (E01-F04-S06)".
- [ ] **Step 3:** E09-F01-S01: add the criterion "`.razor` coverage of the inspection gate is checked (a planted violation in a component is reported) and the result recorded in [ADR-0015](../../architecture/decisions/0015-code-inspection.md)."
- [ ] **Step 4:** ADR-0015: line 13 ends "and runs in CI in the `Code inspection` job". Line 31 says to check it in E09-F01-S01. Line 32 becomes: verified on Windows and on Ubuntu in CI with the full `GameOver.slnx`, including the `net11.0-windows` projects (E01-F04-S06), with the measured durations.
- [ ] **Step 5:** `deployment.md:26`: seven parallel jobs; add the code inspection gate (E01-F04-S06, [ADR-0015](decisions/0015-code-inspection.md)) to the list; drop "A later story adds the code inspection gate".
- [ ] **Step 6:** Grep `docs/` and `.agents/` (excluding older specs and plans) for `E01-F04-S06` and "Verified on Windows only". Expected: no stale future-tense mention left. Check the changed Markdown for em-dashes and hard wraps.

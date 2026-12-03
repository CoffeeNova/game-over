# Dependency license check in CI Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A `Licenses` job in `.github/workflows/ci.yml` checks the licenses of every NuGet package in `GameOver.slnx` against `build/license-allowlist.json`, fails the pull request on any other license, and lists all packages in the job summary.

**Architecture:** The third-party .NET local tool `nuget-license` reads `project.assets.json` of all projects after `dotnet restore GameOver.slnx`. Two JSON files in `build/` configure it: the allowlist (SPDX identifiers from ADR-0011) and version-pinned overrides with a reason. No own code.

**Tech Stack:** GitHub Actions, .NET SDK from `global.json`, `nuget-license` 4.0.19 (Apache-2.0).

**Spec:** `docs/superpowers/specs/2026-12-03-license-check-design.md`

## Global Constraints

- Every action pinned by full commit SHA with a version comment; reuse the SHAs already in `ci.yml`. Every job and step has an explicit plain-words `name` ([deploy.md](../../../.agents/rules/deploy.md)). `permissions` stay `contents: read`.
- JSON and YAML indent 2 spaces (`.editorconfig`). Markdown: no hard wraps, no em-dashes.
- Allowlist, exactly: `MIT`, `BSD-2-Clause`, `BSD-3-Clause`, `ISC`, `Zlib`, `PostgreSQL`, `Apache-2.0`, `MPL-2.0`, `LGPL-2.1-or-later`, `LGPL-3.0-only`, `LGPL-3.0-or-later`, `GPL-3.0-only`, `GPL-3.0-or-later`, `AGPL-3.0-only`, `AGPL-3.0-or-later`.
- Check command, exactly: `dotnet nuget-license -i GameOver.slnx -t -a build/license-allowlist.json -override build/license-overrides.json -o Markdown -err`.
- No DCO check (owner decision). No npm.
- No commits, pushes, or pull requests without the owner's explicit go (Task 4 asks first).

## Review Focus

- A planted disallowed license must fail with readable text naming the package: Task 1 Step 4 (local) and Task 4 Step 2 (CI).
- Transitive packages are checked: `Fare` is transitive only (through AutoFixture), so the check passing with its override and failing without it proves `-t` is in effect (Task 1 Steps 3 and 5).
- Override pinned to an exact version: a version bump of `Fare` makes the check fail until the entry is updated; the reason text says so (Task 1 Step 2, doc in Task 3).
- `List licenses` must never decide the job outcome and must still run after a failed check (Task 2 Step 1, observed in Task 4 Step 2).
- Windows-only packages are checked on the Ubuntu runner: the summary table of the first CI run contains `Avalonia.Win32` and `Avalonia.Angle.Windows.Natives` (Task 4 Step 1).

---

### Task 1: Tool and configuration

**Files:**
- Modify: `.config/dotnet-tools.json`
- Create: `build/license-allowlist.json`
- Create: `build/license-overrides.json`

- [ ] **Step 1: Pin the tool.** Add to `.config/dotnet-tools.json` (keep alphabetical order, after `jetbrains.resharper.globaltools`):

```json
    "nuget-license": {
      "version": "4.0.19",
      "commands": [
        "nuget-license"
      ],
      "rollForward": false
    }
```

Run `dotnet tool restore`. Expected: `nuget-license` restored. If the command name differs, use the name `dotnet tool restore` reports in the manifest and in every command of this plan.

- [ ] **Step 2: Write the two files.** `build/license-allowlist.json`: JSON array of the Global Constraints identifiers, in that order. `build/license-overrides.json`:

```json
[
  {
    "Id": "Fare",
    "Version": "2.1.1",
    "License": "MIT",
    "Reason": "Transitive through AutoFixture. The nuspec has only a licenseUrl, which returns 404. The repository license is MIT (https://api.github.com/repos/moodmosaic/Fare/license), checked 2026-12-03. Pinned to this version: verify the license again before updating the entry."
  }
]
```

- [ ] **Step 3: Run the check.** `dotnet restore GameOver.slnx`, then the check command. Expected: exit 0, no rows.

- [ ] **Step 4: Planted failure, local.** Temporarily change `Fare`'s `License` to `GPL-2.0-only`, run the check command. Expected: non-zero exit; output rows name `Fare`, `GPL-2.0-only`, `not found in list of supported licenses`. Restore the file.

- [ ] **Step 5: Override needed.** Run the check command without `-override build/license-overrides.json`. Expected: non-zero exit, error `Cannot determine License type` for `Fare` only.

### Task 2: CI job

**Files:**
- Modify: `.github/workflows/ci.yml` (add job after `formatting`)

- [ ] **Step 1: Add the job.** `licenses:`, `name: Licenses`, `runs-on: ubuntu-latest`, `timeout-minutes: 15`. Steps, with the same `uses:` lines as `linux-unit`:
  - `Check out repository`, `Set up .NET SDK` (`global-json-file: global.json`), `Cache NuGet packages` (same `path`, `key`, `restore-keys` as `linux-unit`).
  - `Restore .NET tools`: `dotnet tool restore`.
  - `Restore packages`, `id: restore`: `dotnet restore GameOver.slnx`.
  - `Check licenses`: the check command.
  - `List licenses`, `if: always() && steps.restore.outcome == 'success'`, run:

```bash
dotnet nuget-license -i GameOver.slnx -t -override build/license-overrides.json -o Markdown -fo licenses.md || true
{ echo "## NuGet package licenses"; echo; cat licenses.md; } >> "$GITHUB_STEP_SUMMARY"
```

`|| true` because only `Check licenses` decides the outcome; `cat` still fails the step if no table was written.

- [ ] **Step 2: Lint.** `actionlint .github/workflows/ci.yml` if installed; otherwise parse the YAML with any YAML parser. Expected: no errors.

### Task 3: Docs and story

**Files:**
- Modify: `docs/architecture/decisions/0011-license-agpl.md`
- Modify: `docs/architecture/decisions/0015-code-inspection.md` (Licensing section)
- Modify: `CONTRIBUTING.md` (DCO and Dependency licenses sections)
- Modify: `docs/architecture/deployment.md:26`
- Modify: `docs/operations/local-development.md` (new section `## Check dependency licenses` before `## Windows: reaching the Docker engine`)
- Modify: `docs/backlog/epics/E01-platform.md` (S04, around line 202)

- [ ] **Step 1: ADR-0011.** Add section `## License check` after `## Dependency compatibility`: CI job `Licenses` runs `nuget-license` on every package of `GameOver.slnx` (transitive, test-only, analyzers included; owner decision); allowlist `build/license-allowlist.json` mirrors the list above as SPDX identifiers; `build/license-overrides.json` holds version-pinned entries with a reason for packages whose license the tool cannot read; packages with a license file are classified from the file text; `.config/dotnet-tools.json` tools are not seen and are checked by hand when added. Add section `## Build-only tools`: `JetBrains.ReSharper.GlobalTools` (proprietary, never shipped, [ADR-0015](0015-code-inspection.md)); WiX joins it with its story (link to the existing WiX section). Add to the verified lists: `nuget-license` 4.0.19 (Apache-2.0, verified 2026-12-03 from NuGet). In Consequences, after the DCO sentence: the automated DCO check is deferred to the first external contribution (owner decision, E01-F04-S04), sign-off is checked in review until then.
- [ ] **Step 2: ADR-0015.** Licensing: "listed as a build-only tool in the license check of E01-F04-S04" becomes a link to ADR-0011 `Build-only tools`.
- [ ] **Step 3: CONTRIBUTING.md.** Replace "Pull requests with commits that lack the sign-off are rejected by CI (check added with the CI pipeline in E01-F04-S04)." with: sign-off is checked in review; an automated check comes with the first external contributions. In Dependency licenses add: CI checks every NuGet package against `build/license-allowlist.json`; how to run it locally (link to local-development.md); a package whose license the tool cannot read needs a `build/license-overrides.json` entry with a reason.
- [ ] **Step 4: deployment.md.** Six parallel jobs; add the license check (E01-F04-S04) to what runs today; drop "license and DCO check (E01-F04-S04)" from later stories.
- [ ] **Step 5: local-development.md.** New section with `dotnet tool restore`, `dotnet restore GameOver.slnx`, and the check command; one line on what to do on failure (choose another package, or add an override with a reason after reading the license).
- [ ] **Step 6: Story.** S04 acceptance criteria: drop the DCO line; build-only tools "listed separately with a reason in ADR-0011"; exceptions "require an entry with a reason in `build/license-overrides.json`". Notes: design link; tool choice (owner decision, own code rejected); DCO deferred (owner decision, reason: only the owner commits); spike facts from the spec (137 packages, Linux equals Windows, file licenses read from text, only `Fare` overridden, about 17 s); tools manifest gap; npm deferred. Status stays `Todo` until Task 4 is done, then `Done` with run links.
- [ ] **Step 7: Stale mentions.** Grep `*.md` (outside `docs/superpowers/`) for `DCO` and `E01-F04-S04`. Expected: no text left that promises a CI DCO check.

### Task 4: Verify on GitHub (owner approval required)

- [ ] **Step 1:** Ask the owner for permission to commit, push `feature/e01-f04-s04-license-check`, and open a pull request. With approval: commit (`ci: Add dependency license check`, signed off), push, open the PR. Expected: `Licenses` green; job summary lists all packages, including `Avalonia.Win32` and `Avalonia.Angle.Windows.Natives`.
- [ ] **Step 2:** Throwaway commit `test: Plant disallowed license (revert before merge)` changing `Fare`'s `License` to `GPL-2.0-only`. Push. Expected: `Licenses` fails at `Check licenses` naming `Fare`; `List licenses` still runs; other jobs green.
- [ ] **Step 3:** `git revert` the plant, push. Expected: all jobs green. Put the three run links and the job duration into the story notes, set status `Done`, commit the docs, push. The PR stays open for the owner to merge.

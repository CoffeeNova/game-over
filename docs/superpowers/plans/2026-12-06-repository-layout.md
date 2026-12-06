# Repository Layout Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Move the whole .NET workspace into `src/`, put all test projects under `src/tests/<category>/` as a flat list, lowercase every folder that is not part of a namespace, and delete `spikes/`.

**Architecture:** `src/` becomes the .NET workspace root: solution, filters, MSBuild props, `global.json`, `nuget.config`, `.editorconfig`, `.csharpierrc`, and `.config/dotnet-tools.json` live there, and every `dotnet` command runs with `src/` as the working directory. The repository root keeps only repository-wide files. The architecture tests switch from "repository root" to "source root" (the folder with `GameOver.slnx`) and classify projects by the new lowercase paths.

**Tech Stack:** .NET 11 SDK, MSBuild, NUnit/Shouldly (architecture tests), GitHub Actions, Docker BuildKit.

**Spec:** the decisions below (agreed with the owner in chat on 2026-12-06). There is no separate spec document.

## Decisions

- Root keeps: `.agents/`, `.github/`, `.vscode/`, `bruno/`, `build/`, `deploy/`, `docs/`, `src/`, `.gitattributes`, `.gitignore`, `AGENTS.md`, `CONTRIBUTING.md`, `LICENSE`, `README.md`, `opencode.json`.
- Moves from root to `src/`: `global.json`, `nuget.config`, `Directory.Build.props`, `Directory.Packages.props`, `GameOver.slnx`, `server.slnf`, `linux.slnf`, `windows.slnf`, `.editorconfig`, `.csharpierrc`, `.config/`.
- All `dotnet` commands (build, test, tool restore, csharpier, ef) run from `src/`.
- Folders are lowercase unless they are part of a namespace. Multi-word folders are kebab-case (`building-blocks`). Folders inside a project keep their current names: they are namespace folders, or `Properties/` (fixed SDK convention for `launchSettings.json`), or already lowercase (`wwwroot/`, `build/`).
- A module folder is the kebab-case of the module name in the project name (`GameOver.AuditLog.Api` lives in `server/modules/audit-log/`).
- Test categories: `src/tests/unit/`, `src/tests/integration/`, `src/tests/e2e/` (created with the first e2e test, not now), `src/tests/fitness/` (architecture and quality tests). Projects sit flat inside their category.
- `spikes/` is deleted; future spikes go into `.scratch/` (git-ignored). Links to the deleted spike point to the last commit that has it: `https://github.com/CoffeeNova/game-over/tree/faa2a9a/spikes/openiddict`.
- `docs/superpowers/**` (past plans and specs) is a historical record and is not updated.

## Path mapping

Apply this table everywhere a path appears (csproj, slnx, slnf, workflows, Dockerfile, rules, docs). Folders inside projects do not change.

| Old | New |
|---|---|
| `src/Server/BuildingBlocks/` | `src/server/building-blocks/` |
| `src/Server/Host/` (incl. `openapi/`) | `src/server/host/` |
| `src/Server/Modules/<Module>/` | `src/server/modules/<module>/` (`devices`, `families`, `identity`, `notifications`, `policies`, `realtime`, `security`, `usage`) |
| `src/Shared/Contracts/`, `Policy/`, `Theming/` (incl. `themes/`) | `src/shared/contracts/`, `policy/`, `theming/` |
| `src/Web/Panel/` | `src/web/panel/` |
| `src/Windows/` | `src/windows/` |
| `tests/Directory.Build.props` | `src/tests/Directory.Build.props` |
| `tests/**/GameOver.*.UnitTests/` | `src/tests/unit/GameOver.*.UnitTests/` |
| `tests/**/GameOver.*.IntegrationTests/` | `src/tests/integration/GameOver.*.IntegrationTests/` |
| `tests/GameOver.ArchitectureTests/`, `tests/GameOver.QualityTests/` | `src/tests/fitness/GameOver.ArchitectureTests/`, `src/tests/fitness/GameOver.QualityTests/` |

Command mapping (docs, AGENTS.md, workflows): `dotnet build server.slnf` stays the same text but is run from `src/`; `--project tests/GameOver.QualityTests/...` becomes `--project tests/fitness/GameOver.QualityTests/...`, and so on by the table with the `src/` prefix dropped.

## Global Constraints

- Use `git mv` for every move so history follows the files. Case-only renames on Windows go through a temporary name (`git mv Server server_tmp; git mv server_tmp server`).
- Never edit files under `docs/superpowers/`.
- No em-dashes; no hard-wrapped Markdown paragraphs; English only.
- `.agents/rules/*.md` `paths` frontmatter stays a single comma-separated string.
- Do not weaken architecture tests: rules stay the same, only paths and root discovery change, and ADR-0014 is updated in the same change.
- No commits (the owner commits).

## Review Focus

1. A path that differs only in case works on Windows and fails on Linux CI (ProjectReference, slnx, slnf, Docker `COPY`, workflow paths). Task 3 adds a case-sensitive checker; Task 6 builds the API image (Linux file system).
2. Running `dotnet` from the repository root silently uses the newest SDK and the VSTest runner. Task 3 verifies `dotnet --version` from `src/` matches `global.json`, and Task 8 documents "run from `src/`" in every command list.
3. The first pull request after the move has no OpenAPI document at the new path on `main`, so `build/check-openapi-breaking.sh` reports "nothing to compare" and passes. Expected for this change (no API change); the PR description says so.
4. Test projects now live under the source root that the architecture tests scan; they must be skipped, not reported as unclassified. Covered by `Load_SkipsProjectsUnderTests` in Task 4.
5. Snapshot files must keep `eol=lf` at the new path. Task 5 checks `git ls-files --eol` on them.

---

### Task 1: Baseline

- [ ] **Step 1: Record the current state**

Run from the repository root: `dotnet build linux.slnf` and `dotnet test --project tests/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`.
Expected: both succeed. If not, stop and report: the move must start from green.

- [ ] **Step 2: Remove build output**

Delete every `bin/` and `obj/` folder under `src/` and `tests/` (PowerShell: `Get-ChildItem src,tests -Recurse -Directory -Include bin,obj | Remove-Item -Recurse -Force`). Do not run `git clean -X`: it would also delete the owner's `.idea/` and `*.DotSettings.user`.

### Task 2: Move files

**Files:** every path in the Decisions and Path mapping sections; delete `spikes/`.

- [ ] **Step 1: Move workspace files into `src/`** with `git mv` (list in Decisions).
- [ ] **Step 2: Lowercase source folders** per the mapping table, two-step `git mv` for case-only renames.
- [ ] **Step 3: Move test projects** into `src/tests/unit/`, `src/tests/integration/`, `src/tests/fitness/` by project-name suffix, and `tests/Directory.Build.props` to `src/tests/`. Remove the then-empty `tests/` tree.
- [ ] **Step 4: Delete `spikes/`** with `git rm -r spikes`.
- [ ] **Step 5: Check the result**

Run: `git status --short | Select-String -NotMatch '^R'` (PowerShell).
Expected: only `D` lines for `spikes/`; everything else shows as renames. `Get-ChildItem -Force` in the root lists exactly the root set from Decisions plus the owner's ignored local folders (`.idea/`, `TestResults/`, `*.DotSettings.user`).

### Task 3: Fix project paths

**Files:**
- Modify: every `*.csproj` with a `ProjectReference` (relative `..\` paths: new casing; test projects also get a new depth, for example `src/tests/unit/GameOver.Devices.UnitTests/` references `..\..\..\server\modules\devices\GameOver.Devices.Application\GameOver.Devices.Application.csproj`).
- Modify: `src/GameOver.slnx`: project paths relative to `src/`; solution folders mirror the new disk layout (`/server/building-blocks/`, `/server/modules/devices/`, ..., `/tests/unit/`, `/tests/integration/`, `/tests/fitness/`).
- Modify: `src/server.slnf`, `src/linux.slnf`, `src/windows.slnf`: `"path": "GameOver.slnx"` stays; project paths relative to `src/`, same project sets as before.
- Modify: `.vscode/settings.json`: `"dotnet.defaultSolution": "src/GameOver.slnx"`.
- Unchanged but verify: `src/tests/Directory.Build.props` (its `GetPathOfFileAbove` import now finds `src/Directory.Build.props`), `src/server/host/GameOver.Host/GameOver.Host.csproj` `OpenApiDocumentsDirectory` (`../openapi`), `src/shared/theming/GameOver.Shared.Theming/build/GameOver.Shared.Theming.targets` (`../../themes`).

- [ ] **Step 1: Write a case-sensitive path checker** as a temporary script in the session scratchpad (Python allowed, not committed). Input: the repository root. It reads every `ProjectReference Include`, `Import Project` with a literal path, every `Project Path` in `src/GameOver.slnx`, every project in the three `.slnf` files, resolves each relative to its file, and reports every path that is not an exact-case match in `git ls-files` output (stage moved files first with `git add -A` so `ls-files` sees them, or compare against the working tree with a case-sensitive directory walk). Exit code 1 on any miss.
- [ ] **Step 2: Run the checker before fixing.** Expected: FAIL with many misses (confirms it detects old paths).
- [ ] **Step 3: Fix all paths** listed under Files.
- [ ] **Step 4: Run the checker.** Expected: no misses, exit code 0.
- [ ] **Step 5: Build from `src/`**

Run in `src/`: `dotnet --version` (expected: matches `global.json`, 11.0.1xx), then `dotnet build GameOver.slnx`.
Expected: build succeeds with no warnings. `git status` shows no change to `src/server/host/openapi/gameover-api-v1.json` content.

### Task 4: Architecture tests on the new layout

**Files:**
- Modify: `src/tests/fitness/GameOver.ArchitectureTests/Graph/ProjectClassifier.cs`
- Modify: `src/tests/fitness/GameOver.ArchitectureTests/Graph/ProjectGraph.cs`
- Modify: callers of `ProjectGraph.FindRepositoryRoot` (`RealGraph.cs`, `ProjectGraphLoaderTests.cs`)
- Test: `src/tests/fitness/GameOver.ArchitectureTests/Graph/ProjectClassifierTests.cs`, `ProjectGraphLoaderTests.cs`

**Interfaces:**
- `ProjectClassifier.Classify(string relativeDirectory, string projectName)`: `relativeDirectory` is now relative to the source root, without a `src/` segment (`server/modules/devices/GameOver.Devices.Api`).
- `ProjectGraph.FindSourceRoot()` replaces `FindRepositoryRoot()`: returns the folder that contains `GameOver.slnx`.
- `ProjectGraph.Load(string sourceRoot)`: scans `sourceRoot` for `*.csproj`, skipping `bin`, `obj`, and every project whose first relative segment is `tests`. Reads default target frameworks from `sourceRoot/Directory.Build.props`.

- [ ] **Step 1: Update classifier test data and add cases**

In `ProjectClassifierTests`, rewrite every directory in the existing cases by the mapping table without the `src/` prefix (negative cases keep their intent, for example `tools/GameOver.Tools`). Add:
```csharp
// Known kinds
("server/modules/audit-log/GameOver.AuditLog.Api", "GameOver.AuditLog.Api") => new ModuleLayerKind("AuditLog", "Api")
("server/building-blocks/GameOver.BuildingBlocks.Domain", "GameOver.BuildingBlocks.Domain") => new BuildingBlockKind("Domain")
// Unknown
("server/modules/Devices/GameOver.Devices.Api", "GameOver.Devices.Api")       // folder not kebab-case
("server/BuildingBlocks/GameOver.BuildingBlocks.Domain", "GameOver.BuildingBlocks.Domain")
("Server/host/GameOver.Host", "GameOver.Host")
("src/server/host/GameOver.Host", "GameOver.Host")                            // old src-prefixed form
```
`ModuleLayerKind.Module` is the PascalCase name from the project name (`"Devices"`), as before.

- [ ] **Step 2: Add `Load_SkipsProjectsUnderTests`** in `ProjectGraphLoaderTests`: temp source root with `server/host/GameOver.Host/GameOver.Host.csproj` and `tests/unit/GameOver.Host.UnitTests/GameOver.Host.UnitTests.csproj`; assert `graph.Projects.Keys` contains `GameOver.Host` and not `GameOver.Host.UnitTests`. Drop the `src/` prefix from the temp paths in the existing loader tests.
- [ ] **Step 3: Run the tests to verify they fail**

Run in `src/`: `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`
Expected: FAIL in the new and rewritten classifier cases and in `Load_SkipsProjectsUnderTests`.

- [ ] **Step 4: Implement** the Interfaces above. In the classifier, match `["server", "host", _]`, `["server", "building-blocks", _]`, `["server", "modules", var folder, _]`, `["shared", var folder, _]`, `["web", var folder, _]`, `["windows", _]`. For modules, take the module name from the project name (`GameOver.<Module>.<Layer>`) and require `folder == KebabCase(module)`; for shared and web, require `folder == KebabCase(name)` where `name` comes from `GameOver.Shared.<Name>` / `GameOver.Web.<Name>`. `KebabCase` is a private static helper: lowercase, `-` before each upper-case letter that follows a lower-case letter or digit. Update the `ProjectGraph` and `ProjectKind` doc comments that mention `src/`.
- [ ] **Step 5: Run the tests to verify they pass.** Same command. Expected: PASS, including `Unclassified` on the real graph (no unknown projects).

### Task 5: Path-dependent tests and file-scoped settings

**Files:**
- Modify: `src/tests/unit/GameOver.Shared.Theming.UnitTests/RepositoryPaths.cs`: rename to `SourcePaths` (root = folder with `GameOver.slnx`), `ThemesDirectory` = `shared/theming/themes`, exception text "Source root with GameOver.slnx was not found.".
- Modify: snapshot paths in `Emitters/AxamlEmitterTests.cs`, `CssEmitterTests.cs`, `SchemaEmitterTests.cs` to source-relative paths (`tests/unit/GameOver.Shared.Theming.UnitTests/Snapshots/light.axaml`, `shared/theming/themes/theme.schema.json`).
- Modify: `src/.editorconfig` section headers to be relative to `src/`: `[server/host/openapi/*.json]`, `[server/modules/**/Persistence/Migrations/*.cs]`, `[shared/**.cs]`, `[tests/**.cs]`, `[tests/fitness/GameOver.ArchitectureTests/Code/Fixtures/**.cs]`.
- Modify: `.gitattributes`: `src/shared/theming/themes/*.json`, `src/tests/unit/GameOver.Shared.Theming.UnitTests/Snapshots/*`, `src/server/host/openapi/*.json`.
- Modify: `.gitignore`: add `.scratch/` with a one-line comment (throwaway spikes and experiments).
- Check: `src/tests/fitness/GameOver.QualityTests/Inspection/CodeInspectionTests.cs` needs no change (it finds the folder with `GameOver.slnx`, which is now `src/`, and runs `dotnet tool restore` there).

- [ ] **Step 1: Apply the edits** listed under Files.
- [ ] **Step 2: Run unit tests.** In `src/`: `dotnet test --solution linux.slnf`. Expected: PASS (integration tests need Docker running).
- [ ] **Step 3: Check line-ending attributes.** In the root: `git add -A; git ls-files --eol src/tests/unit/GameOver.Shared.Theming.UnitTests/Snapshots src/shared/theming/themes src/server/host/openapi`. Expected: every line shows `attr/text eol=lf`.
- [ ] **Step 4: Formatting and inspection gate.** In `src/`: `dotnet tool restore`, `dotnet csharpier format .` on changed files, `dotnet csharpier check .`, then `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no findings; in particular no `CheckNamespace` finding (proves namespace folders kept their names).

### Task 6: CI and container image

**Files:**
- Modify: `.github/workflows/ci.yml`: add workflow-level `defaults: run: working-directory: src`. In every job: `global-json-file: src/global.json`; cache keys hash `'src/global.json', 'src/Directory.Packages.props', 'src/**/Directory.Build.props', 'src/**/*.csproj'` (inspection job also `'src/.config/dotnet-tools.json'`); test module globs `tests/unit/*/bin/Debug/*/GameOver.*.UnitTests.dll` and `tests/integration/*/bin/Debug/*/GameOver.*.IntegrationTests.dll`; projects `tests/fitness/GameOver.ArchitectureTests/...`, `tests/fitness/GameOver.QualityTests/...`, `tests/unit/GameOver.Windows.Agent.UnitTests/...`, `tests/integration/GameOver.Windows.IntegrationTests/...`; license check `-a ../build/license-allowlist.json -override ../build/license-overrides.json`. Step names unchanged.
- Modify: `.github/workflows/api-contract.yml`: `global-json-file: src/global.json`, cache keys as above, `Build API host` step gets `working-directory: src` and builds `server/host/GameOver.Host/GameOver.Host.csproj`; the up-to-date check uses `src/server/host/openapi/` and its error text says "Build the host (dotnet build server.slnf in src/) and commit src/server/host/openapi/." The breaking-change step stays at the root.
- Modify: `build/check-openapi-breaking.sh`: `document=src/server/host/openapi/gameover-api-v1.json`.
- Modify: `deploy/docker/api.Dockerfile`: `WORKDIR /source`; `COPY src/.editorconfig src/global.json src/nuget.config src/Directory.Build.props src/Directory.Packages.props src/`; `COPY src/server/ src/server/`; `COPY src/shared/ src/shared/`; `WORKDIR /source/src`; publish `server/host/GameOver.Host/GameOver.Host.csproj` with the same options. Keep the comment about `.editorconfig`.
- Modify: `deploy/docker/api.Dockerfile.dockerignore`: replace `tests/`, `src/Windows/`, `src/Web/`, `spikes/` with `src/tests/`, `src/windows/`, `src/web/`, `.scratch/`.

- [ ] **Step 1: Apply the edits** listed under Files.
- [ ] **Step 2: Build the API image** (Linux file system, catches case mismatches in server and shared projects). In the root: `docker buildx build -f deploy/docker/api.Dockerfile --platform linux/amd64 -t gameover-api:layout-check .` Expected: succeeds. Remove the image afterwards.
- [ ] **Step 3: Check the dev compose file.** In the root: `docker compose -f deploy/compose/docker-compose.dev.yml config`. Expected: valid (context `../..` is unchanged).
- [ ] **Step 4: Lint workflows** if `actionlint` is available; otherwise re-read both workflow diffs line by line against this task.

### Task 7: Agent rules, ADRs, and docs

**Files:**
- Modify: `.agents/rules/backend.md` `paths`: `"src/server/**, src/shared/**, src/tests/*/GameOver.BuildingBlocks.*/**, src/tests/*/GameOver.Host.*/**, src/tests/*/GameOver.Devices.*/**, src/tests/*/GameOver.Families.*/**, src/tests/*/GameOver.Identity.*/**, src/tests/*/GameOver.Notifications.*/**, src/tests/*/GameOver.Policies.*/**, src/tests/*/GameOver.Realtime.*/**, src/tests/*/GameOver.Security.*/**, src/tests/*/GameOver.Usage.*/**"`; add a bullet: a new module adds `src/tests/*/GameOver.<Module>.*/**` to these paths. Update body paths (module structure `src/server/modules/<module>/`, launchSettings path).
- Modify: `.agents/rules/web.md` `paths`: `"src/web/**, src/tests/*/GameOver.Web.*/**"`.
- Modify: `.agents/rules/windows-client.md` `paths`: `"src/windows/**, src/tests/*/GameOver.Windows.*/**"`.
- Modify: `.agents/rules/csharp.md`, `.agents/rules/csharp-style.md` `paths`: `"src/**/*.cs, src/**/*.razor"`; body paths by the mapping table.
- Modify: `.agents/rules/deploy.md`: C# scripts in `build/scripts/` run from `src/` (`dotnet run ../build/scripts/<name>.cs -- <args>`) and set `RestoreConfigFile` to `src/nuget.config` in `build/scripts/Directory.Build.props` ([restore properties](https://learn.microsoft.com/en-us/nuget/reference/msbuild-targets#restore-properties)).
- Modify: `AGENTS.md`: Repository layout block (new tree), Commands section ("Run from `src/`"; `dotnet tool restore` also from `src/`), inspection gate path, "tests/ mirroring src/" replaced with the categories.
- Modify: `.agents/project-context.md`, `.agents/workflow.md`, `README.md` (`[global.json](src/global.json)`, commands), `CONTRIBUTING.md`.
- Create: `docs/architecture/decisions/0021-repository-layout.md` (Status: Accepted; date 2026-12-06): the Decisions section of this plan as the decision; consequences: run `dotnet` from `src/`, editor settings from `.editorconfig` no longer apply to files outside `src/`, folder names are checked by the architecture tests, spikes are not committed. Add it wherever ADR-0020 is listed (find with `git grep -n "0020-snake-case"`).
- Modify: `docs/architecture/decisions/0014-clean-architecture-modules.md`: paths by the mapping table; the Enforcement section states that a module folder is the kebab-case of the module name and that test projects under `src/tests/` are not classified.
- Modify: `docs/architecture/decisions/0008-identity-openiddict.md` and `docs/backlog/epics/E02-identity.md`: links to `spikes/openiddict` point to `https://github.com/CoffeeNova/game-over/tree/faa2a9a/spikes/openiddict` (README link: `.../blob/faa2a9a/spikes/openiddict/README.md`); text that says new spike code goes into `spikes/` says `.scratch/` and that only the findings are committed (also `E01-platform.md` line about `spikes/hosting/`).
- Modify: every other file under `docs/` except `docs/superpowers/**` that contains an old path or command (find with `git grep -n -E "src/(Server|Shared|Web|Windows)|tests/|global\.json|\.slnf" -- docs ':!docs/superpowers'`), by the mapping tables.

- [ ] **Step 1: Apply the edits** listed under Files. The bulk doc path replacement is mechanical and may be delegated; review its diff.
- [ ] **Step 2: Check for leftovers.** In the root: `git grep -n -E "src/(Server|Shared|Web|Windows)|(^|[^/])tests/(Server|Shared|Web|Windows|GameOver)|spikes/" -- . ':!docs/superpowers'`. Expected: only the commit-pinned GitHub links to `spikes/openiddict`.
- [ ] **Step 3: Check relative links** in changed Markdown files resolve (for example with a scratchpad script that checks every `](relative/path)` target exists). Expected: no broken links.

### Task 8: Final verification

- [ ] **Step 1: Full run from `src/`** (Docker running): `dotnet build linux.slnf`, `dotnet test --solution linux.slnf`, `dotnet test --solution windows.slnf`, `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`, `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`, `dotnet csharpier check .`. Expected: all pass, inspection reports no findings.
- [ ] **Step 2: Rerun the case checker from Task 3.** Expected: exit code 0.
- [ ] **Step 3: Root listing.** `git ls-files | ForEach-Object { ($_ -split '/')[0] } | Sort-Object -Unique`. Expected: exactly the root set from Decisions.
- [ ] **Step 4: Report** to the owner: what moved, the verification output, and that the first PR's OpenAPI breaking check has no base document to compare (Review Focus 3). Local leftovers the owner may delete: root `.idea/` and `TestResults/` (Rider and test runs now create them under `src/`).

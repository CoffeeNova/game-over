# Code inspection in CI (E01-F04-S06)

## Intent

A pull request with code that `inspectcode` reports at warning level or above fails CI, so ReSharper findings never reach `main`. Today the gate ([ADR-0015](../../architecture/decisions/0015-code-inspection.md)) runs only when an author or agent runs it locally.

## Goals

- A `Code inspection` job in `.github/workflows/ci.yml` runs `dotnet tool restore` and `dotnet test --project tests/GameOver.QualityTests/GameOver.QualityTests.csproj` on every pull request, push to `main`, and manual run. A finding fails the job; the log names rule, file, and line.
- The job runs on `ubuntu-latest`, stays under 10 minutes, and caches the NuGet packages including `JetBrains.ReSharper.GlobalTools`.

## Non-goals

- Changes to `GameOver.QualityTests` or `.editorconfig` severities.
- SARIF upload to GitHub code scanning, annotations, or a job summary: the test's failure message already lists rule, file, and line.
- The `.razor` coverage check: moved to E09-F01-S01, the first story with components (owner decision). S06 is marked Done without it.

## Spike (2026-12-04)

Run locally in `mcr.microsoft.com/dotnet/sdk:11.0` (SDK 11.0.100, linux/amd64) on a `git archive` copy of `main` at `c9db8da`:

- The unchanged gate passed on the full `GameOver.slnx`, including the five `net11.0-windows` projects: build and inspection work on Linux without `EnableWindowsTargeting` or a solution filter. Cold NuGet cache: 6 min 38 s.
- Planted namespace mismatches (`CheckNamespace`) in `GameOver.Windows.Agent` and `GameOver.Host` failed the gate with exactly those two findings, each with rule, file, and line. Warm NuGet cache: 2 min 37 s.
- NuGet cache after the run: 2.7 GB, of which `jetbrains.resharper.globaltools` is 1.1 GB.

So the story's fallback (inspect `linux.slnf` on Ubuntu plus the Windows-only projects on a Windows runner) is not needed.

## Design

New job in `.github/workflows/ci.yml`, after `licenses`, following [deploy.md](../../../.agents/rules/deploy.md) (pinned actions by SHA, explicit names, `contents: read`):

- `code-inspection:` with `name: Code inspection`, `runs-on: ubuntu-latest`, `timeout-minutes: 15` like the other jobs. No `needs:`; it runs in parallel.
- Steps: `Check out repository`, `Set up .NET SDK` (same pinned actions, `global-json-file: global.json`), `Cache NuGet packages and .NET tools`, `Restore .NET tools` (`dotnet tool restore`), `Code inspection` (`dotnet test --project tests/GameOver.QualityTests/GameOver.QualityTests.csproj`).
- Cache: `path: ~/.nuget/packages`, its own key `nuget-inspection-${{ runner.os }}-<hash>` where the hash covers the files of the existing key plus `.config/dotnet-tools.json`, and `restore-keys: nuget-inspection-${{ runner.os }}-`. A separate key keeps the 1.1 GB tool out of the other jobs' caches; adding the tools manifest to the hash writes a new cache entry on a tool version bump.
- The test restores tools itself too; the explicit `Restore .NET tools` step keeps a tool download failure visible as its own step, as the story asks.

## Verification

- Locally: the gate passes on Windows (definition of done); the workflow YAML parses (`actionlint` if available).
- On GitHub (needs the owner's go for commit, push, and pull request): first run green; a throwaway commit with a planted `CheckNamespace` violation fails `Code inspection` naming it while the other jobs pass; after the revert the run is green. Record run links and the job duration with a cold and a warm cache in the story notes.

## Docs to update

- `E01-platform.md`: S06 status Done, `.razor` criterion removed and pointed at E09-F01-S01, notes with spike, design, and run links; the S04 note "CI wiring is E01-F04-S06" (line 86) updated.
- `E09-web-panel.md`: E09-F01-S01 gets the `.razor` coverage criterion.
- ADR-0015: CI runs the gate on Linux with the full solution (replace "Verified on Windows only"); the `.razor` consequence points to E09-F01-S01.
- `docs/architecture/deployment.md` line 26: seven jobs, inspection gate listed as running today.

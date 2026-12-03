# Formatting check in CI (E01-F04-S03)

## Intent

A pull request with C# code that CSharpier would reformat fails CI, so formatting drift never reaches `main`. Today `ci.yml` runs no formatting check, although `AGENTS.md` says `dotnet csharpier check .` runs "as CI does".

## Goals

- CI runs `dotnet csharpier check .` on every pull request, push to `main`, and manual run; a misformatted file fails the workflow.

## Non-goals

- `dotnet format style` and `dotnet format analyzers` (owner decision, see Approaches). The build already enforces code style and analyzer rules.
- License check and DCO (E01-F04-S04), inspection gate (E01-F04-S06).

## Approaches

Probe on a throwaway worktree (2026-12-03): planted a block-scoped namespace (IDE0161), an unused using (IDE0005), and a misnamed private field (IDE1006). Each failed `dotnet build`, because `Directory.Build.props` sets `EnforceCodeStyleInBuild` and `TreatWarningsAsErrors`; `dotnet format style` and `analyzers` reported only rules the build had already failed on. Only a whitespace plant passed the build, and only CSharpier caught it. Each `dotnet format` command took 80 to 90 s on `linux.slnf`; `csharpier check` took under 2 s. All checks pass on the current tree.

1. **CSharpier only, in its own job (chosen, owner decision).** Fast, no duplicate checks, a separate `Formatting` result on the pull request. The story text is amended to drop `dotnet format`.
2. **As the story was written**, CSharpier plus both `dotnet format` commands. About 3 extra minutes per run for no extra coverage.
3. **CSharpier as a step of `Linux unit`.** Saves one runner, but a formatting failure shows up as a unit test job failure.

## Design

New job in `.github/workflows/ci.yml`, following [deploy.md](../../../.agents/rules/deploy.md) (pinned actions, explicit names):

- `formatting:` with `name: Formatting`, `runs-on: ubuntu-latest`, `timeout-minutes: 15` like the other jobs.
- Steps: `Check out repository`, `Set up .NET SDK` (same pinned actions and `global-json-file`), `Restore .NET tools` (`dotnet tool restore`), `Check formatting` (`dotnet csharpier check .`).
- No build and no `needs:`: it runs in parallel with the test jobs.

Builder's call: `dotnet tool restore` restores every pinned tool, including `JetBrains.ReSharper.GlobalTools` (large). If the restore takes noticeably long on the runner, cache `~/.nuget/packages` with a key from the hash of `.config/dotnet-tools.json`; record the measured time in the story notes.

## Verification

- Locally: `dotnet tool restore` and `dotnet csharpier check .` pass; `actionlint` on `ci.yml` if available.
- On GitHub: push the branch and open a pull request. A throwaway commit with a misformatted `.cs` file fails the `Formatting` job; it is reverted before merge and the final run is green. Run links go into the story notes.

## Docs to update

- `E01-platform.md`: S03 acceptance text amended (CSharpier only, reason and probe in notes), status Done.
- `docs/architecture/deployment.md` section on CI: formatting check is no longer future work.

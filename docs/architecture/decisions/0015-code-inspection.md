# ADR-0015: Code inspection with JetBrains InspectCode

Status: Accepted

## Context

Roslyn analyzers run in `dotnet build` and already fail the build on warnings ([Directory.Build.props](../../../src/Directory.Build.props), [.editorconfig](../../../src/.editorconfig)). They do not cover everything the owner works with in Rider: namespace and folder mismatch (`CheckNamespace`), redundant `record class`, unused accessors, redundant braces, and similar ReSharper inspections. Most code is written by AI agents, so the rules must be checked by a command that fails, not only described in rule files. The repository must stay checkable on a machine without Rider and in CI.

## Decision

- Use the JetBrains ReSharper command line tool `inspectcode`, installed as the .NET local tool `JetBrains.ReSharper.GlobalTools` and pinned in [`src/.config/dotnet-tools.json`](../../../src/.config/dotnet-tools.json) (`dotnet tool restore` in `src/`, command `dotnet jb inspectcode`). Rider is not required.
- The gate is the test `Solution_HasNoWarningsOrErrors` in `src/tests/fitness/GameOver.QualityTests`. It restores tools, builds `GameOver.slnx`, runs `inspectcode --severity=WARNING` with the MSBuild of the SDK that `global.json` selects (`--toolset-path`, `--dotnetcoresdk`; otherwise the tool prefers a Visual Studio MSBuild, which may not load projects of a newer SDK and then inspects nothing), reads the SARIF report, and fails on any finding at warning level or above, listing rule, file, and line. Run it from `src/` with `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`.
- The test takes one to two minutes, so `GameOver.QualityTests` is in `GameOver.slnx` but not in `linux.slnf`, `server.slnf`, or `windows.slnf`. It is part of the definition of done ([workflow](../../../.agents/workflow.md)) and runs in CI in the `Code inspection` job of `.github/workflows/ci.yml` (E01-F04-S06).
- Rule severities are configured in `.editorconfig` (`resharper_<rule>_highlighting`, `dotnet_diagnostic.<id>.severity`). Turning a rule off needs a comment with the reason next to it. A single occurrence is suppressed in code with `// ReSharper disable once <Rule> : <reason>`.
- `Html.Obsolete` is off for the email templates of the Notifications module. Email clients need the obsolete attributes, and an HTML suppression comment would be sent to every recipient.
- When a ReSharper and a Roslyn rule contradict each other (seen: IDE0011 requires braces on an `else if` chain that RemoveRedundantBraces calls redundant), restructure the code so that neither fires.
- Pin the tool version. Findings and supported language features change between versions: 2025.3.1 does not parse the C# 15 keywords `union` and `closed` and reported 41 false errors, 2026.3.0.2 reports none (observed 2026-12-01 on this repository). A version bump is a deliberate change that fixes the new findings in the same pull request.

## Licensing

The tool is free but proprietary ([License Agreement for ReSharper Command Line Tools](https://jetbrains.com/resharper/buy/command_line_license.html), version 1.3): no redistribution, no reverse engineering. Consequences: it is fetched from NuGet only, never committed, never shipped in an artifact, and listed in the [build-only tools](0011-license-agpl.md#build-only-tools) of ADR-0011. It does not affect the license of the project ([ADR-0011](0011-license-agpl.md)).

## Alternatives

- Roslyn analyzers only: already in place and fast, but they lack the ReSharper-only rules. They stay as the first layer.
- Rider or ReSharper in the IDE: needs a licensed IDE, cannot run headless in CI.
- Other static analysis services (for example SonarQube): not evaluated.

## Consequences

- The definition of done gets a two-minute check; agents get a concrete list of findings to fix instead of a style description.
- `inspectcode` logs a Razor source generator error (`TypeLoadException`) on this solution. Whether `.razor` files are inspected completely is not verified; check it when the first components exist (E09-F01-S01).
- Works on Windows and on Linux with the full `GameOver.slnx`, including the `net11.0-windows` projects; no solution filter or Windows runner is needed. Verified in E01-F04-S06 (2026-12-04): in a local `mcr.microsoft.com/dotnet/sdk:11.0` container, planted violations in `GameOver.Windows.Agent` and `GameOver.Host` were both reported, and the gate took 6 min 38 s with a cold NuGet cache and 2 min 37 s with a warm one. On the GitHub `ubuntu-latest` runner the whole `Code inspection` job takes about 2 to 2.5 minutes, and a planted violation fails it naming rule, file, and line (run links in E01-F04-S06).
- The tool is a third-party dependency of the development process: if JetBrains changes its terms, the gate must be replaced.

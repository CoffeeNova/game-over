# Dependency license check in CI (E01-F04-S04)

## Intent

The repository is public and licensed AGPL-3.0-or-later ([ADR-0011](../../architecture/decisions/0011-license-agpl.md)). A pull request that brings in a NuGet package, direct or transitive, under a license outside the ADR-0011 allowlist must fail CI, so an incompatible license never reaches `main` unnoticed.

## Goals

- CI checks the licenses of every NuGet package of every project in `GameOver.slnx`, including transitive packages, test-only packages, analyzers, and source generators (owner decision: every package, not only shipped ones). Nobody has to judge what ships.
- CI lists all packages with their licenses on every run, also when the check passes.
- The allowlist lives in `build/license-allowlist.json` and mirrors ADR-0011. Exceptions need an entry with a reason.
- Build-only tools that are never shipped are listed separately with a reason.

## Non-goals

- DCO check (owner decision): only the owner commits, so a sign-off check in CI adds nothing today. The automated check is deferred to the first external contribution, when ADR-0011 already plans to revisit DCO versus CLA. `CONTRIBUTING.md` keeps the sign-off requirement for external contributors, checked in review.
- npm: no `package.json` exists yet. The npm check is added with the first one.
- Container base images: covered by E01-F04-S05.

## Approaches

1. **Third-party tool `nuget-license` (chosen, owner decision).** [sensslen/nuget-license](https://github.com/sensslen/nuget-license), Apache-2.0, pinned as a .NET local tool. No own code to maintain. Its configuration formats (allowed licenses as a JSON array, overrides with `Id`, `Version`, `License`) cover the requirements.
2. **Own C# gate test project**, like `GameOver.QualityTests`. Own allowlist format and unit-tested evaluation, but about 300 lines to maintain for what the tool already does. Rejected by the owner.
3. **Bash or Node script** over `dotnet list package` and nuspec files. Hand-written SPDX evaluation without a test framework in the repository.

## Spike results (2026-12-03, `nuget-license` 4.0.19)

- Accepts `GameOver.slnx` and reads `project.assets.json` of all projects with `-t` (transitive): 137 packages.
- `dotnet restore GameOver.slnx` succeeds on Linux (`mcr.microsoft.com/dotnet/sdk:11.0`) with and without `-p:EnableWindowsTargeting=true`, including the `net11.0-windows` projects. The package set on Linux equals the one on Windows.
- Packages with a license file are classified from the file text: `Mediator.Abstractions` and `Mediator.SourceGenerator` 3.0.2 as MIT, `Avalonia.Angle.Windows.Natives` as BSD-3-Clause. Only `Fare` 2.1.1 (transitive through AutoFixture) fails: it has only a `licenseUrl`, which returns 404.
- An override applies only to its exact `Version`; a non-matching entry is ignored and the package falls back to its own metadata. An extra `Reason` field is accepted.
- A planted `GPL-2.0-only` fails with a non-zero exit code. `-o Table` prints no error text; `-o Markdown -err` prints package, license, error, and the project it comes through. One run takes about 17 s.
- The tool does not read `.config/dotnet-tools.json`.

## Design

- `.config/dotnet-tools.json`: add `nuget-license` 4.0.19 (`rollForward: false`, like the other tools).
- `build/license-allowlist.json`: JSON array of SPDX identifiers from ADR-0011: `MIT`, `BSD-2-Clause`, `BSD-3-Clause`, `ISC`, `Zlib`, `PostgreSQL`, `Apache-2.0`, `MPL-2.0`, `LGPL-2.1-or-later`, `LGPL-3.0-only`, `LGPL-3.0-or-later`, `GPL-3.0-only`, `GPL-3.0-or-later`, `AGPL-3.0-only`, `AGPL-3.0-or-later`.
- `build/license-overrides.json`: exceptions for packages whose license the tool cannot determine. Each entry has `Id`, exact `Version`, the verified SPDX `License`, and `Reason` (where the license was verified). Today one entry: `Fare` 2.1.1, MIT, verified through the repository license ([GitHub API](https://api.github.com/repos/moodmosaic/Fare/license); the nuspec link is dead). Pinning the version means an upgrade fails the check until someone verifies the license again.
- Build-only tools: a "Build-only tools" section in ADR-0011 lists tools under licenses outside the allowlist that are never shipped, each with a reason. Today: `JetBrains.ReSharper.GlobalTools` (proprietary, [ADR-0015](../../architecture/decisions/0015-code-inspection.md)). WiX moves there with its story. The tools in `.config/dotnet-tools.json` are not seen by the check; a new tool's license is checked by hand when it is added (known gap, recorded in the ADR).
- CI: new job `licenses:` with `name: Licenses` in `.github/workflows/ci.yml`, following [deploy.md](../../../.agents/rules/deploy.md) (pinned actions, explicit step names, `timeout-minutes: 15`), parallel to the other jobs. Steps: `Check out repository`, `Set up .NET SDK`, `Cache NuGet packages` (same key as the build jobs), `Restore .NET tools`, `Restore packages` (`dotnet restore GameOver.slnx`), `Check licenses` (`dotnet nuget-license -i GameOver.slnx -t -a build/license-allowlist.json -override build/license-overrides.json -o Markdown -err`), `List licenses` (full Markdown table into `$GITHUB_STEP_SUMMARY`, runs also after a failed check).
- Local use: the same commands, documented in [local-development.md](../../operations/local-development.md).

## Left to the builder

- The exact command shape of `List licenses` (for example `-fo` to a file, then appending to the summary) and how its exit code is handled, so that a failed check is reported by `Check licenses` only.
- Whether the tool needs `-p:EnableWindowsTargeting=true` on the runner; the spike says no.

## Verification

- Locally: `dotnet tool restore`, `dotnet restore GameOver.slnx`, and the check command pass; `actionlint` on `ci.yml` if available.
- On GitHub: the pull request's first run is green; a throwaway commit that changes the `Fare` override to `GPL-2.0-only` fails `Licenses` at `Check licenses` naming `Fare`; it is reverted before merge and the final run is green. Run links go into the story notes.

## Docs to update

- `E01-platform.md`: S04 acceptance criteria amended (overrides file, build-only list in ADR-0011, DCO criterion removed with the owner decision in the notes), status Done.
- ADR-0011: license check tool and files, build-only tools section, `nuget-license` in the verified dependency list, DCO automation deferred.
- ADR-0015: link to the build-only list.
- `CONTRIBUTING.md`: drop the promise of a CI DCO check; point to the license check command.
- `docs/architecture/deployment.md` CI section; `docs/operations/local-development.md` command.

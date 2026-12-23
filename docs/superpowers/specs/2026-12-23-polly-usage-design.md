# Polly license and usage: design

Story: E01-F01-S08

## Intent

The story was written on a report that Polly was moving to commercial licensing. The primary sources say otherwise: the license stays BSD-3-Clause, and a maintenance fee applies only to direct references to a future major version. The story records these facts, keeps the resilience package, limits where Polly may appear, and lifts the ban that kept `Microsoft.Extensions.Http.Resilience` out of the Windows client.

## Facts (checked 2026-12-23)

| Fact | Source |
|---|---|
| `Microsoft.Extensions.Http.Resilience` 11.1.0 (the latest version, MIT) depends on `Microsoft.Extensions.Resilience` 11.1.0 (MIT), which depends on `Polly.Extensions` and `Polly.RateLimiting` 8.7.0; both depend on `Polly.Core` 8.7.0 | `.nuspec` files in the packages |
| `Polly.Core`, `Polly.Extensions`, `Polly.RateLimiting` 8.7.0 declare `BSD-3-Clause`; the `Polly.Core` package holds a `LICENSE` file. The same three packages and `Polly` declare `BSD-3-Clause` in 8.9.1, the latest release | `.nuspec` files on NuGet, for example [Polly.Core 8.9.1](https://www.nuget.org/packages/Polly.Core/8.9.1) |
| The repository license is BSD-3-Clause | [LICENSE](https://github.com/App-vNext/Polly/blob/main/LICENSE) |
| Polly's license is not changing. The Open Source Maintenance Fee is US $20 per month for companies that earn at least US $20,000 from a product that uses Polly. It applies only to the next major version released after 2026-11-16, and only to direct references. `Microsoft.Extensions.Resilience` and `Microsoft.Extensions.Http.Resilience` are named as not covered | [Announcement, updated 2026-10-12](https://thepollyproject.org/2026/07/14/polly-osmf-announcement.html) |
| A direct dependency is a `PackageReference`. `using` statements do not tell which packages are direct | [Which projects do you pay?](https://opensourcemaintenancefee.org/consumers/which/) |
| Microsoft has not said which Polly version its packages will use later | [dotnet/extensions#7719](https://github.com/dotnet/extensions/issues/7719), open, no answer from Microsoft on that date |

## Goals

- ADR-0025 states the facts above with links and the rule for using Polly.
- Architecture tests enforce the rule.
- The Windows client may use `Microsoft.Extensions.Http.Resilience`; the stories that add real calls decide how.

## Non-goals

- Changes to production code. The server `ApiClient`, `ApiRetryPolicy`, and their tests stay as they are.
- Adding the resilience package or handler to the Windows client. Its only call today is the startup reachability check, which has no retries by ADR-0029, decision 5.
- Pinning a Polly version or updating packages.

## Approaches

| Approach | Trade-off | Outcome |
|---|---|---|
| A. Keep the package and the code; allow Polly types only in the HTTP layer; forbid direct package references | Three files keep `using Polly` | Chosen by the owner |
| B. Keep the package, remove every Polly type | `GetRequestMessage()`, which the retry rule needs, is itself in the `Polly` namespace, and timeouts and an open circuit could no longer be told apart by exception type | Rejected: workarounds without a licensing benefit |
| C. Replace the package with [Fences](https://github.com/BrighterCommand/Fences) (BSD-3-Clause fork) or an own handler | We would build and maintain a replacement for Microsoft's standard handler; the fork is young | Rejected |

For the Windows client:

| Approach | Trade-off | Outcome |
|---|---|---|
| W1. Lift the ban; E04-F01-S03 and E06-F06-S02 choose the retry policy | The handler arrives with the first real calls | Chosen by the owner |
| W2. Add the handler to the Windows `ApiClient` now | Almost nothing to test it on; retries in the HTTP client multiply with the retries of the sync queue, so both must be designed together | Rejected |

## Decisions

Owner decisions are marked (owner); the rest are designer calls.

1. Keep `Microsoft.Extensions.Http.Resilience` and the current server code (owner).
2. No project under `src/`, test projects included, references a package named `Polly` or `Polly.*` directly (owner). This keeps the dependency transitive, so the fee cannot apply. The rule covers `PackageReference` and `GlobalPackageReference` in `.csproj`, `.props`, and `.targets` files.
3. A `PackageVersion` entry for a `Polly*` package is not forbidden (designer). Central transitive pinning is how a vulnerable transitive version is replaced without a direct reference, and the OSMF page says a `PackageVersion` may refer to a transitive dependency.
4. `Polly` may be named in C# and Razor code only in these folders (owner for the principle, designer for the exact list), relative to `src/`:
   - `server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Http/`
   - `windows/GameOver.Windows.Infrastructure/Http/`
   - `tests/unit/GameOver.BuildingBlocks.UnitTests/Http/`
   - `tests/integration/GameOver.Windows.IntegrationTests/Http/`

   The Windows folders are listed now, although nothing there uses Polly yet, so that the later stories need no change to an architecture test.
5. A `<Using Include="Polly..." />` item is forbidden everywhere (designer): it would open the namespace to a whole project past decision 4.
6. The Windows ban in ADR-0029, decision 1, is lifted (owner). `Microsoft.Extensions.Http.Resilience` is allowed in `GameOver.Windows.Infrastructure` only. ADR-0029, decision 5 (one startup check, no retries), stays.
7. Review trigger (designer): when an update of `Microsoft.Extensions.Http.Resilience` brings a new major version of Polly, check its license and the fee terms again before merging. This is a written rule in ADR-0025, not a test. The CI license check already fails when the declared license leaves the allowlist, but it does not see a fee.

## Architecture tests

Both rules live in `src/tests/fitness/GameOver.ArchitectureTests/`. They read files, because `ProjectGraph` leaves out test projects and the cross-platform test project cannot load the Windows assemblies.

- Package rule: reads every `.csproj`, `.props`, and `.targets` file under `src/` outside `bin` and `obj`. Package IDs are compared without regard to case, and an `Include` may hold several names separated by `;`. `PollyFoo` is not a match; `Polly` and `Polly.Anything` are.
- Code rule: extends `CodeRules` with the existing `ReadSources` and `CodeText` helpers. Any whole word `Polly` in code outside the folders of decision 4 is a violation; lines that are only a `//` comment are ignored by `CodeText`. The architecture test project itself is exempt, because its planted violations contain the word.

## Acceptance criteria and tests

All automated tests are fast file or string checks in `GameOver.ArchitectureTests`; no integration test is needed, because no endpoint or feature changes. No security-sensitive code is touched, so there are no cross-family tests.

| # | Criterion | Proof |
|---|---|---|
| 1 | No file under `src/` references a Polly package directly or adds a `Polly` global using | Package rule over the real files returns nothing |
| 2 | The package rule reports a planted `PackageReference` (`Polly`, `Polly.Core`, `polly.extensions`, a `;` list), `GlobalPackageReference`, and `Using` | Cases with planted XML |
| 3 | The package rule allows `Microsoft.Extensions.Http.Resilience`, a `PackageVersion` for `Polly.Core`, and `PollyFoo` | Cases with planted XML |
| 4 | No code outside the allowed folders names `Polly` | Code rule over the real files returns nothing |
| 5 | The code rule reports `using Polly;`, `using Polly.Retry;`, an alias, and a qualified name in: a server module, another folder of the building block, another folder of the Windows Infrastructure project, and a test project | Cases with planted text |
| 6 | The code rule allows each folder of decision 4, and ignores a `//` comment | Cases with planted text |
| 7 | The rules see the real repository | Temporary mutation by the developer: add `<PackageReference Include="Polly.Core" />` to a test project and `using Polly;` to a file outside the allowed folders, see both tests fail, then revert. Recorded in the story notes |
| 8 | The resilience behavior of ADR-0025 is unchanged | `ApiClientTests` and `ApiClientResilienceTests` stay green without edits |
| 9 | Documents say the same thing | Review of the changes below |

## Documentation changes

| File | Change |
|---|---|
| ADR-0025 | "Package and licenses": the facts with links, decisions 1 to 5 and 7. "Enforcement": the two rules. "Alternatives": B and C. "Consequences": replace the line on E01-F01-S08 |
| ADR-0029 | Decision 1: replace the ban with decision 6. "Consequences": E04-F01-S03 and E06-F06-S02 choose their retry policy, with the handler as an option |
| ADR-0014 | "Enforcement": the two new rules, linked to ADR-0025 |
| ADR-0011 | One line with the verified licenses of the resilience package and the Polly packages |
| `.agents/rules/backend.md`, `.agents/rules/windows-client.md` | One sentence each in the outbound HTTP rule: where Polly types are allowed, no direct package reference, link to ADR-0025 |
| Backlog E01-F01-S08 | Status `Done`, corrected premise, criteria that match the chosen outcome, notes with the result |
| Backlog E04-F01-S03 | Note: choose the retry policy for the brief wait for the new key and for polling; `Microsoft.Extensions.Http.Resilience` is allowed (ADR-0029) |
| Backlog E06-F06-S02 | Note: the same, and design HTTP retries together with the backoff of the offline queue, so they do not multiply |

## Approvals

| Item | State |
|---|---|
| ADR-0025, ADR-0029, ADR-0014, ADR-0011 changes | Direction approved by the owner (options A and W1); exact text with this spec |
| Rules change (`backend.md`, `windows-client.md`) | Shown to the owner before the choice of W1; exact text with this spec |
| New dependency | None |
| New kind of child data | None |
| Hosting cost | None |

## Execution

The owner chose to implement the story in the design session, because it is small: no separate plan and no channel.

## Left to the developer

- Names of files, methods, and test cases, and the wording of violation messages.
- Whether the package rule sits in a new class in `Graph/` or next to an existing one.

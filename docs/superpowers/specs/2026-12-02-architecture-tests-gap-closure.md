# Architecture tests: gap closure (follow-up to E01-F01-S04)

Status: Implemented in E01-F01-S04. Owner decisions: D1 yes (module `Contracts` projects have no package or framework references), D2 no (handlers outside a module are not checked, ADR sentence plus a documenting test), D3 keep the exemption (compliant fixture). Rules: [ADR-0014 Enforcement](../../architecture/decisions/0014-clean-architecture-modules.md). Original design: [2026-12-01-architecture-tests-design.md](2026-12-01-architecture-tests-design.md).

## Why this exists

All 108 tests in `tests/GameOver.ArchitectureTests` pass and none is wrong. A mutation review found that some rules can be weakened or broken without any test failing. The review worked in a scratch copy of the repository. For each rule it either broke the rule implementation, or planted a real violation in `src/` (for example an extra `ProjectReference` or `PackageReference`, or a new type), and checked that a test failed. Where nothing failed, a test is missing.

ADR-0014 (Enforcement, last bullets) requires that "each rule has fixtures that break it on purpose" and that "a rule that finds nothing to check fails instead of passing silently". The gaps below are places where that is not yet true.

This document lists the tests to add or fix, what each one proves, and the mutation that proves the test works. A new test is only done when its listed mutation makes it fail and the unmutated code makes it pass.

## Ground rules for the implementer

- Adding tests does not weaken the suite. Do not edit existing rule behavior (`CodeRules*.cs`, `ReferenceRules.cs`, `PackageRules.cs`, `ProjectClassifier.cs`) except where a task below says so explicitly. Parameterizing a rule so it can be tested (T2) is allowed; changing what it reports is not, without a new or updated ADR (see AGENTS.md hard rules).
- Section B tasks are blocked on an owner decision. Do not start them before the owner answers. If the answer is "not a violation", the task becomes a one-line ADR clarification and no test.
- Follow `.agents/rules/csharp.md` and `csharp-style.md`: NUnit, Shouldly, `Method_Outcome_WhenCondition`, `// Arrange`, `// Act`, `// Assert`, `.editorconfig`, CSharpier. Fixture types follow the existing convention (`tests/GameOver.ArchitectureTests/Code/Fixtures/`, namespace roots in `FixtureArchitecture`).
- Before finishing run the inspection gate: `dotnet test --project tests/GameOver.QualityTests/GameOver.QualityTests.csproj`.
- Work items must exist in `docs/backlog/`. Ask the owner whether this becomes a story under E01-F01 before starting.
- Do not commit unless the owner asks or you work in a dedicated worktree.

## How to verify a test with a mutation

Never mutate the working tree. Copy the repository without `.git`, `bin`, and `obj` into a scratch folder and work there:

```powershell
robocopy E:\Repository\game-over <scratch>\copy /E /XD .git bin obj .vs .idea /NFL /NDL /NJH /NJS /NP
```

- Run tests with `dotnet test --project tests/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Add `--filter "FullyQualifiedName~<ClassName>"` to narrow. `--treenode-filter` and `--report-trx` returned no tests or exit code 5 on this setup.
- Mutations to `.csproj` files are read at runtime by the graph loader, so use `--no-build` for them (a changed package reference would otherwise need a restore).
- Mutations to rule code need a normal build.
- Restore a mutated file by copying it back from `E:\Repository\game-over`. The copy must get a fresh timestamp, otherwise the incremental build can reuse a stale binary.
- Adding a type to a server project can trip analyzers (for example CA1822 on instance methods). Make probe methods `static`.
- Controls: first run a mutation that must fail (for example a planted `Microsoft.EntityFrameworkCore` package in `GameOver.Devices.Application`) to confirm the harness catches things.

## A. Tests to add or fix (no decision needed)

Priority order: T1, T2, T3, then the rest.

### T1. Planted reference cases for the allowlist (P1)

Add `[TestCase]` rows to `ReferenceRulesTests.DisallowedReferences_ReportsViolation_WhenReferenceIsPlanted`. Each row plants one forbidden edge into the real graph and asserts a single violation on `from` that names `to`. Purpose: today most allowlist entries in `ReferenceRules.IsAllowed` are not exercised, so weakening them goes unnoticed. Rows (all are violations under the allowlist in the design spec):

| from | to | ADR / design basis |
|---|---|---|
| `GameOver.Devices.Application` | `GameOver.BuildingBlocks.Infrastructure` | Application may not reference a more outer building block (ADR bullet "module layer references a building block of a more outer layer") |
| `GameOver.Devices.Application` | `GameOver.BuildingBlocks.Api` | same |
| `GameOver.Windows.Contracts` | `GameOver.Windows.Domain` | Windows Contracts references nothing |
| `GameOver.Windows.Service` | `GameOver.Windows.Domain` | Service references only Application and Infrastructure |
| `GameOver.Windows.Service` | `GameOver.Windows.Contracts` | same |
| `GameOver.Windows.Application` | `GameOver.Windows.Infrastructure` | Application may not reference Infrastructure |
| `GameOver.Windows.Application` | `GameOver.BuildingBlocks.Domain` | "The client does not reference server building blocks" |
| `GameOver.Windows.Infrastructure` | `GameOver.Windows.Contracts` | Infrastructure references only Application and Domain |
| `GameOver.Host` | `GameOver.Web.Panel` | Host references only server and Shared projects |
| `GameOver.Host` | `GameOver.Windows.Contracts` | same |

Also add one positive control per area that is currently untested: `GameOver.Windows.Service` to `GameOver.Windows.Infrastructure` is allowed and reports nothing.

Add a separate test for the "unknown reference" branch of `DisallowedReferences`: plant `RealGraph.Value.WithReference("GameOver.Devices.Domain", "GameOver.Nope")` and assert a violation on `GameOver.Devices.Domain` whose detail says the reference is not a project under `src/`.

Kill checks (each must make at least one new test fail, and today none does): in `ReferenceRules.cs`, (a) add `"Infrastructure", "Api"` to `_buildingBlockLayersOfModuleLayer["Application"]`; (b) change the `_ => false` arm of `WindowsLayerMayReference` to `_ => true`; (c) replace the `"Service"` arm with `true`; (d) replace the `"Application"` arm of `WindowsLayerMayReference` with `true`; (e) replace the `HostKind` arm of `IsAllowed` with `true`; (f) disable the unknown-reference branch. Today, with (b), only the `Windows.Domain` row fails; the `Windows.Contracts` row must fail on its own.

### T2. Fixture test for `AssemblyNamespaceViolations` (P1)

Rule: every type of a layer assembly (`GameOver.<Module>.<Layer>` or a building block) lives in the namespace of that assembly (ADR bullet "declared outside the namespace of that assembly"). Today it only has a real-code scan plus unit tests of `IsInsideAssemblyNamespace`, so breaking the rule itself (reporting nothing, checking only `Domain`, checking no types) goes unnoticed.

Problem: the rule selects assemblies with a regex over `{namespaceRoot}.X.{Layer}`, while the fixtures live in the test assembly `GameOver.ArchitectureTests`, which does not match. Make the rule testable without changing what it reports on real code. Recommended: add an overload that takes the predicate (or regex) that decides which assemblies are layer assemblies; the existing signature calls it with the current regex. Do not move fixtures into a new assembly unless that is simpler.

Fixture types (new file in `Code/Fixtures/`, namespaces chosen so that the test assembly counts as the checked assembly): one compliant type inside the assembly namespace, and broken types in a sibling namespace, in a namespace that only shares a string prefix (`<Assembly>Extras`), and in a foreign root namespace. Reuse `GlobalNamespaceFixture` for the global-namespace case if it fits.

Tests:
- `AssemblyNamespaceViolations_ReportsType_WhenFixtureIsOutsideAssemblyNamespace` as a `TestCaseSource` over the broken fixtures, asserting each type is reported by full name.
- `AssemblyNamespaceViolations_DoesNotReportType_WhenFixtureIsInsideAssemblyNamespace` for the compliant fixture.
- Do not assert the exact full violation list: the test assembly also contains generated types in other namespaces. Use `ShouldContain` for broken and `ShouldNotContain` for compliant types.
- Keep the existing `Throws_WhenNoAssemblyFitsTheRoot` behavior and also assert it for the new predicate overload.

Kill checks (each currently passes all tests): make the `.Where(type => !IsInsideAssemblyNamespace(...))` filter return `false`; restrict `checkedAssemblies` to names ending in `.Domain`; make `checkedAssemblies` match nothing but remove the throw.

### T3. Non-empty guards in the real-graph tests (P1)

ADR: "A rule that finds nothing to check fails instead of passing silently." The four real-graph tests `ReferenceRulesTests.*_ReturnsNone_WhenRealGraphIsLoaded` (three tests) and `PackageRulesTests.ForbiddenPackages_ReturnsNone_WhenRealGraphIsLoaded` pass on an empty graph. Add an explicit precondition per rule so the rule has something to check:
- `DisallowedReferences`: the graph has projects of every kind that the allowlist names.
- `SharedReachingOutward`: at least one `SharedKind` project.
- `PlatformLayersReachingWindowsTargets`: `Windows.Domain` and `Windows.Application` exist.
- `ForbiddenPackages`: at least one building block Domain, module Domain, and module Application project.

Kill check: make `ProjectGraph.Load` return an empty `ProjectGraph` (or skip every project). Today the four tests still pass. After this task they must fail with a precondition message.

### T4. Replace one vacuous classifier case and add the missing ones (P2)

Existing case `("src/Server/Modules/Devices/GameOver.Devices.Api", "GameOver.Devices.Other")` in `ProjectClassifierTests.OffPatternProjects` is vacuous: `Other` is not a layer, so it is unknown anyway. Replace it with `("src/Server/Modules/Devices/GameOver.Devices.Api", "GameOver.Devices.Domain")`, where the name is a valid layer but does not match the directory.

Add `OffPatternProjects` cases that each isolate one guard in `ProjectClassifier.Classify`:
- `("src/Server/Host/GameOver.Other", "GameOver.Other")` (host name guard).
- `("src/Shared/Policy/GameOver.Shared.Other", "GameOver.Shared.Other")` (Shared name must equal `GameOver.Shared.<folder>`).
- `("src/Web/Panel/GameOver.Web.Other", "GameOver.Web.Other")` (same for Web).
- `("tools/Server/Host/GameOver.Host", "GameOver.Host")` (path must start with `src`).
- `("src/Windows/Extra/GameOver.Windows.Agent", "GameOver.Windows.Agent")` (no nested Windows directories).
- `("src/Server/Modules/Devices/GameOver.devices.Api", "GameOver.devices.Api")` (module prefix is case-sensitive).

Kill checks, one per case in `ProjectClassifier.cs`: remove the `projectName == "GameOver.Host"` guard; remove the Shared name guard; remove the Web name guard; drop the `rest[^1] != projectName` check; replace `"src"` with a discard in the first pattern; accept `["Windows", ..]` instead of `["Windows", _]`; use `OrdinalIgnoreCase` in `ClassifyLayer`. Each currently survives all tests.

### T5. Cycle in `ReferenceClosure` (P2)

Add `ProjectGraphLoaderTests.ReferenceClosure_ExcludesStart_WhenGraphHasCycle`: plant `Shared.Policy -> Shared.Theming` and `Shared.Theming -> Shared.Policy` with `WithReference`, then assert the closure of `GameOver.Shared.Policy` contains `GameOver.Shared.Theming` and does not contain itself. Kill check: remove `closure.Remove(name)` in `ProjectGraph.ReferenceClosure`.

### T6. Transitive Windows reach (P2)

Add `ReferenceRulesTests.PlatformLayersReachingWindowsTargets_ReportsApplication_WhenWindowsTargetIsReachedTransitively`: plant `Windows.Contracts -> Windows.Infrastructure` (which targets `net11.0-windows`) and assert `GameOver.Windows.Application` is reported with a detail that names `GameOver.Windows.Infrastructure`. The existing tests only cover direct reach. Kill check: restrict the rule to `project.ProjectReferences` instead of `graph.ReferenceClosure`.

### T7. Layer rule coverage for untested branches (P2)

Add fixtures to `Code/Fixtures/` (`Shop` module, existing style) and rows to `LayerRulesTests`:
- Broken: a Domain type using another module's Application, Infrastructure, and Api types (three fixtures). Today only Domain to another module's Domain and Contracts is covered.
- Compliant (must NOT be reported): a Domain type using its own module's Domain types and `BuildingBlocks.Domain` types; an Application type using its own module's Domain and `BuildingBlocks.Application` types. Extend `LayerDependencyViolations_ReportsOnlyBrokenFixtures_WhenFixturesAreScanned` so the exact-set assertion includes them.
- Add `ModuleLayers` tests: `ModuleOf` returns null for namespaces under `BuildingBlocks`, `Shared`, `Host`, `Web`, and `Windows`; `Discover` on the fixture architecture does not list `BuildingBlocks` as a module (a `BuildingBlocksInfrastructure` fixture already exists).

Kill checks: drop `Application`, `Infrastructure`, or `Api` from the Domain any-layer pattern in `CodeRules.LayerDependencyViolations`; drop the own-module lookahead `(?!{module}\.)` or the `(?!BuildingBlocks\.)` lookahead in `OtherModules`; empty `_notModules` in `ModuleLayers`.

### T8. Handler rule coverage (P2)

Add fixtures under `Code/Fixtures/HandlerFixtures*.cs` and cases to `HandlerRulesTests`:
- One handler per Mediator handler interface kind (request, query, notification, stream) in the `Orders` module, each referenced from the `Invoices` module. Assert each reference is reported. Kill check: narrow `_handlerInterface` in `CodeRules.Handlers.cs` to `ICommandHandler`.
- A class in a foreign namespace that implements its own interface named `ICommandHandler<T>` (not from `Mediator`) and is referenced from another module. It must not be treated as a handler. Kill check: remove the `@interface.Namespace.FullName == "Mediator"` condition in `IsHandler`.
- Call `HandlerReferenceViolations` on the fixture architecture with a host assembly name that does not match (for example `"Some.Other.Host"`) and assert the generated-registration fixtures (`Host.GeneratedRegistration`, `Host.GeneratedWithNested+Inner`) are now reported. This proves the exemption is limited to the host assembly. Kill check: drop the `AssemblyName(type) == hostAssemblyName` condition.

### T9. Query-filter rule coverage (P3)

- Fixtures with `IgnoreQueryFilters` calls inside an `async` method and inside a lambda (the compiler emits nested closure and state machine types). Assert the outer type is reported. Kill check: remove the nested-type folding in `CodeRules.IgnoreQueryFiltersViolations`.
- `IgnoreQueryFiltersViolations_Throws_WhenArchitectureHasNoTypes`: build an empty architecture with `new ArchLoader().Build()` and assert the rule throws, as the real-code guard promises. Kill check: remove the empty-types guard.

### T10. Known limit, document only (P3)

`ProjectGraphLoaderTests.Load_AcceptsBackslashSeparators_WhenRunOnAnyOs` cannot detect removal of the `Replace('\\', '/')` in `ProjectGraph.ReadProject` on Windows, because `Path.GetFileNameWithoutExtension` already treats `\` as a separator there. The linux job (`linux.slnf`, E01-F04-S01) would catch it. No Windows-only fix; add a one-line comment on the test saying so.

## B. Blocked on an owner decision

### D1. Packages in module `Contracts` projects

ADR-0014 says a module `Contracts` project may not reference "anything except `GameOver.BuildingBlocks.Contracts` and `GameOver.Shared.Contracts`". Project references are enforced. Package references are not: `PackageRules` has no rule for `Contracts`, and `CodeRules.LayerDependencyViolations` returns no rule for the `Contracts` layer. Verified: adding `Microsoft.EntityFrameworkCore` to `GameOver.Devices.Contracts.csproj` leaves all 108 tests green. Today the real `Contracts` projects have no package references.

Question for the owner: does "references anything" include packages?
- If yes: add a `ModuleLayerKind { Layer: "Contracts" }` case to `PackageRules.ForbiddenPackages` (forbid every `PackageReference` and `FrameworkReference`, or the same prefixes as `Application`, owner picks), and add planted rows to `ForbiddenPackages_ReportsViolation_WhenPackageIsPlanted` plus a positive control. Optionally add a code rule for Contracts types depending on framework namespaces.
- If no: add one sentence to the ADR Enforcement bullet saying packages are not constrained, and no test.

Kill check if yes: planting `Microsoft.EntityFrameworkCore` in `GameOver.Devices.Contracts` must fail the real-graph package test.

### D2. Handlers outside any module

`ModuleLayers.ModuleOf` returns null for `GameOver.BuildingBlocks.*` and `GameOver.Host.*` namespaces, and `HandlerReferences` skips handlers without a module (`CodeRules.Handlers.cs`, the `if (module is null) continue;`). Verified: a handler declared in `GameOver.BuildingBlocks.Application` and referenced from `GameOver.Devices.Application` is not reported. The ADR bullet is "A Mediator handler is referenced outside its own module", which does not say what a building block handler's module is.

Question for the owner: is a handler in a building block (or the host) a violation when a module uses it directly?
- If yes: treat the building block as the owning scope for its handlers, report references from module types, keep the generated-registration exemption. Tests: a fixture handler in `{HandlerRoot}.BuildingBlocks.Application` referenced from a module type is reported; referenced from the same building block is not; generated registration stays exempt. Kill check: reintroduce the `module is null` skip.
- If no: add one sentence to the ADR and a test that documents the behavior, so it cannot change silently.

### D3. `Domain` to `Shared.*` at code level

`CodeRules.OtherModules` excludes `Shared.` and `BuildingBlocks.` via lookaheads, so a Domain type using a `Shared.*` type is not reported by the code rule. The ADR says Domain may use only `BuildingBlocks.Domain`. The project allowlist already forbids a Domain project referencing a Shared project, so the exemption is probably harmless.

Question for the owner: keep the exemption or drop it?
- Keep: add a compliant fixture so the exemption is a documented behavior (part of T7's compliant fixtures).
- Drop: remove the `(?!Shared\.)` lookahead and add a broken fixture. This changes rule behavior, so it needs an ADR update.

## Out of scope

- Rules that ADR-0014 Enforcement does not list. The review also noted, and ruled out as gaps: Domain to Npgsql, Application to its own Infrastructure or Api at code level (the project allowlist covers it), Api to another module's Infrastructure, `public` but not `sealed` handlers, entities with `FamilyId` without a global query filter, a hand-written host class carrying `[GeneratedCode("Mediator.SourceGenerator")]` (the exemption is by design in the ADR). If the owner wants any of these enforced, that is a new rule and needs an ADR change first.
- Web panel rules, test project rules, CI wiring (unchanged from the original design).

## Done when

- Every task in section A is implemented, and each listed kill check was run in a scratch copy and made the intended new test fail, with the unmutated code passing all tests.
- Section B tasks are either implemented per the owner's answer or closed with an ADR clarification.
- Full `GameOver.ArchitectureTests` run passes, CSharpier is clean, and the `GameOver.QualityTests` inspection gate reports nothing.

# Architecture Tests Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Owner rule: no commits unless the owner asks, so this plan has no commit steps. Stage nothing.

**Goal:** Architecture tests that fail on every ADR-0014 Enforcement rule, on `Shared` referencing `Server`, `Web`, or `Windows`, and on the Agent referencing anything except `Windows.Contracts` and `Shared.Theming`, each proven by a deliberately broken fixture.

**Architecture:** One `net11.0` test project. Part 1 reads every `src/**/*.csproj` as XML into a project graph and checks pure rule functions over it (runs on Linux and Windows, covers `net11.0-windows` projects). Part 2 loads the server assemblies with ArchUnitNET and checks code-level rules. Fixtures feed the same rule functions a graph with one planted violation, or fixture types under a separate namespace root.

**Tech Stack:** .NET 11 / C# 15, NUnit 5, Shouldly, `TngTech.ArchUnitNET` 0.13.5 (Apache-2.0; dependencies Mono.Cecil, Newtonsoft.Json, JetBrains.Annotations, CycleDetection are MIT).

**Spec:** [2026-12-01-architecture-tests-design.md](../specs/2026-12-01-architecture-tests-design.md). Rules: [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md) (Enforcement). Read before writing C#: `.agents/rules/csharp.md`, `csharp-style.md`, `backend.md`, and `.editorconfig`.

## Global Constraints

- Test project: `tests/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`, `net11.0`, inherits `tests/Directory.Build.props` (NUnit runner, Shouldly, NSubstitute, AutoFixture already referenced).
- Added to `GameOver.slnx` (inside the `/tests/` solution folder), `linux.slnf`, `server.slnf`. Not in `windows.slnf`.
- New package versions go only into `Directory.Packages.props`, `Tests` group. Only `TngTech.ArchUnitNET` is added; assert with Shouldly, not `TngTech.ArchUnitNET.NUnit`.
- Never `LangVersion`, no preview features. Warnings are errors. Format with `dotnet csharpier format <paths>` (printWidth 120).
- Test names `Method_Outcome_WhenCondition`; `// Arrange`, `// Act`, `// Assert` comments; Shouldly assertions.
- No hand-maintained list of projects or modules: everything is discovered from the repository. The allowlist table from the spec is the only hard-coded rule data.
- If a rule fails on the real repository, fix nothing silently: report the violation to the owner. Never widen an allowlist to make a test pass.
- Allowed direct project references (spec section "Part 1"; BB = building block): BB Domain, BB Contracts: nothing. BB Application: BB Domain, BB Contracts. BB Infrastructure: BB Application. BB Api: BB Application, `Shared.Contracts`. Module Domain: BB Domain. Module Application: own Domain, own Contracts, any module's Contracts, BB Application, `Shared.Contracts`. Module Infrastructure: own Application, own Domain, BB Infrastructure. Module Api: own Application, own Infrastructure, BB Api, `Shared.Contracts`. Module Contracts: BB Contracts, `Shared.Contracts`. Plus: a module layer may reference directly the BB of its own layer and the BBs that BB references transitively (Domain: {Domain}; Contracts: {Contracts}; Application: {Application, Domain, Contracts}; Infrastructure: {Infrastructure, Application, Domain, Contracts}; Api: {Api, Application, Domain, Contracts}); Module Api never references BB Infrastructure. Host: any server or Shared project. Shared: other Shared projects only. Windows Domain, Windows Contracts: nothing. Windows Application: Windows Domain, Windows Contracts, `Shared.Policy`, `Shared.Contracts`. Windows Infrastructure: Windows Application, Windows Domain. Windows Service: Windows Application, Windows Infrastructure. Windows Agent: Windows Contracts, `Shared.Theming`. Web: unconstrained.
- Forbidden packages (prefix match, direct): BB Domain: any `PackageReference` or `FrameworkReference`. Module Domain: `Microsoft.EntityFrameworkCore`, `Npgsql`, `Microsoft.AspNetCore`, `Ardalis.Specification`, `Mediator`, and framework `Microsoft.AspNetCore.App`. Module Application: `Microsoft.EntityFrameworkCore`, `Npgsql`, `Microsoft.AspNetCore`, and framework `Microsoft.AspNetCore.App`.
- Server layers: `Domain`, `Application`, `Infrastructure`, `Api`, `Contracts`. Windows layers: `Domain`, `Application`, `Infrastructure`, `Contracts`, `Service`, `Agent`.
- The current real graph was checked against these tables and conforms; a failure on real code means a real violation or a plan error to report.

## Review Focus

Failure modes the spec implies but no rule test would otherwise exercise, each pinned by a test in the owning task:

1. A rule that passes because it matched nothing (empty type set, zero modules discovered). Task 4 guard tests: every server project of the graph is loaded, and each code rule has a non-empty subject set on the real code.
2. `.csproj` details: `TargetFrameworks` (plural), a missing `TargetFramework` inheriting `net11.0` from `Directory.Build.props`, and `..\` separators in `ProjectReference` read on Linux. Task 2 loader tests.
3. A module layer assembly with no types (Domain projects are empty today) must not break loading or rules. Task 4.
4. The generated-code exemption must not hide hand-written host code, and nested or generic handler references must count. Task 5.
5. Both `IgnoreQueryFilters` variants (Ardalis `Query.IgnoreQueryFilters()` and EF Core `IQueryable.IgnoreQueryFilters()`), including the overload with filter names. Task 5.

---

### Task 1: Project scaffold and ArchUnitNET feasibility gate

**Files:**
- Create: `tests/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`, `tests/GameOver.ArchitectureTests/ArchUnitFeasibilityTests.cs`
- Modify: `Directory.Packages.props`, `GameOver.slnx`, `linux.slnf`, `server.slnf`

**Interfaces:**
- Produces: a buildable, runnable test project referencing `GameOver.Host` and `GameOver.Shared.Contracts`; package `TngTech.ArchUnitNET` 0.13.5.

- [ ] **Step 1: Create the project, package version, solution entries**

Project references with relative paths `..\..\src\Server\Host\GameOver.Host\GameOver.Host.csproj` and `..\..\src\Shared\Contracts\GameOver.Shared.Contracts\GameOver.Shared.Contracts.csproj`; `PackageReference Include="TngTech.ArchUnitNET"`. Use `dotnet sln GameOver.slnx add` for the solution (solution folder `tests`), and edit the two `.slnf` files by hand (keep entries sorted as they are).

- [ ] **Step 2: Write the feasibility test `ArchUnitFeasibilityTests.Load_ReadsServerAssemblies_WhenTheyTargetNet11`**

Load `GameOver.Devices.Application`, `GameOver.Devices.Domain`, and `GameOver.BuildingBlocks.Domain` with `new ArchLoader().LoadAssemblies(...)` (assemblies by `Assembly.Load(name)`). Assert: the architecture contains the type `GameOver.Devices.Application.Diagnostics.Ping.PingHandler`; the C# 15 union type `PingResult` loads; the empty `Devices.Domain` assembly is listed in `architecture.Assemblies`; one trivial rule (`Types().That().ResideInNamespace("GameOver.Devices.Application", true).Should().NotDependOnAnyTypesThat().ResideInNamespace("Microsoft.EntityFrameworkCore", true)`) evaluates without exception and passes.

- [ ] **Step 3: Build and run**

Run: `dotnet build tests\GameOver.ArchitectureTests` then `dotnet test --project tests\GameOver.ArchitectureTests\GameOver.ArchitectureTests.csproj` (if the SDK rejects `--project`, pass the project path positionally).
Expected: PASS. A NuGet audit warning on a transitive package must be fixed in the project file, not by lowering `TreatWarningsAsErrors`.

- [ ] **Step 4: Gate**

If ArchUnitNET cannot load .NET 11 assemblies or the union type, STOP and report to the owner with the exact error and options (for example direct Mono.Cecil scanning, MIT). Do not continue to Task 2 on a guess.

---

### Task 2: Project graph loader and classifier

**Files:**
- Create: `tests/GameOver.ArchitectureTests/ProjectGraph/ProjectKind.cs`, `ProjectInfo.cs`, `ProjectGraph.cs`, `ProjectClassifier.cs`, `Violation.cs`
- Test: `tests/GameOver.ArchitectureTests/ProjectGraph/ProjectClassifierTests.cs`, `ProjectGraphLoaderTests.cs`

**Interfaces:**
- Produces (namespace `GameOver.ArchitectureTests.ProjectGraph`):
  - `closed record class ProjectKind` with sealed records `HostKind`, `BuildingBlockKind(string Layer)`, `ModuleLayerKind(string Module, string Layer)`, `SharedKind(string Name)`, `WebKind(string Name)`, `WindowsLayerKind(string Layer)`, `UnknownKind(string Reason)`.
  - `sealed record ProjectInfo(string Name, string Directory, ProjectKind Kind, IReadOnlySet<string> TargetFrameworks, IReadOnlyList<string> ProjectReferences, IReadOnlyList<string> PackageReferences, IReadOnlyList<string> FrameworkReferences)`. `ProjectReferences` hold project names, not paths. `Directory` is the repository-relative directory with `/` separators.
  - `sealed record Violation(string Project, string Detail)`.
  - `static class ProjectClassifier { static ProjectKind Classify(string relativeDirectory, string projectName); }`.
  - `sealed class ProjectGraph`: `static string FindRepositoryRoot()` (walk up from `AppContext.BaseDirectory` to the folder with `GameOver.slnx`), `static ProjectGraph Load(string repositoryRoot)`, `IReadOnlyDictionary<string, ProjectInfo> Projects`, indexer `ProjectInfo this[string name]`, `IReadOnlySet<string> ReferenceClosure(string name)` (transitive, excludes the project itself), `IReadOnlyList<Violation> Unclassified()`, and non-mutating builders `WithProject(ProjectInfo)` (add or replace), `WithReference(string from, string to)`, `WithPackage(string project, string package)`, `WithFrameworkReference(string project, string framework)`, `WithTargetFramework(string project, string tfm)`.

- [ ] **Step 1: Write failing classifier tests**

`Classify_ReturnsExpectedKind_WhenPathAndNameMatch` as a `[TestCase]` table: `src/Server/Host/GameOver.Host` + `GameOver.Host` -> `HostKind`; `src/Server/BuildingBlocks/GameOver.BuildingBlocks.Domain` -> `BuildingBlockKind("Domain")`; `src/Server/Modules/Devices/GameOver.Devices.Api` -> `ModuleLayerKind("Devices", "Api")`; `src/Shared/Policy/GameOver.Shared.Policy` -> `SharedKind("Policy")`; `src/Web/Panel/GameOver.Web.Panel` -> `WebKind("Panel")`; `src/Windows/GameOver.Windows.Agent` -> `WindowsLayerKind("Agent")`. `Classify_ReturnsUnknown_WhenNameOrPathIsOffPattern` table: wrong layer (`GameOver.Devices.Services`), module folder differs from name (`Modules/Devices/GameOver.Families.Api`), project outside known folders (`src/Tools/GameOver.Tools`), Windows layer `Foo`, BB layer `Foo`.

- [ ] **Step 2: Run, expect FAIL (types missing). Implement `ProjectClassifier` and `ProjectKind`; run, expect PASS.**

- [ ] **Step 3: Write failing loader tests in `ProjectGraphLoaderTests`**

- `Load_FindsEveryProjectUnderSrc_WhenRepositoryIsScanned`: the count of `Projects` equals the number of `src/**/*.csproj` outside `bin` and `obj`.
- `EveryProject_IsClassified`: `Unclassified()` of the real graph is empty.
- `Load_ReadsNet11WindowsTarget_ForWindowsAgent`: `GameOver.Windows.Agent` has `net11.0-windows`; `GameOver.Windows.Domain` has `net11.0` (inherited from `Directory.Build.props`).
- `Load_ReadsReferencesPackagesAndFrameworks_ForDevicesApi`: references include `GameOver.Devices.Infrastructure` (separators normalized, name only), framework includes `Microsoft.AspNetCore.App`; `GameOver.BuildingBlocks.Application` lists package `Ardalis.Specification`.
- `Load_ParsesTargetFrameworksList_WhenProjectUsesPluralProperty` and `Load_AcceptsBackslashSeparators_WhenRunOnAnyOs`: use a temporary directory with two small `.csproj` files written by the test (a repository root marked by an empty `GameOver.slnx`); assert the parsed `TargetFrameworks` set and the resolved reference name.
- `ReferenceClosure_ReturnsTransitiveProjects_ForDevicesApi` (contains `GameOver.BuildingBlocks.Domain`, not itself).
- `WithReference_ReturnsNewGraph_WithoutChangingOriginal`.
- `Unclassified_ReportsProject_WhenUnknownKindIsAdded` (planted project via `WithProject`).

- [ ] **Step 4: Run, expect FAIL; implement `ProjectGraph` with `XDocument`; run, expect PASS.**

Conditions on items are ignored (spec: stricter). Skip `bin` and `obj`. Default target framework comes from the root `Directory.Build.props` `TargetFramework`.

---

### Task 3: Project graph rules with fixtures

**Files:**
- Create: `tests/GameOver.ArchitectureTests/ProjectGraph/ReferenceRules.cs`, `PackageRules.cs`
- Test: `tests/GameOver.ArchitectureTests/ProjectGraph/ReferenceRulesTests.cs`, `PackageRulesTests.cs`

**Interfaces:**
- Consumes: `ProjectGraph`, `ProjectInfo`, `Violation` (Task 2).
- Produces (all `static`, all return `IReadOnlyList<Violation>`): `ReferenceRules.DisallowedReferences(ProjectGraph)`, `ReferenceRules.SharedReachingOutward(ProjectGraph)`, `ReferenceRules.PlatformLayersReachingWindowsTargets(ProjectGraph)`, `PackageRules.ForbiddenPackages(ProjectGraph)`. `Violation.Project` is the referencing project; `Detail` names the target and the broken rule.

- [ ] **Step 1: Write failing tests.** Real-graph tests first, one per rule: `DisallowedReferences_ReturnsNone_WhenRealGraphIsLoaded`, same for the other three (using `ProjectGraph.Load(ProjectGraph.FindRepositoryRoot())`).

- [ ] **Step 2: Write fixture tests, each asserting exactly one violation with the expected `Project`.** Each starts from the real graph plus one planted change:
  - Layers: `GameOver.Devices.Domain` -> `GameOver.Devices.Infrastructure`; `GameOver.Devices.Application` -> `GameOver.Families.Domain`; `-> GameOver.Families.Infrastructure`; `-> GameOver.Families.Api`; `-> GameOver.Families.Application`; `GameOver.Devices.Contracts` -> `GameOver.BuildingBlocks.Domain`; `GameOver.Devices.Api` -> `GameOver.BuildingBlocks.Infrastructure`; `GameOver.BuildingBlocks.Domain` -> `GameOver.BuildingBlocks.Application` (BB referencing an outer BB); `GameOver.BuildingBlocks.Application` -> `GameOver.Devices.Contracts` (BB referencing a module).
  - Positive control: `GameOver.Devices.Application` -> `GameOver.Families.Contracts` produces no violation.
  - Shared/Windows: `GameOver.Shared.Policy` -> `GameOver.Windows.Contracts`, `-> GameOver.Web.Panel`, `-> GameOver.Devices.Domain`; a two-hop case (`Shared.Policy` -> `Shared.Theming` -> `Windows.Contracts`) caught by `SharedReachingOutward`; `GameOver.Windows.Agent` -> `GameOver.Windows.Domain`, `-> GameOver.Shared.Policy`; `GameOver.Windows.Domain` -> `GameOver.Windows.Infrastructure`; target framework `net11.0-windows` planted on `GameOver.Windows.Contracts` while `GameOver.Windows.Application` references it (caught by `PlatformLayersReachingWindowsTargets` through the closure).
  - Packages: `GameOver.BuildingBlocks.Domain` + any package; `GameOver.Devices.Domain` + `Microsoft.EntityFrameworkCore`, `+ Npgsql.EntityFrameworkCore.PostgreSQL`, `+ Mediator.Abstractions`, `+ Ardalis.Specification`, framework `Microsoft.AspNetCore.App`; `GameOver.Devices.Application` + `Microsoft.EntityFrameworkCore.Relational`, `+ Npgsql`, framework `Microsoft.AspNetCore.App`. Control: `GameOver.Devices.Application` + `Ardalis.Specification` and `Mediator.Abstractions` produce none.

- [ ] **Step 3: Run, expect FAIL; implement the rules** per the Global Constraints tables (kind-based allowlist function `IsAllowed(from, to)`, closure checks via `ReferenceClosure`). **Step 4: Run, expect PASS.** If a real-graph test fails, apply the "report, do not widen" constraint.

---

### Task 4: Server architecture scan and layer rules

**Files:**
- Create: `tests/GameOver.ArchitectureTests/Code/ServerArchitecture.cs`, `Code/CodeRules.cs` (layer rules only in this task), `Code/Fixtures/` (fixture types)
- Test: `tests/GameOver.ArchitectureTests/Code/ServerArchitectureTests.cs`, `Code/LayerRulesTests.cs`
- Delete: `tests/GameOver.ArchitectureTests/ArchUnitFeasibilityTests.cs` once the guards below cover it.

**Interfaces:**
- Produces (namespace `GameOver.ArchitectureTests.Code`):
  - `static class ServerArchitecture { static Architecture Instance { get; } }`: loads, once, `Assembly.Load(project.Name)` for every project of kind `HostKind`, `BuildingBlockKind`, `ModuleLayerKind`, and `Shared.Contracts`, all found through the graph.
  - `static class CodeRules`: `static IReadOnlyList<Violation> LayerDependencyViolations(Architecture architecture, string namespaceRoot)` and `static IReadOnlyList<Violation> ApiInfrastructureViolations(Architecture architecture, string namespaceRoot)`. A module layer namespace is `<namespaceRoot>.<Module>.<Layer>`; modules are discovered from the architecture's namespaces; `BuildingBlocks` and `Shared` are not modules. Real root is `GameOver`; fixture root is `GameOver.ArchitectureTests.Fixtures`.
  - Rules: Domain types do not depend on namespaces `Microsoft.EntityFrameworkCore`, `Microsoft.AspNetCore`, `Ardalis.Specification`, `Mediator`, or any other module. Application types do not depend on `Microsoft.EntityFrameworkCore`, `Npgsql`, `Microsoft.AspNetCore`, or another module's `Domain`, `Application`, `Infrastructure`, `Api`. Api types outside `<root>.<Module>.Api.Bootstrap` do not depend on `<root>.<Module>.Infrastructure`.

- [ ] **Step 1: Write failing guard tests in `ServerArchitectureTests`**
  - `Instance_ContainsEveryServerProject_WhenGraphIsLoaded`: every server and `Shared.Contracts` project name of the graph is in `Instance.Assemblies` (covers the empty Domain assemblies).
  - `Instance_ContainsTypesOfEveryRuleSubject_WhenRealCodeIsLoaded`: `PingHandler` (Application), a type in `GameOver.BuildingBlocks.Infrastructure.Persistence`, a type in a module `Api.Bootstrap` namespace, and a type in the host assembly are present; proves the rules below do not pass vacuously.
  - `LayerDependencyViolations_ReturnsNone_WhenRealCodeIsScanned` and `ApiInfrastructureViolations_ReturnsNone_WhenRealCodeIsScanned`.

- [ ] **Step 2: Write fixtures and failing tests.** Fixture types under `GameOver.ArchitectureTests.Fixtures.<Module>.<Layer>`; one violation each, asserted as exactly one violation naming the type:
  - Domain type using `Microsoft.EntityFrameworkCore.DbContext`; Domain type using `Ardalis.Specification.Specification<T>`; Domain type referencing another fixture module's type.
  - Application type using `Npgsql.NpgsqlConnection`; Application type referencing another module's `Domain` type; Application type using `Microsoft.AspNetCore.Http.HttpContext`; control: Application type referencing another module's `Contracts` type has no violation.
  - Api type outside `Bootstrap` using an `Infrastructure` fixture type; control: an Api type inside `Bootstrap` doing the same has no violation.

- [ ] **Step 3: Run, expect FAIL; implement `ServerArchitecture` and the two rules; run, expect PASS. Delete the feasibility test.**

A rule asked to scan a root with no modules throws `InvalidOperationException`, so a wrong `namespaceRoot` cannot pass silently.

---

### Task 5: IgnoreQueryFilters and handler rules

**Files:**
- Modify: `tests/GameOver.ArchitectureTests/Code/CodeRules.cs`
- Create: fixture types under `tests/GameOver.ArchitectureTests/Code/Fixtures/`
- Test: `tests/GameOver.ArchitectureTests/Code/QueryFilterRulesTests.cs`, `Code/HandlerRulesTests.cs`

**Interfaces:**
- Consumes: `ServerArchitecture.Instance`, `Violation`, rule conventions from Task 4.
- Produces: `CodeRules.IgnoreQueryFiltersViolations(Architecture architecture, string namespaceRoot)` and `CodeRules.HandlerReferenceViolations(Architecture architecture, string namespaceRoot)`.
  - `IgnoreQueryFilters`: no type under `namespaceRoot` calls a method named `IgnoreQueryFilters` declared by the Ardalis specification builder extensions or by EF Core `EntityFrameworkQueryableExtensions` (both overloads of the EF one). No exemption (owner decision).
  - Handlers: a Mediator handler (implements `ICommandHandler<,>`, `IQueryHandler<,>`, `IRequestHandler<,>`, `INotificationHandler<>`, or a stream variant) in module `<M>` is not referenced by types outside `<root>.<M>.`, except types in the host assembly (or nested in such types) carrying `[GeneratedCode("Mediator.SourceGenerator", ...)]`. Hand-written host code is not exempt.

- [ ] **Step 1: Write failing tests.**
  - Real code: `IgnoreQueryFiltersViolations_ReturnsNone_WhenRealCodeIsScanned`, `HandlerReferenceViolations_ReturnsNone_WhenRealCodeIsScanned`, `HandlerRule_FindsHandlers_WhenRealCodeIsScanned` (at least `PingHandler` is a subject, so the exemption is exercised: the generated registration references it and is not reported).
  - Fixtures, one violation each: a specification calling `Query.IgnoreQueryFilters()`; a service calling EF `IQueryable<T>.IgnoreQueryFilters()`; a call using the overload with filter names; a handler in module A referenced by a type in module B; a handler referenced by a nested type and by a generic type argument in module B; a hand-written type in a fixture "host" namespace referencing a handler (not exempt); controls with no violation: a fixture type carrying `[GeneratedCode("Mediator.SourceGenerator", "3.0.0.0")]` in the host namespace referencing a handler, and a handler referenced from its own module.

- [ ] **Step 2: Run, expect FAIL; implement.** If ArchUnitNET cannot see calls to methods of non-loaded assemblies (`IgnoreQueryFilters` lives in EF Core and Ardalis), STOP and report to the owner; do not switch scanning libraries on your own.

- [ ] **Step 3: Run, expect PASS.**

---

### Task 6: Documentation, full verification, status

**Files:**
- Modify: `docs/architecture/decisions/0014-clean-architecture-modules.md`, `.agents/rules/backend.md`, `.agents/rules/windows-client.md`, `AGENTS.md`, `docs/backlog/epics/E01-platform.md`

Follow `markdown-style.instructions.md` (one line per paragraph), no em-dashes, English.

- [ ] **Step 1: ADR-0014.**
  - Layout block: `GameOver.ArchitectureTests/` moves out of `tests/Server/` to `tests/GameOver.ArchitectureTests/` (covers Server, Shared, Web, and Windows).
  - Enforcement: add the rules "`Shared` references `Server`, `Web`, or `Windows`", "a project under `src/` fits no known kind", and the package rules for Domain and Application. Add a short paragraph on how: `.csproj` graph rules (run on Linux and Windows) plus ArchUnitNET code rules, fixtures prove each rule, and architecture tests are not changed or weakened without a new or updated ADR.
  - Family isolation (the sentence "An architecture test also fails when any specification calls `IgnoreQueryFilters`"): change to "any server code calls"; add that the story of the first cross-family job updates this ADR and adds a narrow named exemption with its own fixture.
  - New subsection "Open points resolved in E01-F01-S04": ArchUnitNET 0.13.5 works with .NET 11 assemblies and C# 15 unions (state what Task 1 observed), and the generated-code exemption through `GeneratedCode` (the generator emits registration into `Microsoft.Extensions.DependencyInjection`, not only `Mediator`).
- [ ] **Step 2: Agent rules.** One line in `.agents/rules/backend.md`, `.agents/rules/windows-client.md`, and `AGENTS.md` Hard rules: "Do not change or weaken the architecture tests in `tests/GameOver.ArchitectureTests/` without a new or updated ADR. When one fails, fix the code." Link ADR-0014 in the two rule files.
- [ ] **Step 3: Backlog.** Set E01-F01-S04 `Status: Done`; replace the Notes line with the approach (two-part, project path, in `linux.slnf` and `server.slnf` only, library and license, fixture convention, do not weaken tests).
- [ ] **Step 4: Verify on Windows.**

Run: `dotnet tool restore; dotnet csharpier check .; dotnet build linux.slnf; dotnet build windows.slnf; dotnet test linux.slnf`
Expected: all succeed with no warnings; the architecture test project reports every test passed. Integration tests need Docker running (Testcontainers).
- [ ] **Step 5: Verify on Linux** with the Docker command from the E01-F01-S03 notes in `docs/backlog/epics/E01-platform.md` (it builds and tests `linux.slnf`, which now includes the new project). Expected: success, including the Windows-project `.csproj` rules.
- [ ] **Step 6: Mutation check.** Temporarily add one forbidden reference (for example `GameOver.Devices.Domain` -> `GameOver.Devices.Infrastructure`) to a real `.csproj`, run the architecture tests, confirm the matching test fails with a readable message, then revert the change and confirm `git status` shows no stray edits.
- [ ] **Step 7: Report** to the owner: files changed, verification output, the branch name, and that nothing is committed.

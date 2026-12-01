# Architecture tests design (E01-F01-S04)

Story: [E01-F01-S04](../../backlog/epics/E01-platform.md). Rules: [ADR-0014 Enforcement](../../architecture/decisions/0014-clean-architecture-modules.md).

## Intent

Most code is written by AI agents, which tend to leak framework types into inner layers and reach across module boundaries. Project references already make many violations compile errors; architecture tests cover what references cannot express and catch a forbidden reference that someone adds to a `.csproj`. The tests are written once and follow the project as it grows: new modules, layers, and slices are covered automatically. They change only when an ADR changes the rules.

## Goals

- A test fails for every rule in the ADR-0014 Enforcement section, when `Shared` references `Server`, `Web`, or `Windows`, and when the Agent references anything except `Windows.Contracts` and `Shared.Theming`.
- For each rule, a deliberately broken fixture proves the rule fails.
- Every project under `src/` is classified; an unknown project fails a test, so a new project cannot silently escape the rules.
- Runs on Linux and Windows, including rules about `net11.0-windows` projects.

## Non-goals

- No rules for the web panel beyond classification (ADR-0014 does not cover it).
- No rules for test projects.
- No Roslyn analyzer, no MSBuild evaluation of conditions.
- No CI wiring (E01-F04-S01 runs `linux.slnf`, which will include this project).

## Anti-goals

- Tests that agents "fix" by weakening them. Owner decision: agents must not change or weaken architecture tests without a new or updated ADR; when a test fails, fix the code.
- Hand-maintained lists of projects or modules that drift from the repository.

## Constraints

- OSI-licensed library on the [ADR-0011](../../architecture/decisions/0011-license-agpl.md) allowlist. Chosen: `TngTech.ArchUnitNET` 0.13.5 (Apache-2.0); its dependencies Mono.Cecil, Newtonsoft.Json, JetBrains.Annotations, CycleDetection are MIT.
- NUnit, Shouldly, test naming `Method_Outcome_WhenCondition`, Arrange/Act/Assert comments ([csharp-style.md](../../../.agents/rules/csharp-style.md)). C# 15 rules from [csharp.md](../../../.agents/rules/csharp.md). Warnings as errors.
- `Windows.Agent`, `.Service`, `.Infrastructure` target `net11.0-windows` and cannot be loaded on Linux.

## Approaches

1. **Two-part (chosen by owner).** One `net11.0` test project. Reference rules read `.csproj` files of every project, including Windows ones, so they run anywhere. Rules that need code (`Api` using `Infrastructure` outside `Bootstrap`, `IgnoreQueryFilters`, handler references, transitive package leaks) use ArchUnitNET on the server assemblies. Trade-off: a package pulled in transitively by NuGet is invisible to the `.csproj` part; the code part covers it for server assemblies only.
2. **Assembly checks only.** One library, but Windows rules need a second `net11.0-windows` test project that runs only on the Windows CI job.
3. **Roslyn analyzer.** Fails at compile time, but much more code to write and maintain. Rejected.

## Design

### Project

- `tests/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`, `net11.0`. Not under `tests/Server/` because it also covers Shared, Web, and Windows. The ADR-0014 layout is updated.
- Added to `GameOver.slnx` (solution folder mirroring `tests/`), `linux.slnf`, and `server.slnf`. Not in `windows.slnf`: it would pull in the whole server, and Windows projects are covered by the `.csproj` part.
- References `GameOver.Host` (which brings in all server assemblies) and `GameOver.Shared.Contracts`. `Mediator.SourceGenerator` is `PrivateAssets="all"` in the host, so it does not run in the test project.
- New packages go into `Directory.Packages.props` under `Tests`.

### Part 1: project graph rules (`.csproj`)

- Repository root: walk up from `AppContext.BaseDirectory` to the folder containing `GameOver.slnx`.
- Scan `src/**/*.csproj`, skipping `bin` and `obj`. Read with plain XML (`XDocument`): `ProjectReference Include` (resolved to a full path), `PackageReference Include`, `FrameworkReference Include`, `TargetFramework` / `TargetFrameworks` (default `net11.0` from the root `Directory.Build.props`). Conditions are ignored, so a conditional reference counts as unconditional (stricter).
- Classification by path and name:

| Path | Name | Kind |
|---|---|---|
| `src/Server/Host/` | `GameOver.Host` | Host |
| `src/Server/BuildingBlocks/` | `GameOver.BuildingBlocks.<Layer>` | Building block (BB) of a layer |
| `src/Server/Modules/<M>/` | `GameOver.<M>.<Layer>` | Module layer |
| `src/Shared/<X>/` | `GameOver.Shared.<X>` | Shared |
| `src/Web/<X>/` | `GameOver.Web.<X>` | Web |
| `src/Windows/` | `GameOver.Windows.<Layer>` | Windows layer |

- Server `<Layer>`: `Domain`, `Application`, `Infrastructure`, `Api`, `Contracts`. Windows `<Layer>`: `Domain`, `Application`, `Infrastructure`, `Contracts`, `Service`, `Agent`. The module folder name must equal `<M>`. Any other project fails `EveryProject_IsClassified`.
- Rules are pure functions over the graph that return violations (`project -> reference: reason`); a test asserts the list is empty and prints all violations.

Allowed direct project references (allowlist; every hop is constrained, so transitive references stay inside the rules):

| Kind | May reference |
|---|---|
| BB Domain | nothing |
| BB Contracts | nothing |
| BB Application | BB Domain, BB Contracts |
| BB Infrastructure | BB Application |
| BB Api | BB Application, `Shared.Contracts` |
| Module Domain | BB Domain |
| Module Application | own Domain, own Contracts, any module's Contracts, BB Application, `Shared.Contracts` |
| Module Infrastructure | own Application, own Domain, BB Infrastructure |
| Module Api | own Application, own Infrastructure, BB Api, `Shared.Contracts` |
| Module Contracts | BB Contracts, `Shared.Contracts` |
| Host | any server or Shared project |
| Shared | other Shared projects only |
| Windows Domain | nothing |
| Windows Application | Windows Domain, Windows Contracts, `Shared.Policy`, `Shared.Contracts` |
| Windows Infrastructure | Windows Application, Windows Domain |
| Windows Contracts | nothing |
| Windows Service | Windows Application, Windows Infrastructure |
| Windows Agent | Windows Contracts, `Shared.Theming` |
| Web | not constrained |

A module layer may also reference directly any building block that its listed building block may reference, transitively (Module Api: BB Api, BB Application, BB Domain, BB Contracts; Module Infrastructure: BB Infrastructure, BB Application, BB Domain, BB Contracts; Module Domain: BB Domain only; Module Contracts: BB Contracts only). Module Api never references BB Infrastructure.

Further graph rules:

- The transitive closure of `Shared` projects contains no `Server`, `Web`, or `Windows` project.
- The transitive closure of `Windows.Domain` and `Windows.Application` contains no project targeting `net11.0-windows`.
- Packages and framework references (direct, per project, prefix match):
  - BB Domain: no `PackageReference` and no `FrameworkReference`.
  - Module Domain: no `Microsoft.EntityFrameworkCore*`, `Npgsql*`, `Microsoft.AspNetCore*`, `Ardalis.Specification*`, `Mediator*`; no `FrameworkReference Microsoft.AspNetCore.App`.
  - Module Application: no `Microsoft.EntityFrameworkCore*`, `Npgsql*`, `Microsoft.AspNetCore*`; no `FrameworkReference Microsoft.AspNetCore.App`.

### Part 2: code rules (ArchUnitNET)

- Load all `GameOver.*` server assemblies from `src/` once per run (`ArchLoader`), shared through a static holder.
- Rules match modules and layers by namespace prefix `GameOver.<M>.<Layer>`, not by assembly name, and take the namespace root as a parameter, so the same rule runs against real code and against fixtures.
- Rules:
  - Domain types do not depend on namespaces `Microsoft.EntityFrameworkCore`, `Microsoft.AspNetCore`, `Ardalis.Specification`, `Mediator`, or another module. Application types do not depend on `Microsoft.EntityFrameworkCore`, `Npgsql`, `Microsoft.AspNetCore`, or another module's `Domain`, `Application`, `Infrastructure`, `Api`. This catches transitive package leaks the `.csproj` part cannot see.
  - Types in `GameOver.<M>.Api` outside `GameOver.<M>.Api.Bootstrap` do not depend on types in `GameOver.<M>.Infrastructure`.
  - No server type calls Ardalis `IgnoreQueryFilters` (specification builder) or EF Core `EntityFrameworkQueryableExtensions.IgnoreQueryFilters`. Broader than "in specifications", matching backend.md "Never call `IgnoreQueryFilters`". Owner decision: no exemption now; the story that introduces the first cross-family job (ADR-0014 Family isolation) updates the ADR and adds a narrow, explicit exemption with its own fixture.
  - Mediator handlers (types implementing a Mediator handler interface, including request, command, query, notification, and stream variants) in module `<M>` are not referenced by types outside `GameOver.<M>.`. Exemption: host types (or types nested in host types) marked `[GeneratedCode("Mediator.SourceGenerator", ...)]`. Verified on the current build: the generator emits `MediatorDependencyInjectionExtensions` in namespace `Microsoft.Extensions.DependencyInjection`, which registers every handler by type, plus types in `Mediator` and `Mediator.Internals`; all carry that attribute. Hand-written host code is not exempt.

### Fixtures (proof that each rule fails)

- Graph rules: one test per rule takes the real graph, adds exactly one broken edge, package, or target framework, and asserts that the rule reports exactly that violation. An unknown-project fixture proves the classification rule.
- Code rules: fixture types live in the test project under a dedicated namespace root (for example `GameOver.ArchitectureTests.Fixtures`) that mimics module namespaces below it. Tests load the test assembly, point the rule at the fixture root, and assert that the rule reports the violation. Fixtures: an endpoint using an Infrastructure type outside `Bootstrap`, a specification calling `IgnoreQueryFilters`, a handler referenced from another module, a Domain type using EF Core, an Application type using another module's Domain.
- Real-code scans load only `src/` assemblies, so fixtures never appear in them.

### Documentation

- ADR-0014: test project path in Layout; Enforcement adds the `Shared` rule, the classification rule, the two-part implementation, and the "do not weaken without an ADR" policy.
- [backend.md](../../../.agents/rules/backend.md) and [windows-client.md](../../../.agents/rules/windows-client.md): one line each: do not change or weaken architecture tests without a new or updated ADR; fix the code instead.
- [AGENTS.md](../../../AGENTS.md) Hard rules: the same line, because neither rule file's `paths` covers `tests/GameOver.ArchitectureTests/`.
- Story E01-F01-S04: status Done, notes on the approach and the verification command.

### Verification

- Real repository: all rules pass on Windows and in the Linux container command from the E01-F01-S03 notes.
- Each fixture test shows its rule reporting the planted violation.
- `dotnet csharpier check .` and a warnings-as-errors build pass.

## Risks

- ArchUnitNET 0.13.5 targets `netstandard2.0` and reads IL with Mono.Cecil 0.11.6. It may not handle .NET 11 assemblies or C# 15 `union` metadata. The first plan step is a short check that loads the server assemblies and evaluates one rule. If it fails, stop and bring options to the owner (for example direct Mono.Cecil scanning, MIT).

## Calls made by the agent (owner to check)

- Test project at `tests/GameOver.ArchitectureTests/`, in `linux.slnf` and `server.slnf`, not in `windows.slnf`.
- Allowlists instead of denylists for project references; Host and Web unconstrained.
- A module layer may reference only its listed building block and what that building block references transitively.
- Handler-rule exemption by `[GeneratedCode("Mediator.SourceGenerator", ...)]` on host types, not by namespace.
- EF Core's `IgnoreQueryFilters` variant banned together with Ardalis's.
- `Mediator` added to the Domain deny list (ADR-0014 Events keeps Domain free of Mediator).
- Plain XML reading of `.csproj`, conditions ignored.
- The "do not weaken" rule also goes into AGENTS.md Hard rules.

## Left to the builder

- Type names, file layout inside the test project, and violation message format.
- Whether to use `TngTech.ArchUnitNET.NUnit` or Shouldly for assertions.
- Exact fixture namespace root, as long as real scans never see it.

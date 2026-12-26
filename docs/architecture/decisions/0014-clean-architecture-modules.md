# ADR-0014: Clean Architecture layers and vertical slices inside modules

Status: Accepted

## Context

[ADR-0001](0001-modular-monolith.md) splits the backend into eight modules but does not define how code is organized inside a module. [backend.md](../../../.agents/rules/backend.md) currently says "one project per module". The owner wants Clean Architecture principles (dependencies point inward, domain free of frameworks) combined with vertical slices, wants each module to be extractable into a separately scaled service later, and wants EF Core hidden behind a unit of work and a generic repository instead of a growing set of per-query repository methods.

Most code is written by AI agents. Agents tend to leak framework types (EF attributes, `HttpContext`) into domain code and to reach across module boundaries. Boundaries enforced by the compiler are cheaper to keep than boundaries enforced only by review.

The [Ardalis Clean Architecture template](https://github.com/ardalis/CleanArchitecture) was reviewed as prior art. Its principles are adopted; the template itself is not used because it conflicts with existing decisions (`Ardalis.Result` versus unions from [ADR-0013](0013-expected-errors-as-unions.md), xUnit versus NUnit, SQL Server, a single application instead of eight modules).

## Decision

### Projects per module

Each module has five projects. Example for Devices:

| Project | Contents | May reference |
|---|---|---|
| `GameOver.Devices.Domain` | Aggregates, entities, value objects, domain events, domain errors | `GameOver.BuildingBlocks.Domain`, `GameOver.BuildingBlocks.Contracts`, `GameOver.Shared.Policy` |
| `GameOver.Devices.Application` | Vertical slices: commands, queries, handlers, specifications, models; implementations of the module's `Contracts` interfaces | Own `Domain`, `GameOver.BuildingBlocks.Application`, `GameOver.Shared.Contracts`, `GameOver.Shared.Policy`, other modules' `Contracts` |
| `GameOver.Devices.Infrastructure` | `DbContext`, entity configurations, migrations, repository and unit of work wiring, interceptors | Own `Application` and `Domain`, `GameOver.BuildingBlocks.Infrastructure` |
| `GameOver.Devices.Api` | Minimal API endpoints, module-specific endpoint filters, module registration entry point | Own `Application`, `GameOver.BuildingBlocks.Api`, `GameOver.Shared.Contracts`; own `Infrastructure` only from the `Bootstrap` namespace |
| `GameOver.Devices.Contracts` | The module's public surface for other modules: interfaces for synchronous calls and integration event records | `GameOver.BuildingBlocks.Contracts`, `GameOver.Shared.Contracts` |

### Building blocks

Code shared by several modules lives in building-block projects, one per layer, so that each can become a NuGet package when modules are extracted into services:

| Project | Contents | May reference |
|---|---|---|
| `GameOver.BuildingBlocks.Domain` | Shared kernel: `Entity` (`Guid` ID created with `Guid.CreateVersion7()`), `AggregateRoot` (collects domain events), `IDomainEvent` (plain marker, not a Mediator type), `IAuditable`, `IFamilyOwned`, `IFamilyRoot` (marker for the entity that defines a family) | `BuildingBlocks.Contracts`, no packages |
| `GameOver.BuildingBlocks.Contracts` | `IIntegrationEvent` (carries the `FamilyId` of the event), the `IError` marker interface, shared error records `NotFoundError`, `ValidationError`, `ConflictError`, `ForbiddenError` (namespace `GameOver.BuildingBlocks.Contracts.Errors`), and other types that module `Contracts` projects share | nothing |
| `GameOver.BuildingBlocks.Application` | `IRepository<T>`, `IReadRepository<T>`, `IUnitOfWork`, `IModuleCommits`, `IDomainEventHandler<TEvent>` and `AddDomainEventHandler`, `IIntegrationEventHandler<TEvent>` and `AddIntegrationEventHandler`, `AddIntegrationEvent` and the event declarations, Mediator pipeline behaviors, `ICallerContext`, `ICallerContextWriter`, and the caller kinds (`Caller`) | `BuildingBlocks.Domain`, `BuildingBlocks.Contracts` |
| `GameOver.BuildingBlocks.Infrastructure` | EF Core repository implementation, the restricted specification evaluator, unit of work base, interceptors, domain and integration event dispatch (`DomainEventDispatcher` and `IntegrationEventDispatcher`), the outbox (`AddOutbox`, storing, delivery, and the retry job, [ADR-0031](0031-transactional-outbox.md)), module migrator (`IModuleMigrator`), `ModuleDbContext` (base class of every module `DbContext`), the `FamilyScope` query filter and its `AcrossFamilies` opt-out, `FamilyWriteGuard` (the write-side counterpart of that filter), the `AcquireTransactionLock` and `TryAcquireTransactionLock` extensions on `ModuleDbContext` | `BuildingBlocks.Application` |
| `GameOver.BuildingBlocks.Api` | Shared helpers for translating common errors to HTTP, endpoint registration helpers | `BuildingBlocks.Application`, `GameOver.Shared.Contracts` |

Rules:

- Technical code only. No domain concepts (family, device, policy, usage). A type that two modules need because of its business meaning belongs to one module's `Contracts`, not to a building block.
- A module layer references only the building block of the same layer or of a more inner layer, and the building blocks that one references (for example `Devices.Domain` sees only `BuildingBlocks.Domain` and `BuildingBlocks.Contracts`). Building blocks never reference modules.
- Building blocks are treated as a public API: changes must not break modules silently, because after extraction each change becomes a package version. Code moves into a building block when a second module needs it, not in advance.

`GameOver.Shared.Contracts` (`src/shared/contracts`) holds API DTOs used by the server, the web panel, and the Windows client: wire records only, no behavior. Exception: the namespace `Panel` holds the contract between the panel and its host, constants included ([ADR-0016](0016-web-panel-bff.md), Host structure). The public contract of the API is its OpenAPI document ([ADR-0017](0017-independent-web-panel.md)). A module's `Contracts` project is server-internal and is not referenced by clients.

Update of 2026-12-23 (owner decision, E05-F02-S01): a module `Domain` and `Application` may reference `GameOver.Shared.Policy`, named explicitly in the reference rule. The policy engine is pure domain rules that the server and the PC both run ([ADR-0027](0027-device-and-shared-daily-limits.md), [ADR-0028](0028-nodatime-time-zone-rules.md)), and the earlier allowlist predates it. To stay safe to reference from `Domain`, the library may depend on no package except `NodaTime`, no framework, and no other project. Only `Domain` and `Application` reference it directly; `Api` and `Infrastructure` may use its types that their own `Domain` or `Application` expose, to map them.

Shared errors move from `src/shared/contracts/Errors` ([ADR-0013](0013-expected-errors-as-unions.md)) to `BuildingBlocks.Domain`, so that `Domain` can return them without seeing API DTOs. Clean Architecture does not require a separate project for them; the shared kernel is the innermost shared layer. Errors never cross the wire (endpoints translate them to HTTP), so clients do not need them. If the Windows client later needs the same error types, they move to a dependency-free shared project.

Update of 2026-12-12 (owner decision, E02-F05-S03): `IError` and the shared errors move again, from `BuildingBlocks.Domain` to `BuildingBlocks.Contracts`, because a module `Contracts` interface returns them (for example `IDeviceIdentities.Create` returns `ValidationError` or `ConflictError`) and a `Contracts` project may reference only `BuildingBlocks.Contracts`. `BuildingBlocks.Domain` references `BuildingBlocks.Contracts`, which has no dependencies, so `Domain` still sees the errors and nothing else outward. Rejected: error records per `Contracts` project without `IError`, which would split the error vocabulary and lose the generic error check of the transaction behavior.

Update of 2026-12-13 (owner decision, E03-F01-S02): the one exception to "no domain concepts" is the family scope: `IFamilyOwned`, `ICallerContext` and the caller kinds, `ModuleDbContext`, the `FamilyScope` filter with its opt-out, and `IIntegrationEvent.FamilyId` (added by [ADR-0031](0031-transactional-outbox.md), because delivery sets the family scope from it). It is a cross-cutting security boundary that every module needs identically, not domain behavior. The family concept itself (memberships, who belongs to which family) stays in the Families module.

Not every module needs all five projects. A module creates only the layers it has: for example, Realtime has no tables, so it has no `DbContext` and may have no `Domain` project. Architecture tests apply to whichever layers exist.

### Type visibility

- Types used by another layer of the same module (domain entities used by `Infrastructure`, commands used by `Api`) are `public`. Other modules cannot reach them because they may reference only `Contracts`; architecture tests confirm this.
- Mediator handlers are `public sealed`: the generated mediator lives in the host assembly and cannot reach `internal` handlers (resolved in E01-F01-S02, see below). An architecture test forbids referencing handlers outside their module.
- Everything else stays `internal`: module repository registrations, `DbContext`s, entity configurations, endpoint helpers. Building-block implementations are `internal` when modules reach them only through a registration helper (`AddRepositories` for the repositories, `AddModuleDbContext` for `UnitOfWork`); they are `public` when module assemblies derive from or name them (`ModuleDbContext`).
- This refines the "internals are `internal`" rule in [backend.md](../../../.agents/rules/backend.md) and [csharp-style.md](../../../.agents/rules/csharp-style.md) for a multi-project module.

### Layout and solution

```
src/server/
  host/GameOver.Host/                         composition root, calls AddDevicesModule() etc.
  building-blocks/GameOver.BuildingBlocks.Domain/
  building-blocks/GameOver.BuildingBlocks.Contracts/
  building-blocks/GameOver.BuildingBlocks.Application/
  building-blocks/GameOver.BuildingBlocks.Infrastructure/
  building-blocks/GameOver.BuildingBlocks.Api/
  modules/devices/GameOver.Devices.Domain/
  modules/devices/GameOver.Devices.Application/
  modules/devices/GameOver.Devices.Infrastructure/
  modules/devices/GameOver.Devices.Api/
  modules/devices/GameOver.Devices.Contracts/
src/windows/                                  Windows client, see Windows client below
  GameOver.Windows.Domain/  .Application/  .Infrastructure/  .Contracts/  .Service/  .Agent/
src/tests/
  unit/GameOver.Devices.UnitTests/                  Domain and Application
  integration/GameOver.Devices.IntegrationTests/    Infrastructure and Api, PostgreSQL via Testcontainers
  unit/GameOver.Windows.UnitTests/  integration/GameOver.Windows.IntegrationTests/  unit/GameOver.Windows.Agent.UnitTests/
  fitness/GameOver.ArchitectureTests/               architecture tests for Server, Shared, Web, and Windows
  fitness/GameOver.QualityTests/                    code inspection gate, see ADR-0015
```

- Folder names follow [ADR-0021](0021-repository-layout.md): a module folder is the kebab-case of the module name (`GameOver.AuditLog.*` lives in `modules/audit-log/`); test projects sit flat in their category folder.
- One `.slnx` whose solution folders mirror the directories, so each module collapses into one folder in the IDE.
- Solution filters: `server.slnf` (server and shared projects, the fast backend loop; it leaves out `GameOver.Server.E2ETests`, while `linux.slnf` keeps the project, so CI compiles it; its scenarios write into the dev database and stop the shared Zitadel, so they run only with the environment variable `E2E_RUN=true`, never because a stack is up), `linux.slnf` (every project that builds on Linux: server, shared, web panel, and the `net11.0` Windows client layers; used by the Ubuntu CI job), `web.slnf` (the web panel, the panel host, their tests, and the shared projects they reference; builds on Linux), and `windows.slnf` (shared and all Windows client projects; built by the Windows CI jobs, which run only the test projects that cannot run on Linux). Per-module filters are optional.
- Two test projects per module, not one per layer.
- Tests that need the running host (`GameOverFactory`) live in `GameOver.Host.IntegrationTests/<Module>/`; all other module integration tests live in `GameOver.<Module>.IntegrationTests`.

### Vertical slices

Inside `Application`, folders follow use cases, not technical layers: `Pairing/PairDevice/` contains the command, its handler, its union result, its specifications, and its models. Endpoints in `Api` mirror the same folders.

### Mediator

- Library: [martinothamar/Mediator](https://github.com/martinothamar/Mediator) (`Mediator.Abstractions`, `Mediator.SourceGenerator`, MIT, source generated, no reflection). MediatR 13+ is excluded: its license (RPL-1.5 or commercial, [Lucky Penny FAQ](https://luckypennysoftware.com/faq)) is not on the [ADR-0011](0011-license-agpl.md) allowlist.
- Used for commands and queries inside a module (endpoint to handler). Not used for events: Mediator does not support generic notification wrappers that keep `Domain` and `Contracts` free of a Mediator dependency (see Events).
- `Mediator.SourceGenerator` is referenced only by the host and scans all referenced assemblies. Building blocks must not declare open generic message types, because the generator emits code that does not compile for them.
- Not used for synchronous calls between modules. A module calls another module only through an interface in that module's `Contracts` project, so dependencies stay visible to the compiler and to architecture tests.
- Command and query results are unions per [ADR-0013](0013-expected-errors-as-unions.md).
- Pipeline behaviors: logging for all requests; a transaction behavior for commands that calls `IUnitOfWork.SaveChanges` when the handler returns a success case and skips it when it returns an error. Errors are recognized through a marker interface `IError` implemented by every error record (`response is IUnion { Value: IError }`).
- Each module's `IUnitOfWork` is a keyed service. The key is the module's Application assembly name, exposed as `<Module>Module.Key`; the transaction behavior resolves it from the command's assembly. A command from an assembly without a registered unit of work throws `InvalidOperationException` (programmer error).
- Input validation runs at the endpoint before the command is sent (built-in minimal API validation, see Open points resolved in E02-F01-S01), not in a pipeline behavior.

### Data

- Each module has its own `DbContext`, PostgreSQL schema, and `IUnitOfWork`. No transaction spans modules.
- `AddModuleDbContext` also registers the module's `IModuleMigrator`. The host's `migrate` command runs all of them; the API never migrates at startup (E01-F03-S02). Migrations are EF Core tool output in `<Module>.Infrastructure/Data/Migrations`, marked `generated_code` in `.editorconfig`.
- Code that must know whether its commit lost a race before it continues commits through the module's keyed `IModuleCommits` instead of `IUnitOfWork`. A changed row version, or a violation of a unique index that the module names in `AddModuleCommits`, returns `ConflictError`; every other failure throws. Both clear the change tracker.
- The transaction behavior commits only commands. Code that writes outside a command (integration event handlers, implementations of `Contracts` interfaces) calls its own module's `IUnitOfWork.SaveChanges`, or `IModuleCommits.Commit` when it handles conflicts, explicitly.

### Consistency across modules

Modules are treated as if they were already separate services. A `Contracts` call that writes into another module commits independently of the caller's command, so a flow that writes into several modules is not atomic and needs a rollback strategy, as in a microservice architecture.

- Prefer flows that write into one module and inform others through integration events (eventual consistency).
- When a flow must write into several modules, its story designs it explicitly: call order chosen so that a failure leaves a retryable state, idempotent operations so that a retry is safe, and a compensating action for each step that cannot be retried.
- Integration events are stored in a transactional outbox and delivered until every handler succeeds ([ADR-0031](0031-transactional-outbox.md)).
- Sagas (process managers with persisted state) are introduced with the first flow whose compensation must survive a process restart, or when a module is extracted. That change gets its own ADR.
- Repositories are generic and work only on aggregate roots:
  - `IRepository<T> where T : AggregateRoot`: `GetById`, `FirstOrDefault(spec)`, `List(spec)`, `Any(spec)`, `Count(spec)`, `Add`, `Remove`. Repositories never save; the unit of work does.
  - `IReadRepository<T>`: the same queries plus projections (`List<TResult>(ISpecification<T, TResult>)`), executed without change tracking. Used by query handlers to read straight into DTOs.
  - New queries are new specification classes, never new repository methods.
- Specifications use [Ardalis.Specification](https://github.com/ardalis/Specification) (MIT). `Application` references only the `Ardalis.Specification` package, which has no EF dependency. `Infrastructure` references `Ardalis.Specification.EntityFrameworkCore` for evaluation. The library's `RepositoryBase` is not used; our repository interfaces are defined in `BuildingBlocks.Application` so that saving stays in the unit of work.
- Specifications live in `Application`, next to the slice that uses them. Specifications reused by several slices live in a shared folder of the module.
- Children of an aggregate are loaded with the aggregate through `AutoInclude` in the entity configuration. Read projections use `Select` and do not need includes.
- Bulk `ExecuteUpdate` and `ExecuteDelete` bypass interceptors and domain events. They are allowed only in infrastructure jobs such as retention cleanup and for the outbox rows during delivery ([ADR-0031](0031-transactional-outbox.md)), never in command handlers.

### Family isolation

- Every family-owned entity has `FamilyId`; `AddModuleDbContext` applies the `FamilyScope` filter to every `IFamilyOwned` entity of a `ModuleDbContext`, from the current family context (see [backend.md](../../../.agents/rules/backend.md)).
- `Application` cannot disable the filter: it has no EF reference, and the specification evaluator in `BuildingBlocks.Infrastructure` is built without Ardalis's `IgnoreQueryFiltersEvaluator`. An architecture test also fails when any server code calls `IgnoreQueryFilters` (Ardalis or EF Core), with one exemption, `FamilyScope.AcrossFamilies` (see below).
- Jobs that legitimately work across families (for example retention) use a dedicated infrastructure service.
- Residual risk: raw SQL (`Database.SqlQuery`, `ExecuteSql`, `GetDbConnection`) does not go through the query filters. No rule checks it; it is reviewed by hand and allowed only in module `Infrastructure`.

Update of 2026-12-13 (owner decision, E03-F01-S02): `AddModuleDbContext` applies the named query filter `FamilyScope` to every `IFamilyOwned` entity of a `ModuleDbContext`. The filter reads the caller's families from `ICallerContext` at query time, so a context created before the caller is known still sees the families set later, and it fails closed: an unset caller means no families, never all families. `FamilyScope.AcrossFamilies` is the only bypass. It skips only the `FamilyScope` filter (other filters stay) and may be called only from module `Infrastructure`. The Families `FamilyMemberships` lookup is the first caller. This replaces the earlier plan that the first cross-family job adds the exemption.

Update of 2026-12-14 (owner decision, E03-F01-S01): a write of family-owned data gets a second layer next to the query filter, so a cross-family write fails even when application code misses the filter. `GameOver.BuildingBlocks.Domain.IFamilyRoot : IFamilyOwned` marks the entity that defines a family; only `Family` implements it.

- In memory: `FamilyWriteGuard`, a `SaveChangesInterceptor` in `BuildingBlocks.Infrastructure`, checks the current `FamilyId` of every added `IFamilyOwned` entry, and the original and current `FamilyId` of every modified or deleted entry, against the caller's families. An added `IFamilyRoot` must have `FamilyId` equal to its own ID for every caller kind; only a `ParentCaller` gets that ID added to its allowed families, so a `SystemCaller` ([ADR-0031](0031-transactional-outbox.md)) cannot create a family. A refused write throws `InvalidOperationException` naming only the entity type.
- In the database: `FamilyScopeModelCustomizer` marks `FamilyId` of every root `IFamilyOwned` entity, and the ownership foreign key of an owned entity with its own table, as an EF concurrency token, so an `UPDATE` or `DELETE` matches the stored family and a mismatch fails with `DbUpdateConcurrencyException`. It rejects two mappings at model creation because their `FamilyId` token would not be checked: a family-owned table-per-type hierarchy, and a nested owned entity whose ownership foreign key references an alternate key of its owner.
- A save that changes only owned rows still checks every owner on the chain (`OwnedEntityRoots`). A root whose `FamilyId` is part of a key that cannot be marked modified gets its stored family verified with `SELECT ... FOR SHARE` in the write's transaction (`StoredFamilyVerification`).
- Raw SQL, `ExecuteUpdate`, and `ExecuteDelete` skip both layers and must scope by the caller's families (see the residual risk above). The one exception is described in the update of 2026-12-22 below.

Update of 2026-12-22 (owner decision, E04-F02-S01): a cleanup job (`ICleanupJob`) in module `Infrastructure` may delete family-owned rows of all families with `ExecuteDelete` over `FamilyScope.AcrossFamilies`. The condition may use only the age or state of the row itself, never input from a caller. Inserting or updating rows across families still has no opt-out. First user: the job `devices-accounts`, which deletes device accounts 90 days after they were removed from the PC.

### Entity keys

- Entity keys are `Guid` values created in code by `Entity` (`Guid.CreateVersion7()`), never generated by the database (no identity columns, sequences, or SQL-computed defaults). GUID v7 keeps keys roughly sortable by creation time ([RFC 9562 section 5.7](https://www.rfc-editor.org/rfc/rfc9562#section-5.7)), which API responses may expose.
- Architecture tests enforce it (see Enforcement): a class in a module `Domain` namespace with an `Id` property must derive from `Entity`, and no server code may call an EF Core API that lets the database generate a key or default value. Generated migrations and snapshots are scanned too: a property with a constant default keeps `ValueGeneratedNever()` in its mapping, so EF Core does not write `ValueGeneratedOnAdd` into them.

### Cross-module authorization policies

- `Api` may not reference another module's `Contracts` (see Enforcement). When its endpoints need a policy that another module owns, its own `Application` re-exports the policy name as a constant, for example `GameOver.Families.Application.FamilyPolicies.VerifiedParent = GameOver.Identity.Contracts.Parents.ParentPolicies.VerifiedParent`. `Api` names the local constant; the owning module keeps the only definition of what the policy requires.

### Events

- Aggregates record domain events. The unit of work collects them from tracked aggregates, commits, then passes them to `DomainEventDispatcher` (`BuildingBlocks.Infrastructure`), which looks up the `IDomainEventInvoker` registered for the event's runtime type and calls every `IDomainEventHandler<TEvent>`. Modules register handlers explicitly in Bootstrap with `services.AddDomainEventHandler<TEvent, THandler>()` (`BuildingBlocks.Application`), which also registers the typed invoker, so dispatch uses no reflection. An event without a registered handler is skipped.
- Domain events stay inside the module. A module that informs other modules declares in its `Application` bootstrap how a domain event maps to an `IIntegrationEvent` record in its `Contracts`: `services.AddIntegrationEvent<TDomainEvent, TEvent>(name, map)`. Nothing is published by hand. Other modules register scoped `IIntegrationEventHandler<TEvent>` implementations with `AddIntegrationEventHandler<TEvent, THandler>()`. A subscriber that writes saves through its own module's `IUnitOfWork`, or `IModuleCommits.Commit` when it handles conflicts.
- The unit of work stores the mapped event in the module's outbox table in the same transaction as the change, and delivers it after the commit and after the domain events. `IntegrationEventDispatcher` awaits each handler in-process, each in its own DI scope with the caller `SystemCaller` and only the family of the event. A handler that throws or cannot be created is logged by handler and event type and does not stop the remaining handlers. A failure never affects the committed request. The log records include the exception type and stack frames without source file information. Do not log event payloads, exception messages, inner exceptions, or the exception object itself.
- Dispatch after the commit ignores request cancellation, so a client abort does not skip side effects. A domain event is lost when the process dies after the commit. An integration event is not: the hourly `cleanup` command delivers it again until every handler succeeds. Handlers must be idempotent. [ADR-0031](0031-transactional-outbox.md) has the design and the rules for handlers.

Update of 2026-12-15 (owner decision, E03-F02-S01): use in-process dispatch for integration events instead of Mediator. Domain and integration dispatch retain separate typed loops. `IDomainEventHandler<TEvent>` and `IIntegrationEventHandler<TEvent>` may each suppress `CA1711` locally because they are message handlers, not .NET event delegates. The analyzer stays enabled for other types.

### Identity module

ASP.NET Core Identity (and OpenIddict, for a built-in provider) bring their own EF entities and stores ([ADR-0008](0008-identity-openiddict.md)). They stay in `GameOver.Identity.Infrastructure`, together with the user entity derived from `IdentityUser`. `Identity.Domain` holds only domain concepts the product owns (for example the parent account's link to a family), and `Identity.Application` reaches framework services (`UserManager`, token issuing) through interfaces it defines and `Infrastructure` implements. Details are designed in E02. Update of 2026-12-11: with the external provider of [ADR-0024](0024-external-identity-provider.md) the Identity module no longer uses ASP.NET Core Identity; the parent is a domain aggregate `Parent` in `Identity.Domain` with its own table.

Parents and devices authenticate with an external provider ([ADR-0024](0024-external-identity-provider.md)): the provider's issuer and subject map to our parent and device IDs, and calls to the provider go through ports in `Identity.Application` with one adapter per provider in `Identity.Infrastructure`. The API issues no tokens.

### Technical cross-cutting concerns

- EF Core `SaveChangesInterceptor` sets audit timestamps (`CreatedAt`, `UpdatedAt`) from `TimeProvider`. Business reactions to changes are domain events, never interceptors.

### Extracting a module later

The structure makes extraction possible without rewriting module code:

- `Contracts` interfaces get an HTTP or gRPC client implementation in the caller and an endpoint in the extracted service.
- In-process delivery from the outbox is replaced by a broker adapter.
- The module's schema moves to its own database; no cross-schema queries or foreign keys exist ([backend.md](../../../.agents/rules/backend.md)).
- Token validation runs in each service, not through shared host state: JWT validation against the identity provider ([ADR-0024](0024-external-identity-provider.md)).

### Infrastructure calls

Owner decision of 2026-12-22 (E06-F05-S01), for all code under `src/`, server and clients:

- Code never calls infrastructure directly: file system, registry, processes, network, environment variables and known folders, system clock, data protection, Windows identity, P/Invoke. It uses a port (an interface named after what the code needs) with an adapter. This makes the logic testable with a substitute and keeps it free of platform types. The port for the clock, including elapsed time, is `TimeProvider`. Exceptions in the Windows client: time that must exclude sleep and hibernation is read through `IUnbiasedClock` ([ADR-0005](0005-windows-client-service-agent.md)), and time that must include them through `IUptimeClock`, because `TimeProvider` does not promise to count through sleep ([ADR-0010](0010-offline-first-sync.md)).
- The port lives in `Application`, the adapter in `Infrastructure`. An adapter only translates: it calls the platform API and turns its results and expected failures into the port's types. Decisions stay in `Application`. `UnauthorizedAccessException` may pass through a port, because any operation can be denied and the type is not tied to a platform; the logic that expects it turns it into its own result.
- Every native call (P/Invoke) goes through a port, also when there is only one call and no test replaces the port. The port describes the capability, not the native function. The native function is a `private` member of the adapter, never part of a shared class such as `NativeMethods`.
- A project without these layers (the theme generator) keeps the port and its adapter next to the code that uses them.
- In every project that has a DI container, server and clients, an adapter used while the application runs is registered in the container by the project's `Bootstrap` code, and its consumers receive the port through the constructor. They never create the adapter themselves or take it from a static factory.
- The only exception is code that runs before the container exists: its adapters are created by a factory in the `Bootstrap` namespace of `Infrastructure` (`StartupAdapters` in the Windows client). When a port from that factory is also needed at run time, it is registered in the container too.
- Configuring a framework that does its own I/O (JSON configuration files, Serilog sinks, EF Core providers, the HTTP client factory) in a `Bootstrap` namespace is not a direct call.
- Connecting the process to the Windows service control manager is hosting, not an infrastructure call of the application (owner decision of 2026-12-23, E06-F01-S04). It stays in `GameOver.Windows.Service` behind an internal interface and has no port in `Application`: no use case needs it, and the service control manager calls the process from outside, as Kestrel does in `GameOver.Host`.
- Exempt: C# scripts outside `src/` (`build/scripts/`, `deploy/`) and tests.
- Rejected: [System.IO.Abstractions](https://github.com/TestableIO/System.IO.Abstractions). It covers only the file system, its interface is as wide as `System.IO`, and Windows access rules would still reach the logic.

### Windows client

The Windows client mirrors the layers of a server module, so that humans and agents read server and client code the same way (decided in E01-F01-S03). The client is one area, not several modules:

| Project | Target | Contents | Server counterpart | May reference |
|---|---|---|---|---|
| `GameOver.Windows.Domain` | `net11.0` | Accounting state, usage intervals, account mapping | `<Module>.Domain` | nothing |
| `GameOver.Windows.Application` | `net11.0` | Vertical slices (`Accounting/`, `Enforcement/`, `Sync/`, `Pairing/`, ...) and the ports for operating system functions: sessions, logoff, named pipes, credential storage, local storage | `<Module>.Application` | Own `Domain` and `Contracts`, `GameOver.Shared.Policy`, `GameOver.Shared.Contracts` |
| `GameOver.Windows.Infrastructure` | `net11.0-windows` | Adapters implementing the ports with Windows APIs and SQLite | `<Module>.Infrastructure` | Own `Application` and `Domain` |
| `GameOver.Windows.Contracts` | `net11.0` | Versioned IPC messages between service and agent | `GameOver.Shared.Contracts` (for the web panel) | nothing |
| `GameOver.Windows.Service` | `net11.0-windows` | Windows service host and composition root | `GameOver.Host` | Own `Application` and `Infrastructure` |
| `GameOver.Windows.Agent` | `net11.0-windows` | Avalonia UI, plain MVVM, no authority ([ADR-0005](0005-windows-client-service-agent.md)) | web panel | Only `GameOver.Windows.Contracts` and `GameOver.Shared.Theming` |

- `Domain` and `Application` target `net11.0`, so Windows APIs cannot leak into them and their tests run on Linux in CI.
- The Agent cannot compile against accounting or enforcement code: it sees only IPC messages and theme resources.
- Same conventions as the server: `Bootstrap/<Project>Bootstrap.cs` entry points (`AddWindowsApplication()`, `AddWindowsInfrastructure()`), slices in `Application`, unions for expected errors, `Models` folders, test naming.
- Tests: `GameOver.Windows.UnitTests` (Domain and Application, Linux), `GameOver.Windows.IntegrationTests` (Infrastructure and the service host composition, Windows), `GameOver.Windows.Agent.UnitTests`.
- Mediator on the client. Update of 2026-12-18 (owner decision, E06-F01-S01): the client uses Mediator, as the server does, for CQRS and the mediator pattern without custom dispatch code, not for pipeline behaviors. `GameOver.Windows.Application` references `Mediator.Abstractions`; only `GameOver.Windows.Service`, the composition root, references `Mediator.SourceGenerator` and calls `AddMediator()` with the scoped lifetime, so that hosted services create a scope per operation. There are no pipeline behaviors yet; the client adds its own when it needs them. The client never references server building blocks and shares no project with the server: it is self-contained although it lives in this repository (a separate repository may make sense later). Rejected: no Mediator (direct use-case interfaces), and moving the behaviors into a shared project.
- Data access on the client. Update of 2026-12-22 (owner decision, E06-F05-S01): the client has its own `Entity` and `AggregateRoot` (`GameOver.Windows.Domain`), `IRepository<T>` and `IUnitOfWork` (`GameOver.Windows.Application`), and their EF Core implementations (`GameOver.Windows.Infrastructure`), with the server's names and roles. The unit of work is not keyed, because the client has one database, and command handlers commit explicitly, because there is no transaction behavior. Specifications, `IReadRepository<T>`, and domain events are added when a story needs them ([ADR-0030](0030-windows-client-local-storage.md)). The rules about `ModuleDbContext` and `AddDbContext` in Enforcement apply to server code only.
- The client does not reference server building blocks. If it needs `IError` or the shared errors, they move to a dependency-free shared project (see Building blocks).

The web panel follows its own ADRs ([ADR-0016](0016-web-panel-bff.md), [ADR-0017](0017-independent-web-panel.md)); from this ADR only the reference rule in Enforcement applies to it.

### Enforcement

Architecture tests (E01-F01-S04) fail when:

- `Domain` references EF Core, ASP.NET Core, Ardalis.Specification, Mediator, or any other module.
- `Application` references EF Core, Npgsql, ASP.NET Core, or another module's `Domain`, `Application`, `Infrastructure`, or `Api`.
- `Api` or `Infrastructure` references any type of another module, including that module's `Contracts` (a type of `GameOver.BuildingBlocks` and `GameOver.Shared` is not another module). Calls to another module go through `Application`, so only `Application` may use other modules' `Contracts`.
- `Api` uses `Infrastructure` types (its module's or `GameOver.BuildingBlocks.Infrastructure`) outside its `Bootstrap` namespace.
- A type outside a `*.Zitadel` namespace or module `Infrastructure.Bootstrap` depends on a type in a `*.Zitadel` namespace.
- A module `Contracts` project references anything except `GameOver.BuildingBlocks.Contracts` and `GameOver.Shared.Contracts`. This includes any package or framework reference.
- A module layer references a building block of a more outer layer, or a building block references a module. `BuildingBlocks.Domain` may reference only `BuildingBlocks.Contracts`, and `BuildingBlocks.Contracts` nothing.
- Any server code, in any namespace, calls `IgnoreQueryFilters`. The only exemption is the body of `GameOver.BuildingBlocks.Infrastructure.Data.FamilyScope.AcrossFamilies`, matched by full name, so a type with the same simple name elsewhere is still reported.
- A type outside module `Infrastructure` namespaces (`GameOver.<Module>.Infrastructure`, where `<Module>` is a real module: not `BuildingBlocks`, `Host`, `Shared`, `Web`, or `Windows`) calls `FamilyScope.AcrossFamilies`.
- A class in a module `Domain` namespace (`GameOver.<Module>.Domain`, not `BuildingBlocks`) has a `Guid` property named `FamilyId` but does not implement `IFamilyOwned`, because the family query filter applies only to `IFamilyOwned` entities. The one exception is `GameOver.Identity.Domain.Devices.DeviceIdentity`, matched by full name: the device registry row is read before any caller exists ([ADR-0024](0024-external-identity-provider.md)). Domain events (types implementing `IDomainEvent` that do not derive from `Entity`) are not checked: they are never persisted, so neither the filter nor the write guard applies to them, and the marker would suggest a protection they do not have. A type that derives from `Entity` is checked even when it implements `IDomainEvent` (update of 2026-12-15, owner decision, E03-F02-S01).
- A class derives from `DbContext` without deriving from `ModuleDbContext` (`ModuleDbContext` itself is exempt by full name).
- `AddDbContext`, `AddDbContextPool`, or `AddDbContextFactory` is called from outside `GameOver.BuildingBlocks.Infrastructure`, so every context is registered through `AddModuleDbContext`.
- A Mediator handler is referenced outside its own module. The only exemption is the registration code that Mediator.SourceGenerator emits into the host assembly, recognized by `[GeneratedCode("Mediator.SourceGenerator", ...)]`. A handler declared outside any module (in a building block or the host) has no owning module, so references to it are not checked.
- Source under `src/windows/` uses `DataProtectionScope.LocalMachine`, casts to `DataProtectionScope`, or imports it with `using static` or an alias (`LocalMachineScopeViolations`, [ADR-0030](0030-windows-client-local-storage.md)).
- Source under `src/`, outside `src/tests/` and `*.Infrastructure` projects, calls infrastructure directly (`DirectInfrastructureCallViolations`, see Infrastructure calls). The rule matches a list of known APIs in the source text, so an API missing from the list is found only in review and then added. The one named exemption is the adapter `ThemeFiles` of the theme generator. That adapters in `Infrastructure` hold no decisions is checked in review.
- Source under `src/`, outside `src/tests/`, declares a native function (`LibraryImport`, `DllImport`) that is not `private`, or declares it in a file without a class that implements an interface (`NativeCallViolations`, see Infrastructure calls). Whether the port is well chosen is checked in review.
- `GameOver.Windows.Domain` or `GameOver.Windows.Application` references a `net11.0-windows` project, or the Agent references anything except `GameOver.Windows.Contracts` and `GameOver.Shared.Theming`.
- A `GameOver.Shared.*` project references (directly or transitively) a server, web panel, or Windows project.
- `GameOver.Shared.Policy` references a project, a framework, or a package other than `NodaTime`, or a module `Contracts`, `Infrastructure`, or `Api` project references it (update of 2026-12-23, owner decision, E05-F02-S01).
- A web project references anything outside its allowlist ([ADR-0016](0016-web-panel-bff.md), [ADR-0017](0017-independent-web-panel.md)): `GameOver.Web.Panel` may reference `GameOver.Shared.Contracts` and `GameOver.Shared.Theming`, and `GameOver.Web.Host` may reference `GameOver.Web.Panel` and `GameOver.Shared.Contracts`. Neither may reach a server project or `GameOver.Shared.Policy`, also not through another project.
- A type of a layer assembly (`GameOver.<Module>.<Layer>` or a building block) is declared outside the namespace of that assembly, which would let it escape the namespace-based rules. The only exemption is the logging code that `stbychkov.AutoLoggerMessage` emits ([csharp-style.md](../../../.agents/rules/csharp-style.md), Logging): exactly the types `Microsoft.Extensions.Logging.AutoLoggerMessage.AutoLoggerMessage`, `Microsoft.Extensions.Logging.AutoLoggerMessage.LoggerInterceptors`, and `System.Runtime.CompilerServices.InterceptsLocationAttribute`, matched by full name. The generator's namespaces are not configurable, its types only forward log calls to `ILogger`, and ArchUnitNET does not see the `[Microsoft.CodeAnalysis.Embedded]` attribute the generator puts on them, so the names are the narrowest available match.
- A project under `src/` (outside `src/tests/`) fits no known project kind (host, building block, module layer, Shared, Web, Windows layer), so a new project cannot escape the rules. The kind is derived from the folder path and the project name; the folders above a project must be the kebab-case of the name parts they stand for ([ADR-0021](0021-repository-layout.md)), so `server/modules/Devices/` or `server/modules/auditlog/` for `GameOver.AuditLog.*` fit no kind.
- A type implements `GameOver.BuildingBlocks.Domain.IFamilyRoot` outside `GameOver.Families.Domain` (`FamilyRootViolations`): only the Families module decides what defines a family.
- A class in a module `Domain` namespace (not `BuildingBlocks`) has a property named `Id` and does not derive from `GameOver.BuildingBlocks.Domain.Entity` (`EntityBaseViolations`): an entity key is always a `Guid` created in code, never a database identity or sequence value.
- Server code calls an EF Core API that lets the database generate a key or a default value (`ValueGeneratedOnAdd`, `UseIdentityColumn`, `UseIdentityAlwaysColumn`, `UseIdentityByDefaultColumn`, `UseSerialColumn`, `UseHiLo`, `UseSequence`, `HasDefaultValueSql`), matched by method name like `IgnoreQueryFilters` (`DatabaseGeneratedKeyViolations`). Generated migrations and snapshots are scanned too (a property with a constant default is mapped with `ValueGeneratedNever()` so that EF Core does not write `ValueGeneratedOnAdd` into them).
- A project or shared build file under `src/`, test projects included, references a `Polly` package or `Microsoft.Extensions.Http.Polly` directly or adds a global `Using` item for it (`DirectReferenceViolations`), or code outside the HTTP client folders names `Polly` (`PollyUsageViolations`). The folders and reasons are in [ADR-0025](0025-outbound-http-api-client.md), Package and licenses. The architecture test project is exempt from `PollyUsageViolations`, because its test cases contain planted violations.
- A Windows project other than `GameOver.Windows.Infrastructure` references `Microsoft.Extensions.Http.Resilience` directly (`ForbiddenPackages`, [ADR-0029](0029-windows-client-server-connection.md), decision 1).
- A type in a `.cs` file under `src/`, test projects included, breaks the member order of [csharp-style.md](../../../.agents/rules/csharp-style.md), Types and members (`MemberOrderViolations`), or such a file does not parse. Files under `Data/Migrations/` and files with an `<auto-generated>` header are exempt. `@code` blocks in `.razor` files are not checked, because the C# parser does not read Razor; they are checked in review. The rule parses the source with Roslyn (`Microsoft.CodeAnalysis.CSharp`, MIT, in the test project only), because compiled assemblies do not keep the source order and regular expressions do not find nested types and multiline declarations reliably (update of 2026-12-25, owner decision, E01-F01-S11).

That `AcrossFamilies` skips only the `FamilyScope` filter, by using the `IgnoreQueryFilters` overload that names it, is guaranteed by code review of the single `FamilyScope.AcrossFamilies` method, not by a rule.

Project references make most violations compile errors; the tests cover what references cannot express.

How the tests work:

- Reference rules read every `src/**/*.csproj` except the test projects under `src/tests/` as XML into a project graph and check it against an allowlist of direct references per project kind, plus forbidden packages. They run on Linux and Windows and cover the `net11.0-windows` projects.
- Code rules load the server assemblies with ArchUnitNET (Apache-2.0) and cover what references cannot show: layer dependencies on framework namespaces and other modules, `Api` to `Infrastructure` outside `Bootstrap`, `IgnoreQueryFilters` calls, and handler references.
- Modules, layers, and projects are discovered from the repository, so new ones are covered without editing the tests.
- Each rule has fixtures that break it on purpose and tests that the rule reports exactly those fixtures. A rule that finds nothing to check fails instead of passing silently, except the `Api` to `Infrastructure` rule, because real `Api` projects hold only `Bootstrap` types today; its fixtures prove it works.
- A rule that constrains several project kinds has a planted violation for each kind, and its real-graph test lists each kind as required.
- Architecture tests are not changed or weakened without a new or updated ADR. When one fails, the code is fixed.

## Alternatives

- **One project per module, layers as folders.** 8 server projects instead of 40. Rejected: layer boundaries would rely only on tests, and the owner wants module extraction to follow project boundaries.
- **One project per module plus a separate `Domain` project.** Compiler protects only the domain. Rejected for the same reason.
- **Ardalis template as is.** Rejected: conflicts with existing ADRs (see Context).
- **Exposing `IQueryable` from repositories** (the owner's earlier N-layer projects). Application would need EF Core for async execution and could call `IgnoreQueryFilters`, breaking family isolation. Unit tests over in-memory lists run LINQ to Objects and hide queries that PostgreSQL cannot translate.
- **Repository methods that take a query lambda** (`List(q => q.Where(...))`). Avoids EF in Application but leaves queries anonymous, hard to reuse, and awkward in signatures.
- **Own specification implementation.** No dependency and no `IgnoreQueryFilters` by construction, but more code to maintain. The owner chose the library; the restricted evaluator and the architecture test close the gap.
- **Separate query services per read model (CQRS-lite).** Superseded by `IReadRepository<T>` with projection specifications.
- **MediatR.** Excluded by license.
- **No mediator.** Direct handler calls are simpler, but domain events need a dispatcher anyway, and a pipeline keeps logging and commit logic in one place.

## Consequences

- About 40 server projects plus 5 building blocks, a host, about 17 test projects. Solution folders and filters keep them navigable.
- Each new use case touches up to three projects of one module (Domain, Application, Api), plus Infrastructure when the data model changes.
- Unit tests cover domain logic, handler branching, and the conditions of specifications (`IsSatisfiedBy`). Tests do not verify EF Core's query translation. Handlers that query data are verified by integration tests against PostgreSQL, never by mocks backed by lists.
- Changes to existing documents:
  - [ADR-0001](0001-modular-monolith.md) and [overview.md](../overview.md) section 6.1: modules communicate through `Contracts` interfaces and integration events (not domain events, which stay inside a module); link here.
  - [ADR-0013](0013-expected-errors-as-unions.md) and [csharp-style.md](../../../.agents/rules/csharp-style.md): shared errors move to `BuildingBlocks.Domain` and implement `IError`; visibility rule refined.
  - [backend.md](../../../.agents/rules/backend.md): replace "one project per module" with the five-layer structure.
  - E01-F01-S02 (projects, building blocks, two test projects per module), S03 (Windows client layers, see Windows client), S04 (rules from the Enforcement section).
  - [deployment.md](../deployment.md) scaling path and E11-F01: integration events instead of domain events.
  - [project-context.md](../../../.agents/project-context.md): one line on module structure.
- Third-party .NET 11 support (verified 2026-11-30 from NuGet metadata): Ardalis.Specification and Ardalis.Specification.EntityFrameworkCore 10.0.0 ship `net11.0` builds (MIT). Mediator.Abstractions 3.0.2 (MIT, license file) ships up to `net10.0` and works from `net11.0` (confirmed in E01-F01-S02).

## Open points resolved in E01-F01-S02

- **Internal handlers across assemblies: not possible.** With `internal sealed class PingHandler` in `GameOver.Devices.Application`, the host's generated `Mediator.g.cs` fails with CS0122 (`'PingHandler' is inaccessible due to its protection level`). Handlers are `public sealed`; `InternalsVisibleTo` is reserved for test projects (unit tests; since E02-F01-S01 also integration tests, so that types such as `ParentUser` are not made `public` only for tests). E01-F01-S04 adds the rule that handlers are not referenced outside their module.
- **Error detection in the transaction behavior: works.** `response is IUnion { Value: IError }` detects the error case of any C# 15 union generically ([union types](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/union)); covered by `TransactionBehaviorTests` and `MediatorPipelineTests`.
- **Mediator.Abstractions 3.0.2 on `net11.0`: works.** Build and the `PingCommand` pipeline test pass on Windows and Linux.
- **Domain events through a Mediator wrapper: not possible.** The owner chose a generic `DomainEventNotification<TEvent> : INotification` to keep `Domain` free of Mediator. Mediator does not support generic notifications ([README, section 6](https://github.com/martinothamar/Mediator#6-differences-from-mediatr)): handlers for the closed wrapper are not registered, and scanning the open wrapper produces uncompilable generated code. The owner chose an own dispatcher instead (`IDomainEventHandler<TEvent>`, `DomainEventDispatcher`), covered by `UnitOfWorkTests`.

## Open points resolved in E01-F01-S04

- **ArchUnitNET 0.13.5 reads the .NET 11 server assemblies, including C# 15 unions: works.** Calls to methods of libraries that are not loaded (EF Core, Ardalis.Specification) are visible as method-call dependencies, so `IgnoreQueryFilters` calls are found by method name without loading those libraries.
- **Generated Mediator code in the host: exempt by attribute.** The generator emits the handler registration into namespace `Microsoft.Extensions.DependencyInjection`, not only `Mediator`, so the handler rule exempts host-assembly types (and their nested types) marked `[GeneratedCode("Mediator.SourceGenerator", ...)]` instead of a namespace.
- **Cross-family jobs: the `IgnoreQueryFilters` ban had no exemption yet.** E03-F01-S02 added the narrow named exemption (`FamilyScope.AcrossFamilies`) and its fixtures (see Family isolation).

## Open points resolved in E02-F01-S01

- **Identity port pattern.** `ParentUser : IdentityUser<Guid>` stays in `Identity.Infrastructure`. `Identity.Application` defines the port `IParentAccounts`, and `Infrastructure` implements it over `UserManager` and `IPasswordHasher`. The password rules are a pure `PasswordPolicy` in `Application`; an `IPasswordValidator<ParentUser>` in `Infrastructure` adapts it to Identity, so every Identity flow applies the same rules. Removed on 2026-12-11 with the built-in registration (ADR-0024): `Parent` is now a domain aggregate behind `IRepository<Parent>`.
- **Identity writes go through the unit of work.** The user store (`UnitOfWorkUserStore`) sets `AutoSaveChanges = false`, so every `UserManager` write, not only user creation, is committed by the module's `IUnitOfWork`. Code that writes through `UserManager` outside a command, or in a command that returns an error, calls `SaveChanges` itself. Obsolete since 2026-12-11, when the user store was removed.
- **Edge validation: built-in minimal API validation.** The validation endpoint filter is the framework's, added by `AddValidation()`; `BuildingBlocks.Api` has no validation filter of its own. The source generator creates metadata only for the assembly where `AddValidation()` is called ([validation across assemblies](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/validation#register-validation-across-assemblies)), so each module `Api` calls it in its own bootstrap; a call in the host alone left invalid requests unvalidated. `[ValidatableType]` on the request record in `GameOver.Shared.Contracts` failed the build with ASP0038, because that project has no `AddValidation()` call ([ASP0038](https://learn.microsoft.com/en-us/aspnet/core/diagnostics/asp0038)). The host calls `AddProblemDetails()`, so the `400` is sent as `application/problem+json`.

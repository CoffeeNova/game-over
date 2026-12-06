---
paths: "src/Server/**, tests/Server/**, src/Shared/**"
---

# Backend rules

- .NET 11, nullable enabled, warnings as errors.
- Module structure per [ADR-0014](../../docs/architecture/decisions/0014-clean-architecture-modules.md): projects `GameOver.<Module>.Domain`, `.Application`, `.Infrastructure`, `.Api`, `.Contracts` under `src/Server/Modules/<Module>/`; create only the layers the module needs. Domain: no EF, ASP.NET, or Ardalis.Specification. Application: no EF, Npgsql, or ASP.NET. Other modules reference only `.Contracts`.
- Shared code goes into `GameOver.BuildingBlocks.<Layer>` (Domain, Contracts, Application, Infrastructure, Api): technical code only, no domain concepts; added when a second module needs it. A module layer references only building blocks of the same or a more inner layer.
- Visibility: types used by another layer of the same module are `public`; Mediator handlers are `public sealed` (the host's generated mediator cannot reach `internal` ones) and never referenced outside their module; everything else is `internal`.
- Application folders are vertical slices (`Pairing/PairDevice/`): command or query, handler, union result, specifications, models.
- Mediator (`Mediator.Abstractions` + `Mediator.SourceGenerator`, never MediatR) for commands, queries, and integration events inside a module. `Mediator.SourceGenerator` only in the host. Calls to another module go through its `Contracts` interface, never `Send`.
- Data access: `IRepository<T>` / `IReadRepository<T>` over aggregate roots plus `IUnitOfWork`. A new query is a new Ardalis specification class, never a new repository method. Repositories never save. Never call `IgnoreQueryFilters`.
- Domain events stay inside the module and are handled by `IDomainEventHandler<TEvent>` (not Mediator), registered in Bootstrap with `services.AddDomainEventHandler<TEvent, THandler>()`; other modules get integration events from `.Contracts`. Business reactions are event handlers, never EF interceptors.
- A flow writing into several modules is not atomic: design call order, idempotent retries, and compensation in its story.
- Each module owns one PostgreSQL schema and its own `DbContext`. No cross-schema queries, no foreign keys across modules (reference by ID).
- Database identifiers are snake_case through the central `UseSnakeCaseNamingConvention()` call plus `SnakeCaseModelCustomizer` (rewrites explicit names such as Identity's) in `AddModuleDbContext` ([ADR-0020](../../docs/architecture/decisions/0020-snake-case-database-naming.md)). Never configure the naming convention per module. A module may choose its own snake_case names with `ToTable`, `HasColumnName`, or `HasDatabaseName` (Identity maps its tables to `users`, `user_claims`, ... without the `AspNet` prefix), but never a name with upper-case letters. Raw SQL uses the snake_case names without quotes.
- Family scope: every family-owned entity has `FamilyId`; apply EF Core global query filters and authorization handlers. Add a cross-family access test for every new endpoint.
- Devices authenticate as devices; a device token may only touch its own family and its own device accounts.
- Endpoints: minimal APIs under `/api/v1`, DTOs from `src/Shared/Contracts`. Validate input at the edge with built-in minimal API validation (DataAnnotations on request records). Each module that maps endpoints calls `services.AddValidation()` in its own `Api` bootstrap: the host's call does not cover them ([validation across assemblies](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/validation#register-validation-across-assemblies)).
- API contract ([ADR-0017](../../docs/architecture/decisions/0017-independent-web-panel.md)): a host build regenerates `src/Server/Host/openapi/gameover-api-v1.json`; commit it with every endpoint change. Within `/api/v1` only additive changes (new endpoints, optional request fields, response fields). Never call `MapOpenApi`: the document is not served at runtime. Add or update the matching request in `bruno/` in the same change ([API requests](../../docs/operations/api-requests.md)).
- SignalR messages are nudges only. Never send state that is not also available through REST.
- Background jobs must be idempotent and safe with several API instances (database-based locking).
- Configuration only through options bound from environment variables; in `Development` the host also reads .NET User Secrets ([ADR-0019](../../docs/architecture/decisions/0019-local-development-configuration.md)). No local file state. Every new non-secret setting goes into each profile in `src/Server/Host/GameOver.Host/Properties/launchSettings.json` whose command reads it (with its default or local value) and into the settings table in [local development](../../docs/operations/local-development.md); secrets go to User Secrets, never into `launchSettings.json`.
- Time: inject `TimeProvider`; never call `DateTime.Now`. Store UTC.
- Migrations: EF Core, one per change, reviewed; run by the migration job, not at API startup.
- Migrations keep the previous release working (expand/contract, [ADR-0002](../../docs/architecture/decisions/0002-postgresql.md)): the old API runs while they apply, and rollback only restores the previous image. New columns are nullable or have a default; rename or retype by adding the new shape first; drop a column or table only in a later release, once no deployed code reads it. No logic in migrations (no triggers or functions).
- Logging: structured, no personal data (emails, names). Use IDs.
- Tests: NUnit, Shouldly, NSubstitute, AutoFixture (details in `csharp-style.md`); Testcontainers for PostgreSQL in integration tests.
- Do not change or weaken the architecture tests in `tests/GameOver.ArchitectureTests/` without a new or updated ADR ([ADR-0014](../../docs/architecture/decisions/0014-clean-architecture-modules.md) Enforcement). When one fails, fix the code.

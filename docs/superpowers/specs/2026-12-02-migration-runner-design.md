# Migration runner (E01-F03-S02) design

## Intent

The API binary applies the database migrations of all modules through an explicit `migrate` command and never at startup ([backend.md](../../../.agents/rules/backend.md), [ADR-0002](../../architecture/decisions/0002-postgresql.md)). The deploy pipeline (E01-F06) later runs the same image with `migrate` as a one-shot job before the API starts; developers run it with `dotnet run` before starting the API.

## Goals

- `dotnet run --project src/Server/Host/GameOver.Host -- migrate` (and `dotnet GameOver.Host.dll migrate` in an image) applies pending migrations of every module with a database, then exits with code 0. A second run applies nothing.
- A failure (database unreachable, missing configuration, failing migration) exits with a non-zero code.
- Starting the API without `migrate` never applies migrations (integration test).
- Migration tooling works: `dotnet-ef` is a pinned local tool, and each module with persistence has an `Initial` migration.

## Non-goals

- Compose one-shot `migrate` service (owner decision: option 1). Moved to E01-F04-S05, when the API image exists; the API is not in dev compose (E01-F03-S01).
- Seed data (E01-F03-S03), production deployment (E01-F06).
- Any table. `Initial` migrations create only the module schema and its history table.

## Approaches

Compose criterion:

| Option | Trade-off | Outcome |
|---|---|---|
| 1. Dev runs `migrate` with `dotnet run`; compose service moves to E01-F04-S05 | Keeps the E01-F03-S01 decision, no throwaway work; compose wiring unproven until the image exists | Chosen |
| 2. Compose service in an SDK container with mounted source | Works now; slow, Windows `obj` folders break the Linux build | Rejected |
| 3. Write the API Dockerfile now | Proves the production shape; takes E01-F04-S05 scope | Rejected |

Migrations now:

| Option | Trade-off | Outcome |
|---|---|---|
| 1. Empty `Initial` migration per module, `dotnet-ef` tool, Design package | Real wiring tested end to end; E02 starts with working tooling; seven small generated files | Chosen |
| 2. Runner only, fake migrator and test-only context in tests | Less code now; real module wiring unproven, tooling left to E02 | Rejected |

Runner mechanism:

| Option | Trade-off | Outcome |
|---|---|---|
| 1. `IModuleMigrator` registered by `AddModuleDbContext<TContext>` | One registration point covers new modules; no reflection; `DbContext`s stay `internal` | Chosen |
| 2. Host calls each module `DbContext` | Needs `public` `DbContext`s and host knowledge of module internals | Rejected |
| 3. EF migration bundles | Separate executables per context; not a verb on the API binary | Rejected |

## Design

- `BuildingBlocks.Infrastructure/Persistence`: `public interface IModuleMigrator` (`Schema`, `Migrate(CancellationToken)`) and `ModuleMigrator<TContext>`, which calls `Database.MigrateAsync`. `AddModuleDbContext<TContext>` registers it as scoped `IModuleMigrator`.
- Host: `Program.cs` builds the application as today. When `args` is exactly `["migrate"]`, it resolves all `IModuleMigrator` in a scope, runs them in registration order, logs each by schema (structured, no personal data), and returns without starting the web server. Any other arguments start the API as today. Configuration stays environment-only; the verb is not a configuration source.
- Migrations: `dotnet-ef` pinned in `.config/dotnet-tools.json`; `Microsoft.EntityFrameworkCore.Design` in the host with `PrivateAssets=all`. One `Initial` migration per module in `<Module>.Infrastructure/Persistence/Migrations`, created with the host as startup project.
- Docs: `docs/operations/local-development.md` gets "apply migrations" (before "Run the API", bash and PowerShell) and "add a migration". E01-F03-S02 acceptance criteria are amended (compose criterion moved); E01-F04-S05 gets the compose `migrate` one-shot criterion. ADR-0014 Persistence lists the migrator.

## Migration lifecycle and compatibility (owner decision)

A schema change ships as a migration in the same pull request as the code. Locally the developer runs `migrate` before the API. On deploy (E01-F06) a one-shot container from the new image runs `migrate` while the previous API keeps serving; a failure stops the deploy, success restarts the API on the new image. Rollback switches back to the previous image tag without down migrations, so migrations are backward compatible with the previous release (expand/contract). Recorded in [ADR-0002](../../architecture/decisions/0002-postgresql.md), [backend.md](../../../.agents/rules/backend.md), [deployment.md](../../architecture/deployment.md) section 3, and the E01-F06 feature row.

## Architecture check

Checked against ADR-0001, ADR-0002, ADR-0014, backend.md, deployment.md, and security-and-privacy.md:

- Migrations outside API startup, as a one-shot job (ADR-0002, backend.md, deployment.md invariants): met.
- Environment-only configuration: `migrate` uses the same builder; the verb is not a configuration source.
- One schema and history table per module, no cross-module access (ADR-0001, ADR-0014): each migrator touches only its own `DbContext`; history tables are already per schema, which keeps module extraction possible.
- Layering and visibility (ADR-0014): migrations in `Infrastructure`, `DbContext`s stay `internal`, the migrator is technical code in `BuildingBlocks.Infrastructure` used by seven modules; the host may reference it and any package (architecture tests allow outer layers any package).
- Scaling stage 2 (several API instances, Container Apps or Kubernetes): `migrate` maps to a job; no startup race.
- No domain logic in the database: rule added to backend.md (no triggers or functions in migrations).
- Conflict found and resolved: ADR-0002 said "old data never needs dual-format reading code", while rollback without down migrations needs backward-compatible schemas. ADR-0002 now states expand/contract and the accepted rollback limitation.

Risks for the builder to check, not conflicts:

- `Microsoft.EntityFrameworkCore.Design` may put Roslyn and design-time assemblies into the host publish output, against "minimal runtime images" (deploy.md). Check the publish output; keep the package out of it if possible, otherwise record the size in the story notes.
- Generated migration files must pass CSharpier, the analyzers, and the inspection gate (they carry an `<auto-generated>` header).
- Least privilege: `migrate` and the API can use different connection strings because both come from the environment, so a DDL-capable role for the job only is possible later (E01-F05 or E01-F06). Not in this story.

## Verification

Integration tests in `GameOver.Host.IntegrationTests`, each against its own fresh database in the shared PostgreSQL container:

- `migrate` creates every module schema and its history table with the `Initial` row.
- A second `migrate` adds no history rows.
- Starting the API and calling `/health/live` leaves the database without module schemas and history tables.
- The verb is exercised end to end: the built host started as a process with `migrate` exits 0 and migrates; with an unreachable database it exits non-zero.
- Every module with persistence registers exactly one migrator with a distinct schema.

## Calls made by the agent

- Modules migrate one after another, not in parallel: no cross-module dependencies, and sequential logs are easier to read.
- Exit codes: 0 on success, non-zero on any exception (default unhandled-exception behavior is acceptable if it gives a non-zero code and logs the error).

## Decided during implementation

- EF Core 11 names migration classes `_<timestamp>_<Name>`; CA1707 failed the build. Owner chose to mark `src/Server/Modules/**/Persistence/Migrations/*.cs` as `generated_code = true` in `.editorconfig`.
- An unknown first argument (not starting with `-`) exits with code 2, so a mistyped command never starts the API.
- `IStartupValidator` is obsolete in .NET 11; `migrate` calls `IAsyncStartupValidator.ValidateAsync`.

## Left to the builder

- Whether EF Core 11 needs any handling for concurrent `migrate` runs or model-change warnings on empty models; check at runtime and record findings in the story notes.
- How the process test locates and runs the built host.

# Migration runner (E01-F03-S02) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The API binary applies the migrations of all modules with `migrate` and exits; a normal start never migrates.

**Architecture:** `AddModuleDbContext<TContext>` in `BuildingBlocks.Infrastructure` also registers an `IModuleMigrator` per module. `Program.cs` dispatches on the first argument: `migrate` runs every migrator in a scope and returns; no argument (or only `--option` arguments) starts the API as today; any other first argument exits with code 2. Each module gets an empty `Initial` migration created with `dotnet-ef`.

**Tech Stack:** .NET 11, EF Core 11.0.0 with Npgsql, `dotnet-ef` 11.0.0 (local tool), `Microsoft.EntityFrameworkCore.Design` 11.0.0, NUnit, Shouldly, Testcontainers PostgreSQL.

**Spec:** [docs/superpowers/specs/2026-12-02-migration-runner-design.md](../specs/2026-12-02-migration-runner-design.md)

## Global Constraints

- Read `.agents/rules/csharp.md`, `csharp-style.md`, `backend.md`, and `.editorconfig` before writing C#. 4-space indent in `.cs`, 2 in `.csproj`/`.props`/`.json`.
- Configuration only from environment variables; the `migrate` verb is not a configuration source.
- `DbContext`s stay `internal`. Implementations `internal`; `IModuleMigrator` is `public` (the host uses it).
- No `Async` suffix; `CancellationToken cancellationToken` last and passed on. Structured logs, no personal data.
- Module schemas: `identity`, `families`, `devices`, `policies`, `usage`, `security`, `notifications`. Realtime has no database.
- Migrations live in `<Module>.Infrastructure/Persistence/Migrations`, named `Initial`.
- Do not change architecture tests. Do not commit (owner rule); no commit steps below.
- Test names `Method_Outcome_WhenCondition`, `// Arrange`, `// Act`, `// Assert` sections.
- Docker engine reachable for Testcontainers (`DOCKER_HOST` per `docs/operations/local-development.md`).

## Review Focus

- `migrate` without `Database__ConnectionString`: the host never starts, so `ValidateOnStart` does not fire by itself; expect the same clear message and a non-zero exit. Test in Task 3.
- A mistyped verb (`migrat`) in a deploy job must not silently start the web server and hang; expect exit code 2. Test in Task 3.
- Database unreachable: expect a non-zero exit within seconds, not a hang. Test in Task 3.
- Running `migrate` again after the API has run applies nothing and fails nothing. Test in Task 3.
- `WebApplicationFactory` and `dotnet ef` call `Program` with `--key=value` arguments; they must keep starting the host normally. Covered by existing host tests and the `dotnet ef migrations list` check in Task 3.

---

### Task 1: Module migrator building block

**Files:**
- Create: `src/Server/BuildingBlocks/GameOver.BuildingBlocks.Infrastructure/Persistence/IModuleMigrator.cs`
- Create: `src/Server/BuildingBlocks/GameOver.BuildingBlocks.Infrastructure/Persistence/ModuleMigrator.cs`
- Modify: `src/Server/BuildingBlocks/GameOver.BuildingBlocks.Infrastructure/Bootstrap/BuildingBlocksInfrastructureBootstrap.cs` (`AddModuleDbContext`)
- Test: `tests/Server/Host/GameOver.Host.IntegrationTests/ModuleRegistrationTests.cs`

**Interfaces:**
- Produces: `public interface IModuleMigrator { string Schema { get; } Task Migrate(CancellationToken cancellationToken); }` in namespace `GameOver.BuildingBlocks.Infrastructure.Persistence`. Registered scoped, one per `AddModuleDbContext` call, in registration order.

- [ ] **Step 1: Write the failing test** in `ModuleRegistrationTests`:

```csharp
[Test]
public async Task ModuleMigrators_CoverEveryModuleWithPersistence_WhenHostIsBuilt()
{
    // Arrange
    await using var factory = new GameOverFactory(PostgresFixture.ConnectionString);
    await using var scope = factory.Services.CreateAsyncScope();

    // Act
    var schemas = scope.ServiceProvider.GetServices<IModuleMigrator>().Select(migrator => migrator.Schema).ToList();

    // Assert
    schemas.ShouldBe(
        ["identity", "families", "devices", "policies", "usage", "security", "notifications"],
        ignoreOrder: true
    );
}
```

- [ ] **Step 2: Run it and see it fail**

Run: `dotnet test --project tests/Server/Host/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj`
Expected: build error, `IModuleMigrator` not found.

- [ ] **Step 3: Implement**
  - `IModuleMigrator` as in Interfaces, with an XML summary.
  - `internal sealed class ModuleMigrator<TContext> : IModuleMigrator where TContext : DbContext`, constructor `(TContext context, string schema)`, `Migrate` calls `_context.Database.MigrateAsync(cancellationToken)`.
  - In `AddModuleDbContext<TContext>(schema, moduleKey)` add `services.AddScoped<IModuleMigrator>(serviceProvider => new ModuleMigrator<TContext>(serviceProvider.GetRequiredService<TContext>(), schema));` and extend the XML summary.

- [ ] **Step 4: Run the test project and see everything pass**

Run: same command as Step 2. Expected: all tests pass.

---

### Task 2: EF tooling and Initial migrations

**Files:**
- Modify: `.config/dotnet-tools.json` (add `dotnet-ef` `11.0.0`, command `dotnet-ef`, `rollForward: false`)
- Modify: `Directory.Packages.props` (`<PackageVersion Include="Microsoft.EntityFrameworkCore.Design" Version="11.0.0" />` next to the other EF entries)
- Modify: `src/Server/Host/GameOver.Host/GameOver.Host.csproj` (`<PackageReference Include="Microsoft.EntityFrameworkCore.Design" PrivateAssets="all" />`)
- Create: `src/Server/Modules/<Module>/GameOver.<Module>.Infrastructure/Persistence/Migrations/*_Initial.cs`, `*_Initial.Designer.cs`, `<Module>DbContextModelSnapshot.cs` for the seven modules

**Interfaces:**
- Produces: one migration with ID ending `_Initial` per module schema (Task 3 asserts on it).

- [ ] **Step 1: Check licenses before adding.** `dotnet-ef` and `Microsoft.EntityFrameworkCore.Design` are MIT (efcore repository). Check the license of every new transitive package of the Design package on nuget.org against ADR-0011; stop and report if one is not on the allowlist.

- [ ] **Step 2: Add the tool and package**, then `dotnet tool restore` and `dotnet build server.slnf`. Expected: build succeeds.

- [ ] **Step 3: Generate the migrations.** With `Database__ConnectionString="Host=localhost;Port=5432;Username=postgres;Database=gameover"` set (no connection is made), for each module:

```
dotnet ef migrations add Initial --project src/Server/Modules/Devices/GameOver.Devices.Infrastructure --startup-project src/Server/Host/GameOver.Host --context DevicesDbContext --output-dir Persistence/Migrations
```

Expected: three files per module, namespace `GameOver.<Module>.Infrastructure.Persistence.Migrations`. If `Up` is empty (no `EnsureSchema`), keep it as generated; Task 3 tests prove the schema and history table appear.

- [ ] **Step 4: Check the publish output** (spec risk "minimal runtime images"):

Run: `dotnet publish src/Server/Host/GameOver.Host -c Release -o <scratchpad>/publish`, then list `Microsoft.CodeAnalysis*.dll`, `Microsoft.EntityFrameworkCore.Design.dll`, `Humanizer*.dll`, `Mono.TextTemplating*.dll` in it.
Expected: none present. If present, try `Publish="false"` metadata on the package reference (keep `PrivateAssets="all"`) and re-check; confirm `dotnet ef migrations list` still works. If they cannot be excluded, record the total size in the story notes.

- [ ] **Step 5: Format and build check**

Run: `dotnet csharpier check .` and `dotnet build server.slnf`. Expected: no changes needed, no warnings. If CSharpier or analyzers flag the generated files, run `dotnet csharpier format` on them (generated code may be reformatted) and report any analyzer rule that fires.

---

### Task 3: `migrate` command

**Files:**
- Create: `src/Server/Host/GameOver.Host/Migrations/MigrateCommand.cs`
- Modify: `src/Server/Host/GameOver.Host/Program.cs`
- Create: `tests/Server/Host/GameOver.Host.IntegrationTests/Migrations/HostProcess.cs`
- Create: `tests/Server/Host/GameOver.Host.IntegrationTests/Migrations/DatabaseInspector.cs`
- Create: `tests/Server/Host/GameOver.Host.IntegrationTests/Migrations/MigrateCommandTests.cs`
- Create: `tests/Server/Host/GameOver.Host.IntegrationTests/Migrations/StartupMigrationTests.cs`

**Interfaces:**
- Consumes: `IModuleMigrator` (Task 1), the `Initial` migrations (Task 2).
- Produces (host, `GameOver.Host.Migrations`): `internal static class MigrateCommand` with `public const string Name = "migrate";` and an `extension(IServiceProvider services)` member `public async Task MigrateModules(CancellationToken cancellationToken)`.
- Produces (tests, `GameOver.Host.IntegrationTests.Migrations`):
  - `internal static class HostProcess { public static Task<HostProcessResult> Run(string[] args, string? connectionString, CancellationToken cancellationToken); }`, `internal sealed record HostProcessResult(int ExitCode, string Output);`
  - `internal static class DatabaseInspector { public static Task<string> CreateDatabase(CancellationToken cancellationToken); public static Task<IReadOnlyList<string>> MigrationIds(string connectionString, string schema, CancellationToken cancellationToken); public static Task<bool> SchemaExists(string connectionString, string schema, CancellationToken cancellationToken); }`
  - `ModuleSchemas` list of the seven schema names, shared by both test classes (a `static` member of `DatabaseInspector`).

- [ ] **Step 1: Write the test helpers**
  - `DatabaseInspector.CreateDatabase`: connects with `PostgresFixture.ConnectionString`, runs `CREATE DATABASE "test_<guid N>"`, returns the connection string with that database (`NpgsqlConnectionStringBuilder`).
  - `MigrationIds`: returns `[]` when `to_regclass('"<schema>"."__EFMigrationsHistory"')` is null, otherwise `"MigrationId"` ordered. Schema names come only from `ModuleSchemas`, never from input.
  - `SchemaExists`: `information_schema.schemata`.
  - `HostProcess.Run`: starts `DOTNET_HOST_PATH` (fallback `dotnet`) with `exec <AppContext.BaseDirectory>/GameOver.Host.dll` plus `args`; removes `Database__ConnectionString` from the child environment, then sets it when `connectionString` is not null; captures stdout and stderr into `Output`; kills the process tree and fails the test after 60 seconds.

- [ ] **Step 2: Write the failing tests** in `MigrateCommandTests` (`[NonParallelizable]` not needed; each test uses its own database):

```csharp
Migrate_CreatesEveryModuleHistory_WhenDatabaseIsEmpty
    // exit 0; for each schema: MigrationIds has exactly one id, ending with "_Initial"
Migrate_AppliesNothing_WhenRunTwice
    // two runs, both exit 0; MigrationIds per schema unchanged after the second run
Migrate_ExitsWithNonZero_WhenDatabaseIsUnreachable
    // connection string "Host=127.0.0.1;Port=1;Timeout=2;Username=x;Password=x;Database=x"; ExitCode != 0
Migrate_ExitsWithNonZero_WhenConnectionStringIsMissing
    // connectionString null; ExitCode != 0; Output contains "Database__ConnectionString"
Run_ExitsWithCode2_WhenCommandIsUnknown
    // args ["migrat"], connection string of a fresh database; ExitCode == 2; Output contains "migrat";
    // no module schema exists afterwards
```

And in `StartupMigrationTests`:

```csharp
Startup_DoesNotApplyMigrations_WhenApiStarts
    // fresh database; GameOverFactory(connectionString); GET /health/ready returns 200;
    // SchemaExists is false for every module schema
```

- [ ] **Step 3: Run them and see them fail**

Run: `dotnet test --project tests/Server/Host/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj`
Expected: the `MigrateCommandTests` fail (the host starts the web server and is killed at the timeout, or the build fails on missing types); `Startup_DoesNotApplyMigrations_WhenApiStarts` passes already (it guards against regression).

- [ ] **Step 4: Implement `MigrateModules`**: resolve `IStartupValidator` (`Microsoft.Extensions.Options`) and call `Validate()` so missing configuration fails with the existing message; create an async scope; for each `IModuleMigrator` log `Applying migrations for {Schema}`, await `Migrate`, log `Applied migrations for {Schema}`. Logger from `ILoggerFactory`, category `GameOver.Host.Migrations`.

- [ ] **Step 5: Implement the dispatch in `Program.cs`**

```csharp
if (args is [var command, ..] && !command.StartsWith('-') && command != MigrateCommand.Name)
{
    await Console.Error.WriteLineAsync($"Unknown command '{command}'. Supported command: {MigrateCommand.Name}.");
    return 2;
}

var builder = WebApplication.CreateBuilder(args).UseEnvironmentConfigurationOnly();
builder.Services.AddGameOverHost(builder.Configuration);
var app = builder.Build();

if (args is [MigrateCommand.Name, ..])
{
    await app.Services.MigrateModules(CancellationToken.None);
    return 0;
}

app.MapGameOverEndpoints();
await app.RunAsync();
return 0;
```

An exception from `MigrateModules` stays unhandled, which gives a non-zero exit code and prints it to stderr (spec "Calls made by the agent").

- [ ] **Step 6: Run the tests and see them pass**

Run: same as Step 3. Expected: all pass, including the existing `HealthTests`, `ConfigurationTests`, `MediatorPipelineTests`.

- [ ] **Step 7: Check design-time tooling still works**

Run (with `Database__ConnectionString` set as in Task 2): `dotnet ef migrations list --project src/Server/Modules/Devices/GameOver.Devices.Infrastructure --startup-project src/Server/Host/GameOver.Host --context DevicesDbContext --no-connect`
Expected: lists `..._Initial`. If `--no-connect` is not supported, start the dev compose stack and run without it.

- [ ] **Step 8: Runtime findings for the story notes.** Run two `migrate` processes at the same time against one fresh database (scratch script, not a test) and note what happens (both exit 0, or one fails). Note whether EF logged a pending-model-changes warning. Do not add handling unless something fails; report failures to the owner.

---

### Task 4: Documentation and backlog

**Files:**
- Modify: `docs/operations/local-development.md`
- Modify: `AGENTS.md` (line "Restore local tools (CSharpier, InspectCode) once per clone" adds `dotnet-ef`)
- Modify: `docs/architecture/decisions/0014-clean-architecture-modules.md`
- Modify: `docs/backlog/epics/E01-platform.md`

- [ ] **Step 1: `local-development.md`**
  - New section "Apply migrations" between "Dev environment" and "Run the API": bash and PowerShell blocks setting `Database__ConnectionString` (same value as "Run the API") and running `dotnet run --project src/Server/Host/GameOver.Host -- migrate`. One sentence: run it after starting the stack for the first time and after pulling changes that add migrations; the API never migrates on its own.
  - New section "Add a migration" after "Run the API": the `dotnet ef migrations add <Name> --project src/Server/Modules/<Module>/GameOver.<Module>.Infrastructure --startup-project src/Server/Host/GameOver.Host --context <Module>DbContext --output-dir Persistence/Migrations` command, note that `Database__ConnectionString` must be set, and a link to the expand/contract rule in `.agents/rules/backend.md`.

- [ ] **Step 2: ADR-0014.** In the building blocks table, `GameOver.BuildingBlocks.Infrastructure` contents add "module migrator (`IModuleMigrator`)". In Persistence add: "`AddModuleDbContext` also registers the module's `IModuleMigrator`; the host's `migrate` command runs all of them, and the API never migrates at startup (E01-F03-S02)."

- [ ] **Step 3: Backlog.**
  - E01-F03-S02: Status `Done`. Replace the compose criterion with "Developers apply migrations with the documented `migrate` command ([Local development](../../operations/local-development.md)); the compose one-shot service moved to E01-F04-S05 (owner decision)." Add Notes: link to the spec; empty `Initial` migration per module; `dotnet-ef` local tool; expand/contract rule recorded in ADR-0002; unknown first argument exits with code 2; publish-output finding (Task 2 Step 4); runtime findings (Task 3 Step 8); what was verified where.
  - E01-F04-S05: add criterion "Dev compose runs the API image with `migrate` as a one-shot service before an API service would start (moved from E01-F03-S02)."

---

### Task 5: Final verification

- [ ] **Step 1:** `dotnet csharpier check .` Expected: no files need formatting.
- [ ] **Step 2:** `dotnet build server.slnf` and `dotnet test --solution server.slnf`. Expected: no warnings, all tests pass.
- [ ] **Step 3:** `dotnet test --project tests/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: pass, unchanged.
- [ ] **Step 4:** `dotnet test --project tests/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings or errors.
- [ ] **Step 5: Manual dev run** following the updated `local-development.md` exactly (PowerShell): `docker compose ... down -v`, `up -d --wait`, `migrate` (exit 0, seven schemas), `migrate` again (exit 0, nothing applied), run the API, `/health/ready` 200. Record the outcome in the story notes.

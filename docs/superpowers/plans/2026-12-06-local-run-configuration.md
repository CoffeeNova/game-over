# Local Run Configuration Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A new developer runs or debugs `GameOver.Host` from Rider, Visual Studio, or `dotnet run` without setting environment variables, and supplies local secrets through .NET User Secrets.

**Architecture:** Committed `Properties/launchSettings.json` sets non-secret environment variables for local launches. The host adds the user secrets configuration source only in `Development`, before the environment variable sources. Integration tests run the host in a non-`Development` environment so a developer's secrets never leak into them.

**Tech Stack:** .NET 11, ASP.NET Core minimal hosting, `Microsoft.Extensions.Configuration.UserSecrets` (shared framework), NUnit, Shouldly, `WebApplicationFactory`, Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-06-local-run-configuration-design.md`

## Global Constraints

- Read `.agents/rules/csharp.md`, `csharp-style.md`, `backend.md` before editing `.cs` files; follow `.editorconfig`.
- No secret value in any committed file.
- User secrets source only when `IHostEnvironment.IsDevelopment()`; environment variables keep precedence over user secrets.
- No new NuGet package (the provider ships in the ASP.NET Core shared framework).
- Dev values: URL `http://localhost:5080`, connection string `Host=localhost;Port=5432;Username=postgres;Database=gameover`, environment `Development`.
- `UserSecretsId`: `gameover-host`.
- Do not commit (owner policy).
- Markdown: no em-dashes, no hard wraps.

## Review Focus

- Integration tests on a machine with a filled `secrets.json`: must not see those values. Pinned by `Host_RunsOutsideDevelopment_ByDefault` (Task 1).
- An environment variable and a user secret with the same key: the environment variable wins. Pinned by `Configuration_OrdersUserSecretsBeforeEnvironmentVariables` (Task 1).
- `secrets.json` absent (fresh clone): host still starts. Covered by `optional: true` and by the Development test running on CI, where no file exists (Task 1).
- Build-time OpenAPI generation with `ASPNETCORE_ENVIRONMENT=Development` in the developer's shell: still succeeds, because the source is optional (Task 4 build check).
- Production container: no user secrets source. Pinned by `Configuration_ExcludesUserSecrets_WhenEnvironmentIsProduction` (Task 1).

---

### Task 1: User secrets in Development

**Files:**
- Modify: `src/Server/Host/GameOver.Host/GameOver.Host.csproj` (add `<UserSecretsId>gameover-host</UserSecretsId>` to the first `PropertyGroup`)
- Modify: `src/Server/Host/GameOver.Host/Bootstrap/HostBootstrap.cs:25-35`
- Modify: `src/Server/Host/GameOver.Host/Program.cs:13`
- Modify: `tests/Server/Host/GameOver.Host.IntegrationTests/GameOverFactory.cs`
- Create: `tests/Server/Host/GameOver.Host.IntegrationTests/UserSecretsTests.cs`

**Interfaces:**
- Produces: `WebApplicationBuilder.UseConfigurationSources()` (rename of `UseEnvironmentConfigurationOnly`), extension in `HostBootstrap`.
- Produces: `GameOverFactory(string? connectionString, Action<IServiceCollection>? configureServices = null, IReadOnlyDictionary<string, string?>? settings = null, string environmentName = "Testing")`; `ConfigureWebHost` calls `builder.UseEnvironment(environmentName)`.

- [ ] **Step 1: Write the failing tests** in `UserSecretsTests.cs` (class `UserSecretsTests`, namespace `GameOver.Host.IntegrationTests`). Each test creates `new GameOverFactory(PostgresFixture.ConnectionString, environmentName: ...)`, reads `factory.Services.GetRequiredService<IConfiguration>()` as `IConfigurationRoot`, and inspects `Providers`. The user secrets provider is the `JsonConfigurationProvider` whose `Source.Path` is `"secrets.json"`.
  - `Configuration_IncludesUserSecrets_WhenEnvironmentIsDevelopment`: environment `"Development"`; exactly one such provider.
  - `Configuration_ExcludesUserSecrets_WhenEnvironmentIsProduction`: environment `"Production"`; no such provider.
  - `Configuration_OrdersUserSecretsBeforeEnvironmentVariables`: environment `"Development"`; index of the user secrets provider is lower than the index of every `EnvironmentVariablesConfigurationProvider`.
  - `Host_RunsOutsideDevelopment_ByDefault`: `new GameOverFactory(PostgresFixture.ConnectionString)`; `factory.Services.GetRequiredService<IHostEnvironment>().IsDevelopment().ShouldBeFalse()`.

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --project tests/Server/Host/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~UserSecretsTests"`
Expected: compile error (no `environmentName` parameter). Before adding the parameter, note in the story notes whether `WebApplicationFactory` defaults to `Development` (confirm the spec's hypothesis by temporarily asserting the default environment name).

- [ ] **Step 3: Add `environmentName` to `GameOverFactory`** with a `private const string DefaultEnvironment = "Testing";` and `builder.UseEnvironment(...)` in `ConfigureWebHost`.

- [ ] **Step 4: Implement `UseConfigurationSources()`** in `HostBootstrap`: clear sources; if `builder.Environment.IsDevelopment()`, `builder.Configuration.AddUserSecrets(typeof(HostBootstrap).Assembly, optional: true)`; then the three existing `AddEnvironmentVariables` calls. Replace the `<summary>` with a plain `//` why-comment: environment variables are the only source in deployed environments; user secrets only in `Development` for local secrets (ADR-0019), added first so environment variables win. Update the call in `Program.cs`. Add `UserSecretsId` to the csproj.

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test --project tests/Server/Host/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj`
Expected: all tests pass, including the existing `ConfigurationTests` and `HealthTests`.

### Task 2: Launch profiles

**Files:**
- Create: `src/Server/Host/GameOver.Host/Properties/launchSettings.json`

**Interfaces:**
- Produces: launch profiles `GameOver.Host` (first, default for `dotnet run`) and `migrate`.

- [ ] **Step 1: Write `launchSettings.json`** with `$schema` `https://json.schemastore.org/launchsettings.json` and two profiles, both `commandName: "Project"`, `launchBrowser: false`, `environmentVariables` `ASPNETCORE_ENVIRONMENT=Development` and `Database__ConnectionString` (value from Global Constraints):
  - `GameOver.Host`: `dotnetRunMessages: true`, `applicationUrl: "http://localhost:5080"`.
  - `migrate`: `commandLineArgs: "migrate"`.

- [ ] **Step 2: Verify `migrate` profile** with the dev stack running (`docker compose -f deploy/compose/docker-compose.dev.yml up -d --wait`), in a shell with none of the variables set:

Run: `dotnet run --project src/Server/Host/GameOver.Host --launch-profile migrate`
Expected: exit code 0.

- [ ] **Step 3: Verify the API profile**

Run: `dotnet run --project src/Server/Host/GameOver.Host`, then `GET http://localhost:5080/health/ready`
Expected: 200. Stop the process.

- [ ] **Step 4: Verify a user secret is read** (temporary, then remove): `dotnet user-secrets set Database:ConnectionString "Host=127.0.0.1;Port=1;Timeout=2;Username=x;Password=x;Database=x" --project src/Server/Host/GameOver.Host`; with the launch profile's variable removed from the current process only (`dotnet run --no-launch-profile` with `ASPNETCORE_ENVIRONMENT=Development` and `ASPNETCORE_URLS=http://localhost:5080` set in the shell), `/health/ready` returns 503. Then `dotnet user-secrets clear --project src/Server/Host/GameOver.Host`.

### Task 3: Documentation and backlog

**Files:**
- Create: `docs/architecture/decisions/0019-local-development-configuration.md`
- Modify: `docs/architecture/decisions/README.md` (index row `0019`, Accepted)
- Modify: `.agents/rules/backend.md:23`
- Modify: `docs/architecture/overview.md:261`
- Modify: `docs/architecture/security-and-privacy.md:78`
- Modify: `docs/operations/local-development.md` (sections "Apply migrations", "Run the API"; new "Local secrets")
- Modify: `docs/backlog/epics/E01-platform.md` (new story after E01-F03-S05)
- Delete: `.env` in the repository root (untracked, created during the conversation)

- [ ] **Step 1: ADR-0019** "Local development configuration", format per the ADR README (Status: Accepted; Context, Decision, Alternatives, Consequences). Decision: launch profiles for non-secret values; user secrets only in `Development`, below environment variables; integration tests run outside `Development`; deployed environments read only environment variables (ADR-0018 unchanged). Alternatives: the two dropped approaches from the spec. Link the spec.

- [ ] **Step 2: Rules and architecture docs.**
  - `backend.md`: "Configuration only through options bound from environment variables; in `Development` the host also reads .NET User Secrets ([ADR-0019](...)). No local file state."
  - `overview.md:261`: after "configuration only through environment variables" add "(local development also reads user secrets, ADR-0019)".
  - `security-and-privacy.md:78`: one sentence: on developer machines, local secrets live in .NET User Secrets in the user profile, never in the repository (ADR-0019).

- [ ] **Step 3: `local-development.md`.** "Run the API": start compose, then run or debug the `GameOver.Host` launch profile (Rider and Visual Studio list it; `dotnet run --project src/Server/Host/GameOver.Host`), check `http://localhost:5080/health/ready`; keep the bash and PowerShell variable blocks as "without launch profiles (`--no-launch-profile`)". "Apply migrations": `dotnet run --project src/Server/Host/GameOver.Host --launch-profile migrate`, keep the variable variant the same way. New "Local secrets" section: `dotnet user-secrets set <Section>:<Key> <Value> --project src/Server/Host/GameOver.Host`, file location (`%APPDATA%\Microsoft\UserSecrets\gameover-host\secrets.json`, `~/.microsoft/usersecrets/gameover-host/secrets.json`), read only in `Development`, environment variables override it, Rider can open the file from the project context menu (verify the menu name before writing it, otherwise omit).

- [ ] **Step 4: Backlog story** `### E01-F03-S06 API run profiles and local secrets`, `Milestone: M0 | Status: Done | Depends on: E01-F03-S02`. Acceptance criteria: committed launch profiles `GameOver.Host` and `migrate` start the API and the migration with no environment setup; user secrets read only in `Development`, environment variables win (tests); integration tests do not run in `Development` (test); docs updated. Notes: link the spec and ADR-0019; record the confirmed `WebApplicationFactory` default environment from Task 1 Step 2.

- [ ] **Step 5: Delete `.env`** after confirming with `git status --ignored` that it is the untracked ignored file created in this session.

### Task 4: Gates

- [ ] **Step 1:** `dotnet csharpier format src/Server/Host tests/Server/Host` then `dotnet csharpier check .`. Expected: no changes reported by check.
- [ ] **Step 2:** `dotnet build server.slnf` in a shell with `ASPNETCORE_ENVIRONMENT=Development` set. Expected: success, `src/Server/Host/openapi/gameover-api-v1.json` unchanged (`git diff --exit-code src/Server/Host/openapi`).
- [ ] **Step 3:** `dotnet test --solution server.slnf`. Expected: all pass.
- [ ] **Step 4:** `dotnet test --project tests/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: all pass.
- [ ] **Step 5:** `dotnet test --project tests/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings or errors.

# Windows client against local API Implementation Plan

Story: E01-F03-S04
Communication: branch `comm/e01-f03-s04`, file `communication.md`, script `.agents/scripts/story-comm.sh`

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The Windows service validates a `Server:BaseUrl` setting, checks once at startup whether the server answers `GET /health/live`, logs the outcome, and starts in console mode against the local API through a committed dev config and launch profile.

**Architecture:** Options, validator, and the reachability port live in `GameOver.Windows.Application`; the named `HttpClient`, the adapter, and the HTTP logger in `GameOver.Windows.Infrastructure`; a background hosted service in `GameOver.Windows.Service` runs the check after startup. No retries; offline-first means the outcome never stops the service.

**Tech Stack:** .NET 11 / C# 15, `Microsoft.Extensions.Http` (`IHttpClientFactory`, `IHttpClientLogger`), `Microsoft.Extensions.Options`, NUnit 5, Shouldly, `Microsoft.Extensions.Diagnostics.Testing` (`FakeLogger`).

**Spec:** `docs/superpowers/specs/2026-12-20-windows-client-local-api-design.md`

## Global Constraints

- Read `AGENTS.md`, `.agents/rules/csharp.md`, `.agents/rules/csharp-style.md`, `.agents/rules/windows-client.md`, `.agents/rules/tests.md` before writing code.
- No Polly, no `Microsoft.Extensions.Http.Resilience` in any Windows project (ADR-0025, Package and licenses).
- No environment variables as configuration source; do not touch `UseServiceConfiguration` source order (overview 6.5).
- Configuration key: `Server:BaseUrl`. No value in `src/windows/GameOver.Windows.Service/appsettings.json`.
- Dev value: `http://localhost:5080`, only in `appsettings.Development.json`, never published.
- Client timeout: 30 seconds. Check: once per start, `GET {BaseUrl}/health/live`, no retries.
- Operation name in HTTP logs: `server.health.live`.
- Graceful stop stays within the 10-second `HostOptions.ShutdownTimeout`.
- Log templates structured; no user name, machine name, path, query, headers, or bodies.
- Run every `dotnet` command from `src/`. Before finishing: `dotnet csharpier format .`, `dotnet build GameOver.slnx`, `dotnet test --solution windows.slnf`, `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`, and the inspection gate `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj` with no warnings or errors.
- Do not commit unless the owner asks or you work in a dedicated worktree.

## Review Focus

1. A trailing slash or no trailing slash in `BaseUrl` (`http://localhost:5080` vs `http://localhost:5080/`) must both request exactly `/health/live`, not `//health/live`. Pinned in Task 2, Step 1.
2. A server that accepts the connection but never answers must end as `Timeout`, not hang the stop. Pinned in Task 2 (timeout) and Task 3 (stop while hanging).
3. Uppercase scheme or host (`HTTPS://Example.org`) is a valid absolute origin and must pass validation. Pinned in Task 1, Step 1.
4. `http` with a non-loopback host in `Development` (`http://192.168.1.10:5080`) is allowed: Development allows `http` for any host so a developer can point a test VM at a LAN machine. Pinned in Task 1, Step 1.
5. Existing host-starting tests must not make outbound network calls to the internet after `Server:BaseUrl` becomes required. Pinned in Task 2 (`ServiceHostFolders` default points at a closed loopback port).

---

### Task 1: Server options and validation (Application)

**Files:**
- Modify: `src/Directory.Packages.props` (add `<PackageVersion Include="Microsoft.Extensions.Options" Version="11.0.1" />` in the first `ItemGroup`, alphabetical)
- Modify: `src/windows/GameOver.Windows.Application/GameOver.Windows.Application.csproj` (add `PackageReference` `Microsoft.Extensions.Options`)
- Create: `src/windows/GameOver.Windows.Application/Server/ServerOptions.cs`
- Create: `src/windows/GameOver.Windows.Application/Server/ServerAddressPolicy.cs`
- Create: `src/windows/GameOver.Windows.Application/Server/ServerOptionsValidator.cs`
- Create: `src/windows/GameOver.Windows.Application/Server/IServerReachability.cs` (port and result types)
- Test: `src/tests/unit/GameOver.Windows.UnitTests/Server/ServerOptionsValidatorTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class ServerOptions { public const string SectionName = "Server"; public string? BaseUrl { get; set; } public Uri BaseUri => new(BaseUrl!, UriKind.Absolute); }` (a `string`, not `Uri`, so an empty or malformed value reaches the validator and produces the named message instead of a binder exception; not `required`, because binding ignores it and a missing value must reach the validator; `BaseUri` is read only after validation passed).
  - `public enum ServerAddressPolicy { HttpsOnly, AllowHttp }`
  - `public sealed class ServerOptionsValidator : IValidateOptions<ServerOptions>` with constructor `ServerOptionsValidator(ServerAddressPolicy policy)`. Public because Infrastructure (another layer of the client) registers it (`csharp-style.md`, Structure).
  - `public interface IServerReachability { Task<ServerReachabilityResult> Check(CancellationToken cancellationToken); }`
  - `public sealed record ServerReachable(int StatusCode, TimeSpan Elapsed);`
  - `public enum ServerUnreachableReason { Timeout, ConnectionFailed, UnexpectedStatus }`
  - `public sealed record ServerUnreachable(ServerUnreachableReason Reason, int? StatusCode);`
  - `public union ServerReachabilityResult(ServerReachable, ServerUnreachable);`

- [ ] **Step 1: Write the failing tests** in `ServerOptionsValidatorTests`. Each failure asserts `result.Failed` and that `result.FailureMessage` contains `Server:BaseUrl`.
  - `Validate_Succeeds_WhenAddressIsHttpsOrigin` with `[TestCase]`: `https://api.example.org`, `https://api.example.org/`, `https://api.example.org:8443`, `HTTPS://Api.Example.org` under `HttpsOnly`.
  - `Validate_Succeeds_WhenHttpIsAllowed` with `[TestCase]`: `http://localhost:5080`, `http://192.168.1.10:5080` under `AllowHttp`.
  - `Validate_Fails_WhenAddressIsMissing` with `[TestCase(null)]`, `[TestCase("")]`, `[TestCase("   ")]`.
  - `Validate_Fails_WhenAddressIsRelative` (`/api`).
  - `Validate_Fails_WhenAddressIsMalformed` (`https://`).
  - `Validate_Fails_WhenHttpIsNotAllowed` (`http://localhost:5080` under `HttpsOnly`).
  - `Validate_Fails_WhenSchemeIsNotHttp` with `[TestCase]`: `ftp://example.org`, `file:///c:/x`.
  - `Validate_Fails_WhenAddressHasPath` (`https://example.org/api`).
  - `Validate_Fails_WhenAddressHasQuery` (`https://example.org/?a=1`).
  - `Validate_Fails_WhenAddressHasFragment` (`https://example.org/#x`).
  - `Validate_Fails_WhenAddressHasUserInfo` (`https://user@example.org`).

- [ ] **Step 2: Run and confirm they fail to compile or fail**

Run: `dotnet test --project tests/unit/GameOver.Windows.UnitTests/GameOver.Windows.UnitTests.csproj`
Expected: build error for the missing types.

- [ ] **Step 3: Implement the types listed under Interfaces.** The validator checks, in order, null or whitespace, `Uri.TryCreate(value, UriKind.Absolute, out var uri)`, scheme (`https`, or `http` only with `AllowHttp`), `UserInfo` empty, `AbsolutePath == "/"`, `Query` and `Fragment` empty. Messages come from small factory methods; each names `Server:BaseUrl` built from `ServerOptions.SectionName` and `nameof(ServerOptions.BaseUrl)`. Note for the PR (workflow, Before coding, step 5): these rules mirror the `PublicBaseUrl` validation of ADR-0023 in server code; the Windows client cannot reference server projects (ADR-0014), so the copy is intended (ADR-0029).

- [ ] **Step 4: Run the tests**

Run: `dotnet test --project tests/unit/GameOver.Windows.UnitTests/GameOver.Windows.UnitTests.csproj`
Expected: all pass.

---

### Task 2: Server HTTP client and reachability adapter (Infrastructure)

**Files:**
- Modify: `src/windows/GameOver.Windows.Infrastructure/GameOver.Windows.Infrastructure.csproj` (add `PackageReference` `Microsoft.Extensions.Http`, `Microsoft.Extensions.Options.ConfigurationExtensions`, `stbychkov.AutoLoggerMessage` with `PrivateAssets="all"`; add `<InternalsVisibleTo Include="GameOver.Windows.IntegrationTests" />`)
- Create: `src/windows/GameOver.Windows.Infrastructure/Server/ServerHttpClient.cs` (`internal static class ServerHttpClient { public const string Name = "server"; public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30); public static readonly HttpRequestOptionsKey<string> Operation = new("operation"); }`)
- Create: `src/windows/GameOver.Windows.Infrastructure/Server/ServerReachability.cs` (`internal sealed class ServerReachability : IServerReachability`)
- Create: `src/windows/GameOver.Windows.Infrastructure/Server/ServerHttpLogger.cs` (`internal sealed class ServerHttpLogger : IHttpClientLogger`)
- Modify: `src/windows/GameOver.Windows.Infrastructure/Bootstrap/WindowsInfrastructureBootstrap.cs`
- Modify: `src/windows/GameOver.Windows.Service/Bootstrap/WindowsServiceBootstrap.cs` (`AddServiceHost`: call `AddWindowsInfrastructure(builder.Configuration, policy)` with `policy = builder.Environment.IsDevelopment() ? ServerAddressPolicy.AllowHttp : ServerAddressPolicy.HttpsOnly`, so the build stays green)
- Modify: `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/ServiceHostFolders.cs` (default `appsettings.json` with an unreachable server, see Interfaces; existing host-starting tests need it once `ValidateOnStart` is wired)
- Create: `src/tests/integration/GameOver.Windows.IntegrationTests/Server/StubServerHandler.cs`
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Server/ServerReachabilityTests.cs`
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Server/ServerHttpLoggerTests.cs`
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/ServiceHostFactoryTests.cs` (timeout test)
- Modify: `src/tests/integration/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj` (add `Microsoft.Extensions.Diagnostics.Testing` if not referenced through `tests/Directory.Build.props`)

**Interfaces:**
- Consumes: Task 1 types.
- Produces:
  - `AddWindowsInfrastructure(IConfiguration configuration, ServerAddressPolicy policy)` in the existing `extension(IServiceCollection services)` block (replaces the parameterless one). It binds `ServerOptions` from `ServerOptions.SectionName`, registers `ServerOptionsValidator` with the policy as `IValidateOptions<ServerOptions>`, calls `ValidateOnStart()`, adds the named client `ServerHttpClient.Name` with `Timeout = ServerHttpClient.Timeout`, `RemoveAllLoggers()`, `AddLogger<ServerHttpLogger>(wrapHandlersPipeline: false)`, and registers `IServerReachability` → `ServerReachability` as singleton.
  - `ServerReachability(IHttpClientFactory httpClientFactory, IOptions<ServerOptions> options, TimeProvider timeProvider)`. Elapsed time through `TimeProvider.GetTimestamp` / `GetElapsedTime`; register `TimeProvider.System` with `TryAddSingleton`.
  - `ServiceHostFolders.UnreachableServer` (`Uri`, `https://127.0.0.1:<port>` where the port was taken from a `TcpListener` on port 0 and released); the default `appsettings.json` written by the constructor becomes `{ "Server": { "BaseUrl": "<UnreachableServer>" } }`. Tests that need the missing value call `WriteAppSettings("{}", token)`.
  - `StubServerHandler` (test, `HttpMessageHandler`): `RespondWith(HttpStatusCode)`, `Throw(Exception)`, `Hang()` (awaits `Task.Delay(Timeout.Infinite, cancellationToken)`), and `Requests` (recorded request URIs). It replaces reuse of `unit/GameOver.BuildingBlocks.UnitTests/Http/StubHandler`, which Windows tests cannot reference (a server test project).

- [ ] **Step 1: Write the failing adapter tests** in `ServerReachabilityTests`. Build the adapter from a `ServiceCollection` with `AddWindowsInfrastructure(configuration, ServerAddressPolicy.AllowHttp)`, an in-memory configuration with `Server:BaseUrl`, and `services.AddHttpClient(ServerHttpClient.Name).ConfigurePrimaryHttpMessageHandler(() => stub)`.
  - `Check_ReturnsReachable_WhenServerAnswersOk`: stub 200; `result.Value.ShouldBeOfType<ServerReachable>().StatusCode.ShouldBe(200)`.
  - `Check_RequestsHealthLive_WhenBaseUrlHasTrailingSlashOrNot` with `[TestCase("http://localhost:5080")]` and `[TestCase("http://localhost:5080/")]`: `stub.Requests.ShouldHaveSingleItem().ShouldBe(new Uri("http://localhost:5080/health/live"))`.
  - `Check_ReturnsUnexpectedStatus_WhenServerAnswersServiceUnavailable`: stub 503; `ServerUnreachable(UnexpectedStatus, 503)`.
  - `Check_ReturnsConnectionFailed_WhenRequestThrows`: stub throws `HttpRequestException`; `ServerUnreachable(ConnectionFailed, null)`.
  - `Check_ReturnsTimeout_WhenServerDoesNotAnswer`: stub `Hang()`, client timeout set to 200 ms through `services.AddHttpClient(ServerHttpClient.Name, client => client.Timeout = TimeSpan.FromMilliseconds(200))` after the bootstrap; `ServerUnreachable(Timeout, null)`.
  - `Check_ThrowsOperationCanceled_WhenCallerCancels`: stub `Hang()`, a token canceled after 100 ms; `Should.ThrowAsync<OperationCanceledException>`.
  - `CreateBuilder_SetsThirtySecondServerTimeout_WhenHostIsBuilt` (in `ServiceHostFactoryTests`, so the host wiring is checked): build with `ServiceHostFactory.CreateBuilder([], _folders.Paths).Build()`, then `host.Services.GetRequiredService<IHttpClientFactory>().CreateClient(ServerHttpClient.Name).Timeout.ShouldBe(TimeSpan.FromSeconds(30))`.

- [ ] **Step 2: Write the failing logger test** in `ServerHttpLoggerTests`: `LogRequestStop_LogsHostAndOperationOnly_WhenUriHasPathAndQuery`. Call `LogRequestStart` and `LogRequestStop` directly with a `FakeLogger<ServerHttpLogger>`, a request `GET https://api.example.org/health/live?secret=1`, and a 200 response. Assert every record is `LogLevel.Debug`, the text contains `api.example.org`, `server.health.live`, and `200`, and does not contain `/health/live`, `secret`, or `?`. Add `LogRequestFailed_LogsAtDebug_WhenRequestThrows` with the same no-path assertion.

- [ ] **Step 3: Run and confirm failure**

Run: `dotnet test --project tests/integration/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj`
Expected: build errors for the missing types.

- [ ] **Step 4: Implement.** The adapter builds the URI with `new Uri(options.BaseUri, "/health/live")`, sends `GET` through `CreateClient(ServerHttpClient.Name)` with the operation stored in `HttpRequestMessage.Options` under `ServerHttpClient.Operation`, maps `HttpRequestException` to `ConnectionFailed`, `OperationCanceledException` when `!cancellationToken.IsCancellationRequested` to `Timeout` (`HttpClient.Timeout` surfaces as `TaskCanceledException`), rethrows when the caller canceled. The logger reads the operation from the request options and logs method, `RequestUri.Host`, operation, status, elapsed milliseconds at Debug. Note for the PR: `ServerHttpLogger` follows `ApiHttpLogger` in `GameOver.BuildingBlocks.Infrastructure/Http/` but logs only at Debug; the Windows client cannot reference it (ADR-0014), so the copy is intended (ADR-0029). The same note covers `StubServerHandler`.

- [ ] **Step 5: Run the tests**

Run: `dotnet test --project tests/integration/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj`
Expected: the new tests and all existing host tests pass (the existing ones now start against `UnreachableServer`).

---

### Task 3: Startup check in the service host

**Files:**
- Create: `src/windows/GameOver.Windows.Service/Hosting/ServerReachabilityCheck.cs` (`internal sealed class ServerReachabilityCheck : BackgroundService`)
- Modify: `src/windows/GameOver.Windows.Service/Bootstrap/WindowsServiceBootstrap.cs` (`AddServiceHost`: register `AddHostedService<ServerReachabilityCheck>()`)
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/ServerReachabilityCheckTests.cs` (the check class alone, no host)
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/ServerReachabilityHostTests.cs` (the running host)

**Interfaces:**
- Consumes: `IServerReachability`, `ServerReachabilityResult` (Task 1), `ServerHttpClient.Name`, `StubServerHandler`, `ServiceHostFolders.UnreachableServer` (Task 2).
- Produces: nothing used by later tasks.

The check's branches are tested on the class itself with an NSubstitute `IServerReachability` and a `FakeLogger` (no host); they sit in the integration project only because no unit test project can reference `GameOver.Windows.Service` (`net11.0-windows`). Host tests cover only what needs the running host: options validation at startup, the environment-dependent policy, registration of the hosted service, and the stop timeout. Host tests capture logs with `builder.Logging.AddFakeLogging()` before `Build()` and poll `FakeLogCollector` (up to 5 seconds) for the check's record; they do not read the Serilog file, which is complete only after the host is disposed.

- [ ] **Step 1: Write the failing class tests** in `ServerReachabilityCheckTests`. Start the check with `StartAsync`, await `ExecuteTask`, then assert:
  - `ExecuteAsync_LogsInformation_WhenServerIsReachable`: substitute returns `new ServerReachable(200, TimeSpan.FromMilliseconds(12))`; one Information record, structured state has `StatusCode = 200`.
  - `ExecuteAsync_LogsWarning_WhenServerIsUnreachable`: substitute returns `new ServerUnreachable(ServerUnreachableReason.ConnectionFailed, null)`; one Warning record with `Reason = ConnectionFailed` and no exception attached.
  - `ExecuteAsync_LogsNothing_WhenStoppedDuringCheck`: substitute awaits `Task.Delay(Timeout.Infinite, token)`; `StopAsync` completes; no records at Warning or above; `ExecuteTask` completed without fault.

- [ ] **Step 2: Write the failing host tests** in `ServerReachabilityHostTests` (`[NonParallelizable]`, `ServiceHostFolders` and the `DisposeHost` pattern of `ServiceLoggingTests`; `Token` is `TestContext.CurrentContext.CancellationToken`):
  - `StartAsync_Throws_WhenServerAddressIsMissing`: `WriteAppSettings("{}", Token)`; `Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(Token))`; message contains `Server:BaseUrl`.
  - `StartAsync_Throws_WhenHttpAddressIsUsedInProduction`: appsettings with `http://localhost:5080`, no `--environment`; throws `OptionsValidationException`.
  - `StartAsync_LogsServerReachable_WhenHttpAddressIsUsedInDevelopment`: appsettings with `http://localhost:5080`, args `--environment Development`, primary handler of `ServerHttpClient.Name` replaced with a 200 stub through `builder.Services` before `Build()`; Information record from `ServerReachabilityCheck` appears; `stub.Requests` holds `http://localhost:5080/health/live`.
  - `StartAsync_LogsServerUnreachableAndKeepsRunning_WhenPortIsClosed`: default `UnreachableServer`; Warning record with `ConnectionFailed`; `IHostApplicationLifetime.ApplicationStopping.IsCancellationRequested` is `false` before stop.
  - `StartAsync_LogsNoUserOrMachineName_WhenCheckHasLogged`: default `UnreachableServer`; after the check's record appears, no collected record's text (use the formatting of `ServiceLoggingTests` or the record's `Message` plus structured values) contains `Environment.UserName` or `Environment.MachineName`.
  - `StopAsync_FinishesWithinShutdownTimeout_WhenCheckHangs`: stub `Hang()`; start, measure `StopAsync(Token)`; elapsed `< TimeSpan.FromSeconds(10)`; no Warning or Error record from `ServerReachabilityCheck`.

- [ ] **Step 3: Run and confirm failure**

Run: `dotnet test --project tests/integration/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj`
Expected: class tests fail to compile (`ServerReachabilityCheck` missing); the two validation host tests already pass through Task 2's wiring.

- [ ] **Step 4: Implement `ServerReachabilityCheck`.** Constructor `(IServerReachability reachability, ILogger<ServerReachabilityCheck> logger)`. `ExecuteAsync(stoppingToken)` awaits `Check(stoppingToken)` and logs with a `switch` expression over the union (`null` arm throws `UnreachableException`):
  - `ServerReachable`: `LogInformation("GameOver server reachable: status {StatusCode} in {ElapsedMilliseconds} ms.", ...)`.
  - `ServerUnreachable`: `LogWarning("GameOver server unreachable: {Reason}, status {StatusCode}.", ...)`.
  - `catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)` with a comment that the host is stopping and nothing is lost.
  Register it in the bootstrap as under Files.

- [ ] **Step 5: Run the Windows tests**

Run: `dotnet test --solution windows.slnf`
Expected: all pass.

---

### Task 4: Dev configuration and launch profile

**Files:**
- Create: `src/windows/GameOver.Windows.Service/appsettings.Development.json` with `{ "Server": { "BaseUrl": "http://localhost:5080" } }`
- Modify: `src/windows/GameOver.Windows.Service/GameOver.Windows.Service.csproj`: `<Content Update="appsettings.Development.json" CopyToPublishDirectory="Never" />` (keep the output copy)
- Create: `src/windows/GameOver.Windows.Service/Properties/launchSettings.json`: `$schema` as in the API host, one profile `GameOver.Windows.Service` with `"commandName": "Project"`, `"commandLineArgs": "--console --environment Development"`, no `environmentVariables`

- [ ] **Step 1: Build and check the output.** `dotnet build windows/GameOver.Windows.Service`; `appsettings.Development.json` is in `bin/Debug/net11.0-windows/`.
- [ ] **Step 2: Publish and check exclusion.** `dotnet publish windows/GameOver.Windows.Service -c Release -o ../.scratch/service-publish`; `appsettings.json` is present, `appsettings.Development.json` is absent. Delete the folder afterwards.
- [ ] **Step 3: Manual run against the local API** (Windows, dev compose stack up per `local-development.md`): start the API with its `GameOver.Host` profile, then `dotnet run --project windows/GameOver.Windows.Service --launch-profile GameOver.Windows.Service`. Expected console line: `GameOver server reachable: status 200 ...`. Stop the API, start the service again: `GameOver server unreachable: ConnectionFailed ...`, the service keeps running and stops on Ctrl+C within 10 seconds. Also run `dotnet run --project windows/GameOver.Windows.Service -- --console` (arguments after `--`) and record whether they replace the profile's `commandLineArgs` (then startup fails with the `Server:BaseUrl` message in `Production`) or are added to them; Task 5, Step 2 documents the observed behavior.
- [ ] **Step 4: Record** the results of Steps 1 to 3 for the story notes (Task 5).

---

### Task 5: Documentation and backlog

**Files:**
- Create: `docs/architecture/decisions/0029-windows-client-server-connection.md`
- Modify: `docs/architecture/decisions/README.md` (row `| [0029](0029-windows-client-server-connection.md) | Windows client connection to the server | Accepted |` after 0028)
- Modify: `docs/architecture/decisions/0025-outbound-http-api-client.md` (Consequences, "Out of scope" line: link the Windows service part to ADR-0029)
- Modify: `docs/architecture/overview.md` section 6.5 (one sentence after the configuration sources paragraph: the service reaches the server at `Server:BaseUrl`, required, `https` outside `Development`, see ADR-0029)
- Modify: `docs/operations/local-development.md`, "Run the Windows service"
- Modify: `docs/backlog/epics/E01-platform.md`, E01-F03-S04
- Modify: `.agents/rules/tests.md`, "Other test projects"

- [ ] **Step 1: ADR-0029.** Status Accepted, owner decisions of 2026-12-20. Context: the service needs a server connection for pairing and sync; ADR-0025 excludes the Windows client. Decision: spec decisions 1 to 8 (own lean HTTP layer, no Polly or resilience package, `Server:BaseUrl` rules, 30-second timeout, single startup check of `/health/live` without retries, logging rule, dev config not published, overrides by administrator only). Alternatives: table A, B, C from the spec. Consequences: S03 and E06-F06-S02 add their calls and the offline retry rules to this ADR; no hosting cost. Never link to `docs/superpowers/`.
- [ ] **Step 2: `local-development.md`.** Replace the section body: the launch profile and `dotnet run --project windows/GameOver.Windows.Service --launch-profile GameOver.Windows.Service` (console mode, `Development`, `http://localhost:5080`); start the API first; expected log lines for reachable and unreachable; `Server:BaseUrl` is required and has no default; override through `%ProgramData%\GameOver\appsettings.machine.json` or `--Server:BaseUrl=...`; environment variables are not read; what arguments after `--` do to the profile (Task 4, Step 3); logs location (unchanged). Remove "E01-F03-S04 adds the dev config for the local API."
- [ ] **Step 3: Backlog.** E01-F03-S04: status `Done`; acceptance criterion becomes "The service runs in console mode (`--console`, delivered by E06-F01-S01) with a dev config pointing to the local API and logs whether the API is reachable; documented in [local development](../../operations/local-development.md)."; notes: owner decisions (reachability check on `/health/live` over a setting only, 30-second timeout, empty production value, ADR-0029, docs in `local-development.md`, Polly rule moved to E01-F01-S08), results of Task 4, and any open point.
- [ ] **Step 4: `tests.md`.** Under "Other test projects": `integration/GameOver.Windows.IntegrationTests/Server/StubServerHandler` (scripted handler: respond, throw, hang; records request URIs) and the new `ServiceHostFolders.UnreachableServer` default.
- [ ] **Step 5: Final verification** (all from `src/`): `dotnet csharpier check .`, `dotnet build GameOver.slnx`, `dotnet test --solution windows.slnf`, `dotnet test --solution linux.slnf`, `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`, `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: everything green, the gate reports no findings. Run the license check (`local-development.md`, "Check dependency licenses") because the Windows projects reference new packages (`Microsoft.Extensions.Options`, `Microsoft.Extensions.Http`, `Microsoft.Extensions.Options.ConfigurationExtensions`, `stbychkov.AutoLoggerMessage`). Put the copy notes of Tasks 1 and 2 into the PR description.

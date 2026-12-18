# Windows service host Implementation Plan

Story: E06-F01-S01
Communication: branch `comm/e06-f01-s01`, file `communication.md`, script `.agents/scripts/story-comm.sh`

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn `GameOver.Windows.Service` into a testable generic host that runs as a LocalSystem Windows service or in a console, reads `appsettings.json` plus machine overrides (never environment variables), writes rolling JSON-lines logs to `%ProgramData%\GameOver\logs\`, wires Mediator, and stops within 10 seconds.

**Architecture:** Following the server host (`GameOver.Host/Bootstrap/HostBootstrap.cs`, `extension(WebApplicationBuilder)` blocks), the service keeps its composition in `Bootstrap/`: `ServiceBootstrap` holds `extension(HostApplicationBuilder)` steps, and one `internal static` factory in `GameOver.Windows.Service` builds a `HostApplicationBuilder` from the arguments and a `ServiceHostPaths` record (data root, content root) with defaults disabled, adds the configuration sources and logging itself, and returns the builder; `Program.cs` passes the machine paths and runs it. Tests in `GameOver.Windows.IntegrationTests` call the factory with temporary folders.

**Tech Stack:** .NET 11, C# 15, Microsoft.Extensions.Hosting 11, Microsoft.Extensions.Hosting.WindowsServices (MIT), Serilog.Extensions.Logging + Serilog.Sinks.File + Serilog.Formatting.Compact (Apache-2.0), Mediator 3.0.2 (MIT), NUnit 5, Shouldly.

**Spec:** `docs/superpowers/specs/2026-12-18-windows-service-host-design.md` (read it first; owner decisions 1 to 11 are binding).

## Global Constraints

- Run every `dotnet` command from `src/`. Windows only: the touched projects target `net11.0-windows`, except `GameOver.Windows.Application` (`net11.0`).
- Read `AGENTS.md`, `.agents/rules/csharp.md`, `csharp-style.md`, `windows-client.md`, `tests.md` before writing C#.
- Data root: `Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "GameOver")`. Content root: `AppContext.BaseDirectory`. Neither is configurable through configuration.
- Configuration sources, exactly in this order: `appsettings.json` (content root, required) → `appsettings.{Environment}.json` (content root, optional) → `<data root>\appsettings.machine.json` (optional) → command-line arguments without `--console`. All files `reloadOnChange: false`. No environment variables (including `DOTNET_` host variables), no user secrets.
- Host environment: the `environment` key of the command line, otherwise `Production`.
- Service name: `GameOver`. `--console` is matched with ordinal comparison.
- Logs: `<data root>\logs\service-.log`, `RollingInterval.Day`, `fileSizeLimitBytes` 10 MB (`10 * 1024 * 1024`), `rollOnFileSizeLimit: true`, `retainedFileCountLimit` 14, `CompactJsonFormatter`. Constants in code, not configuration. No Serilog enrichers. No static `Log.Logger`.
- `HostOptions.ShutdownTimeout` = 10 seconds.
- Package versions: add each new package to `src/Directory.Packages.props` with the latest stable version that supports `net11.0`; `Microsoft.Extensions.Hosting.WindowsServices` matches the `Microsoft.Extensions.Hosting` major (11.0.x). Run the license check from `docs/operations/local-development.md` ("Check dependency licenses") after adding them.
- Logging calls: `ILogger` extension methods with named placeholders; every project that logs references `stbychkov.AutoLoggerMessage` with `PrivateAssets="all"`. Never log personal data, paths under a user profile, user or machine names.
- Test assertions use literals for contract values (`10` seconds, `logs`, `appsettings.machine.json`, `GameOver`).
- Comments, docs: English, no em-dashes, Markdown paragraphs not hard-wrapped. Nothing outside `docs/superpowers/` may mention the spec or this plan.
- Do not commit unless you work in a dedicated worktree or the owner asks.

## Review Focus

- Process environment variable `Logging__LogLevel__Default=None` (a user trying to silence logs through the environment): logs are still written (Task 2, `StartAsync_WritesLogs_WhenEnvironmentVariableDisablesLogging`).
- `appsettings.machine.json` present but containing invalid JSON: the host fails at build with an exception naming the file, it does not silently ignore the file (Task 1, `CreateBuilder_Throws_WhenMachineFileIsInvalidJson`).
- `--console` given twice or together with other arguments (`--console --Test:Value=cli`): run mode is console and `Test:Value` is `cli` (Task 1, `CreateBuilder_RemovesConsoleArgumentFromConfiguration_WhenConsoleArgumentIsGiven` uses `["--console", "--Test:Value=cli", "--console"]`).
- Data root folder does not exist yet (first start before E06-F05-S01 or the installer creates it): the host starts and the log file appears under `<root>\logs\` (Task 2, `StartAsync_WritesJsonLinesLogFile_WhenHostStartsAndStops` passes a data root that does not exist).
- A background service that ignores cancellation: `StopAsync` returns after about 10 seconds instead of hanging (Task 1 sets the timeout; covered by `CreateBuilder_SetsShutdownTimeoutToTenSeconds_WhenHostIsBuilt`; no slow test).

---

### Task 1: Host factory, paths, configuration, Mediator, shutdown timeout

**Files:**
- Modify: `src/Directory.Packages.props` (Windows client group: `Microsoft.Extensions.Hosting.WindowsServices`)
- Modify: `src/windows/GameOver.Windows.Application/GameOver.Windows.Application.csproj` (`Mediator.Abstractions`)
- Modify: `src/windows/GameOver.Windows.Service/GameOver.Windows.Service.csproj` (`Microsoft.Extensions.Hosting.WindowsServices`, `Mediator.Abstractions`, `Mediator.SourceGenerator` with `PrivateAssets="all"` and `IncludeAssets="runtime; build; native; contentfiles; analyzers"` as in `GameOver.Host.csproj`, `<InternalsVisibleTo Include="GameOver.Windows.IntegrationTests" />`)
- Create: `src/windows/GameOver.Windows.Service/Hosting/ServiceHostPaths.cs`
- Create: `src/windows/GameOver.Windows.Service/Hosting/ServiceRunMode.cs`
- Create: `src/windows/GameOver.Windows.Service/Bootstrap/ServiceHostFactory.cs`
- Create: `src/windows/GameOver.Windows.Service/Bootstrap/ServiceBootstrap.cs`
- Modify: `src/tests/integration/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj` (project reference to `GameOver.Windows.Service`)
- Create: `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/ServiceHostFolders.cs` (test helper; reason it is new: the temporary folders in `GeneratorCommandTests`, `ProjectGraphLoaderTests`, and `CodeInspectionTests` are private code of other test projects, which this project cannot reference, and none writes host settings files)
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/ServiceHostFactoryTests.cs`

**Interfaces:**
- Produces:
  - `internal sealed record ServiceHostPaths(string DataRoot, string ContentRoot)` with `public static ServiceHostPaths ForMachine()` (values from Global Constraints).
  - `internal enum ServiceRunMode { Service, Console }`.
  - `internal static class ServiceHostFactory` (namespace `GameOver.Windows.Service.Bootstrap`) with `public static HostApplicationBuilder CreateBuilder(string[] args, ServiceHostPaths paths)` and `public static ServiceRunMode RunModeOf(string[] args)`. It only creates the builder and calls the `ServiceBootstrap` steps in order.
  - `internal static class ServiceBootstrap` with one `extension(HostApplicationBuilder builder)` block: `UseServiceConfiguration(ServiceHostPaths paths, string[] filteredArgs)` (the four sources) and `AddServiceHost(ServiceRunMode runMode)` (host options, Windows service, Mediator, `AddWindowsApplication().AddWindowsInfrastructure()`). Task 2 adds `AddServiceLogging(ServiceHostPaths paths, ServiceRunMode runMode)` to the same block.
  - Test helper `internal sealed class ServiceHostFolders : IDisposable`: creates a fresh folder under `Path.GetTempPath()` with `content\` (holds `appsettings.json`, written as `{}` by the constructor because the file is required) and a `data\` path that is not created; members `ServiceHostPaths Paths`, `void WriteAppSettings(string json)`, `void WriteEnvironmentSettings(string environment, string json)`, `void WriteMachineSettings(string json)` (creates `data\` on demand), `string LogsFolder` (`data\logs`); `Dispose` deletes the whole folder.

- [ ] **Step 1: Write the failing tests** in `ServiceHostFactoryTests` (`[NonParallelizable]` on the fixture because some tests set process environment variables; each test creates its own `ServiceHostFolders`). Test key: `Test:Value`.
  - `CreateBuilder_BuildsHostThatResolvesMediator_WhenPathsAreTemporary`: build, create a scope, `GetRequiredService<IMediator>()` is not null.
  - `CreateBuilder_UsesAppSettings_WhenMachineFileIsMissing`: appsettings `"app"` → `builder.Configuration["Test:Value"].ShouldBe("app")`.
  - `CreateBuilder_PrefersMachineFile_WhenBothFilesSetSameKey`: appsettings `"app"`, machine `"machine"` → `"machine"`.
  - `CreateBuilder_PrefersCommandLine_WhenMachineFileSetsSameKey`: machine `"machine"`, args `["--Test:Value=cli"]` → `"cli"`.
  - `CreateBuilder_RemovesConsoleArgumentFromConfiguration_WhenConsoleArgumentIsGiven`: args `["--console", "--Test:Value=cli", "--console"]` → `Test:Value` is `"cli"`, `builder.Configuration["console"]` is null, `RunModeOf(args)` is `ServiceRunMode.Console`; `RunModeOf([])` is `ServiceRunMode.Service`.
  - `CreateBuilder_IgnoresEnvironmentVariables_WhenVariableSetsSameKey`: appsettings `"app"`, process variable `Test__Value=env` (restore the previous value in `finally`) → `"app"`.
  - `CreateBuilder_IgnoresDotnetHostVariables_WhenEnvironmentAndContentRootAreSet`: `DOTNET_ENVIRONMENT=Development`, `DOTNET_CONTENTROOT=<another temp folder>` → `builder.Environment.EnvironmentName.ShouldBe("Production")`, `builder.Environment.ContentRootPath` equals `Paths.ContentRoot` (compare with `Path.TrimEndingDirectorySeparator`).
  - `CreateBuilder_UsesEnvironmentFromCommandLine_WhenEnvironmentArgumentIsGiven`: args `["--environment", "Development"]` → `"Development"`.
  - `CreateBuilder_UsesProductionEnvironment_WhenNoEnvironmentArgumentIsGiven` → `"Production"`.
  - `CreateBuilder_PrefersEnvironmentFile_WhenEnvironmentArgumentIsGiven`: appsettings `"app"`, `appsettings.Development.json` `"dev"`, args `["--environment", "Development"]` → `"dev"`; with machine `"machine"` added → `"machine"`.
  - `CreateBuilder_Throws_WhenMachineFileIsInvalidJson`: machine file text `{` → `Should.Throw<InvalidDataException>(...)` whose message contains `appsettings.machine.json`.
  - `CreateBuilder_SetsShutdownTimeoutToTenSeconds_WhenHostIsBuilt`: `host.Services.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout.ShouldBe(TimeSpan.FromSeconds(10))`.

- [ ] **Step 2: Run the tests and confirm they fail** (compile errors: `ServiceHostFactory` missing).
  Run: `dotnet test --project tests/integration/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj`
  Expected: build fails on the missing types.

- [ ] **Step 3: Implement `ServiceHostPaths`, `ServiceRunMode`, `ServiceHostFactory.CreateBuilder`, and the `ServiceBootstrap` steps.**
  - Filter `--console` out of `args`; read `environment` from the filtered args with `new ConfigurationBuilder().AddCommandLine(filtered).Build()["environment"]`, default `Environments.Production`.
  - `new HostApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true, Args = filtered, ContentRootPath = paths.ContentRoot, EnvironmentName = environment })`, then clear nothing else and add the four configuration sources from Global Constraints in order (`SetBasePath` is not needed for absolute paths; use `AddJsonFile(path, optional, reloadOnChange: false)`).
  - `builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = ...)`; when run mode is `Service`, `builder.Services.AddWindowsService(options => options.ServiceName = "GameOver")`.
  - `builder.Services.AddMediator(options => options.ServiceLifetime = ServiceLifetime.Scoped)` (spec decision 1: scoped as on the server), then `AddWindowsApplication().AddWindowsInfrastructure()`.
  - Keep each method within the `csharp-style.md` size limit; the environment lookup is its own private method of the factory.
  - If `IMediator` cannot be generated without a message type in the Windows assemblies, stop and ask the designer through the channel (spec, Left to the builder).

- [ ] **Step 4: Run the tests and confirm they pass.**
  Run: the command from Step 2. Expected: all `ServiceHostFactoryTests` pass.

- [ ] **Step 5: License check** (`docs/operations/local-development.md`, "Check dependency licenses"). Expected: no rows, exit code 0.

### Task 2: Logging (file, console, levels, lifecycle lines)

**Files:**
- Modify: `src/Directory.Packages.props` (`Serilog.Extensions.Logging`, `Serilog.Sinks.File`, `Serilog.Formatting.Compact`)
- Modify: `src/windows/GameOver.Windows.Service/GameOver.Windows.Service.csproj` (the three Serilog packages, `stbychkov.AutoLoggerMessage` with `PrivateAssets="all"`)
- Modify: `src/windows/GameOver.Windows.Service/Bootstrap/ServiceBootstrap.cs` (add `public HostApplicationBuilder AddServiceLogging(ServiceHostPaths paths, ServiceRunMode runMode)` to the `extension(HostApplicationBuilder builder)` block)
- Create: `src/windows/GameOver.Windows.Service/Hosting/ServiceLifecycleLogger.cs` (`internal sealed class ServiceLifecycleLogger : IHostedService`)
- Create: `src/windows/GameOver.Windows.Service/appsettings.json` (`Logging:LogLevel:Default` = `Information`, `Microsoft` = `Warning`, `Microsoft.Hosting.Lifetime` = `Warning`; copied to the output and publish folder)
- Modify: `src/windows/GameOver.Windows.Service/Bootstrap/ServiceHostFactory.cs` (call `AddServiceLogging`) and `ServiceBootstrap.AddServiceHost` (register the lifecycle logger, `Configure<ConsoleLifetimeOptions>(options => options.SuppressStatusMessages = true)`)
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/ServiceLoggingTests.cs`

**Interfaces:**
- Consumes: `ServiceHostFactory.CreateBuilder`, `ServiceHostFactory.RunModeOf`, `ServiceHostPaths`, `ServiceRunMode`, `ServiceHostFolders` (Task 1).
- Produces: `ServiceLifecycleLogger(ILogger<ServiceLifecycleLogger> logger, ServiceRunMode runMode)`; logs `"GameOver service started in {RunMode} mode."` on start and `"GameOver service stopping."` on stop at `Information`. `ServiceRunMode` is registered as a singleton instance.

- [ ] **Step 1: Write the failing tests** in `ServiceLoggingTests` (`[NonParallelizable]`; each test uses its own `ServiceHostFolders` whose `data\` folder does not exist; start with `await host.StartAsync(token)`, stop with `await host.StopAsync(token)`, then dispose the host before reading files so Serilog flushes).
  - `CreateBuilder_AddsConsoleLogger_WhenConsoleArgumentIsGiven`: `builder.Services` contains a descriptor with `ServiceType == typeof(ILoggerProvider)` and `ImplementationType == typeof(ConsoleLoggerProvider)`.
  - `CreateBuilder_AddsNoConsoleLogger_WhenConsoleArgumentIsMissing`: no such descriptor.
  - `StartAsync_WritesJsonLinesLogFile_WhenHostStartsAndStops`: exactly one file matches `service-*.log` in `LogsFolder`; every non-empty line parses with `JsonDocument.Parse`; one line has `@mt` equal to `"GameOver service started in {RunMode} mode."`.
  - `StartAsync_LogsNoUserOrMachineName_WhenHostStartsAndStops`: the file text contains neither `Environment.UserName` nor `Environment.MachineName` (`StringComparison.OrdinalIgnoreCase`).
  - `StartAsync_WritesLogs_WhenEnvironmentVariableDisablesLogging`: process variable `Logging__LogLevel__Default=None` (restored in `finally`) → the start line is still in the file.
  - `StopAsync_CompletesWithinTimeout_WhenBackgroundServiceObservesCancellation`: register a test-only `BackgroundService` that awaits `Task.Delay(Timeout.Infinite, stoppingToken)` (with the cancellation `catch` narrowed per `csharp-style.md`); start, then measure `StopAsync` with a `Stopwatch`: elapsed `< TimeSpan.FromSeconds(10)`.

- [ ] **Step 2: Run the tests and confirm they fail.**
  Run: `dotnet test --project tests/integration/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj`
  Expected: the console logger and log file tests fail (no provider, no file); the stop test may already pass.

- [ ] **Step 3: Implement `AddServiceLogging`.** Never call `ClearProviders()`: in service mode `AddWindowsService` adds the Event Log provider with its own Warning default (spec decision 7), and it must stay. `AddWindowsService` adds it only under the SCM, so no automated test can see it; Task 3's manual checklist covers service mode. `builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"))`; build the Serilog logger with `MinimumLevel.Verbose()` (filtering stays with `Microsoft.Extensions.Logging`) and the file sink parameters from Global Constraints; `builder.Logging.AddSerilog(logger, dispose: true)`; `builder.Logging.AddConsole()` only for `ServiceRunMode.Console`.

- [ ] **Step 4: Implement `ServiceLifecycleLogger`** and its registration (`AddHostedService<ServiceLifecycleLogger>()`, `AddSingleton(runMode)`), and suppress the console lifetime status messages.

- [ ] **Step 5: Run the tests and confirm they pass.** Run: the command from Step 2. Expected: all tests in the project pass.

- [ ] **Step 6: License check** as in Task 1. Expected: no rows, exit code 0.

### Task 3: Program entry point and manual service check

**Files:**
- Modify: `src/windows/GameOver.Windows.Service/Program.cs`

**Interfaces:**
- Consumes: `ServiceHostFactory.CreateBuilder`, `ServiceHostPaths.ForMachine()` (Task 1).

- [ ] **Step 1: Replace `Program.cs`** with: create the builder from `args` and `ServiceHostPaths.ForMachine()`, build, `await host.RunAsync()` (use `using var` for the host).

- [ ] **Step 2: Run the manual checklist** from the spec ("Manual checklist", 5 steps, in that order: publish, create and start, timed stop, delete, console run) in an elevated PowerShell. Expected: `RUNNING`, a `service-*.log` file in `%ProgramData%\GameOver\logs\`, stop under 10 seconds, the service is deleted, the console run logs to console and file, and Ctrl+C stops it. Write the measured stop time and the results into the PR description.

### Task 4: Documentation, rules, and backlog

**Files:**
- Modify: `docs/architecture/decisions/0014-clean-architecture-modules.md` (Windows client section)
- Modify: `docs/architecture/overview.md` (section 6.5)
- Modify: `docs/architecture/security-and-privacy.md` (section 3)
- Modify: `.agents/rules/windows-client.md`
- Modify: `.agents/rules/tests.md` ("Other test projects": `ServiceHostFolders`)
- Modify: `docs/operations/local-development.md` ("Run the Windows service")
- Modify: `docs/backlog/epics/E06-windows-service.md`, `docs/backlog/epics/E01-platform.md`

- [ ] **Step 1: ADR-0014.** Replace the bullet "Mediator on the client: default is the same as on the server; E06-F01-S01 decides and justifies any deviation (...)" with an "Update of 2026-12-18 (owner decision, E06-F01-S01)" paragraph carrying spec decision 1: Mediator for CQRS and the mediator pattern; `Mediator.Abstractions` in `Windows.Application`, `Mediator.SourceGenerator` only in `Windows.Service`; scoped lifetime; no pipeline behaviors until the client needs its own; the client never references server building blocks and shares no project with the server (self-contained); rejected alternatives. In the same section, change the Tests bullet so `GameOver.Windows.IntegrationTests` covers "Infrastructure and the service host composition, Windows".
- [ ] **Step 2: overview 6.5.** After the "Local storage" paragraph add the path table from spec decision 4 (as prose or a table) and one sentence on configuration sources (decision 5): no environment variables, data root not configurable.
- [ ] **Step 3: security-and-privacy section 3.** Add a row: bypass "Pre-create or edit `%ProgramData%\GameOver\` or `appsettings.machine.json` as a standard user"; mitigation "`%ProgramData%` lets users create folders they own; the service or installer takes ownership and resets the ACL (E06-F05-S01); the service reads no environment variables and its data root is not configurable"; MVP "Yes".
- [ ] **Step 4: `windows-client.md`.** Add two bullets: (1) every hosted or background service observes its stopping token and finishes within the 10-second shutdown timeout; (2) data root `%ProgramData%\GameOver` from `CommonApplicationData`, never configurable; configuration only from `appsettings.json`, `appsettings.{Environment}.json`, `appsettings.machine.json`, and the command line; never environment variables.
- [ ] **Step 5: `tests.md`.** Under "Other test projects" add `integration/GameOver.Windows.IntegrationTests/Hosting/ServiceHostFolders` (temporary content and data roots, settings file writers, `LogsFolder`).
- [ ] **Step 6: `local-development.md`.** "Run the Windows service": `dotnet run --project windows/GameOver.Windows.Service -- --console`; logs go to the console and `%ProgramData%\GameOver\logs\`; `--environment <name>` selects `appsettings.<name>.json`; environment variables are not read; E01-F03-S04 adds the dev config for the local API.
- [ ] **Step 7: Backlog.** E06-F01-S01: status `Done`, notes (Mediator decision in ADR-0014, path layout in overview 6.5, `--environment` and no environment variables, the folder pre-creation risk handed to E06-F05-S01). E06-F05-S01 notes: take ownership and reset the ACL of `%ProgramData%\GameOver\` because users can pre-create it. E01-F03-S04: change the acceptance criterion to "The service runs in console mode (`--console`, delivered by E06-F01-S01) with a dev config pointing to the local API; documented in `AGENTS.md` commands." and add a note that the dev config comes through `--environment Development` and `appsettings.Development.json`, or the machine file, because environment variables are not read. In the E01-F01-S05 notes, append to the sentence "E01-F03-S04 adds `--console` and updates the command" the words "(`--console` was delivered by E06-F01-S01 instead)". Add E06-F01-S03 after E06-F05-S01 in `E06-windows-service.md` and E01-F01-S07 after E01-F01-S06 in `E01-platform.md`, both with the exact text from the spec's "Backlog changes".

### Task 5: Verification

- [ ] **Step 1: Format.** `dotnet csharpier format .` then `dotnet csharpier check .` Expected: no changes reported by the check.
- [ ] **Step 2: Build.** `dotnet build windows.slnf` and `dotnet build linux.slnf` (from Windows, `linux.slnf` checks that `GameOver.Windows.Application` still builds for `net11.0`). Expected: 0 warnings, 0 errors.
- [ ] **Step 3: Tests.** `dotnet test --solution windows.slnf` and `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: all pass.
- [ ] **Step 4: Inspection gate.** `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings or errors.
- [ ] **Step 5: License check** once more on the final package set. Expected: no rows, exit code 0.

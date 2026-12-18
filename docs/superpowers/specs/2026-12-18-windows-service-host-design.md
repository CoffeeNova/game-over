# Windows service host (design)

Story: E06-F01-S01
Communication: branch `comm/e06-f01-s01`, file `communication.md`, script `.agents/scripts/story-comm.sh`

## Intent

`GameOver.Windows.Service` is a three-line skeleton today (`Host.CreateApplicationBuilder`, empty `AddWindowsApplication()` and `AddWindowsInfrastructure()`). This story turns it into the real host that every later Windows story builds on (session tracking, protected storage, agent launch, accounting, sync): a LocalSystem Windows service that also runs in a console, with rolling file logs, configuration with machine-level overrides, a graceful stop, and a composition that tests can build. It also settles Mediator on the client ([ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md), Windows client).

## Goals, non-goals, anti-goals

- Goal: the service runs under the Service Control Manager as LocalSystem and in a console with `--console`.
- Goal: rolling JSON-lines log files under `%ProgramData%\GameOver\logs\`, no personal data.
- Goal: configuration from `appsettings.json` next to the executable, overridden by `%ProgramData%\GameOver\appsettings.machine.json`, then by command-line arguments.
- Goal: the host stops within 10 seconds; composition has no static singletons and is built by tests with a temporary data folder.
- Goal: Mediator wired in the host; ADR-0014 records the decision.
- Non-goal: folder ACLs and SQLite (E06-F05-S01), service installation and recovery options (E06-F01-S02), dev config pointing to the local API (E01-F03-S04), session handling (E06-F02-S01), publishing mode (new spike story, see Backlog changes), pipeline behaviors for the client.
- Anti-goal: anything a standard user can change that redirects or disables the service's logs or configuration through a source the service trusts (environment variables, a configurable data root). Personal data in logs. A static `Log.Logger` or other static mutable state.

## Owner decisions (2026-12-18)

1. **Mediator on the client: yes, same as the server.** The reason is CQRS and the mediator pattern without custom dispatch code, not the pipeline behaviors. `GameOver.Windows.Application` references `Mediator.Abstractions`; `GameOver.Windows.Service` (composition root) references `Mediator.SourceGenerator` and calls `AddMediator()` with the scoped lifetime, as `GameOver.Host` does (lifetime: designer's call, same as the server, so hosted services create a scope per operation). No pipeline behaviors now; the client adds its own when it needs them. The client never references server building blocks and shares no project with the server: it is self-contained although it lives in this repository (a separate repository may make sense later). Rejected: no Mediator (direct use-case interfaces), and moving behaviors into a shared project.
2. **File logging: Serilog as an `ILogger` provider.** Packages `Serilog.Extensions.Logging`, `Serilog.Sinks.File`, `Serilog.Formatting.Compact` (Apache-2.0, on the [ADR-0011](../../architecture/decisions/0011-license-agpl.md) allowlist; the builder confirms with the license check). Code keeps calling `ILogger` extension methods with `stbychkov.AutoLoggerMessage` (`csharp-style.md`, Logging); Serilog is only the sink. Rejected: `NReco.Logging.File` (less used, JSON formatting would be ours), an own `ILoggerProvider` (rolling, thread safety, and file locking are easy to get wrong).
3. **Log file parameters:** `%ProgramData%\GameOver\logs\service-.log` (Serilog appends the date), roll daily and at 10 MB, keep 14 files, compact JSON lines (`CompactJsonFormatter`). Fixed constants in code, not configuration. In `--console` mode logs also go to the console.
4. **Paths:**

   | What | Path | Written by |
   |---|---|---|
   | Binaries, `appsettings.json` from the build | `%ProgramFiles%\GameOver\` (the executable's folder) | installer only |
   | Machine-level overrides | `%ProgramData%\GameOver\appsettings.machine.json` (optional) | administrator |
   | Logs | `%ProgramData%\GameOver\logs\` | service |
   | SQLite (E06-F05-S01) | under `%ProgramData%\GameOver\` | service |

   Reasons: per-user locations (`%LOCALAPPDATA%`) are writable by the child and belong to one profile, while the service is one per machine and serves several children; `Program Files` is writable only by administrators, which protects the binaries and the agent path check (overview 6.5). `%ProgramData%` is the machine-wide data folder ([Environment.SpecialFolder.CommonApplicationData](https://learn.microsoft.com/en-us/dotnet/api/system.environment.specialfolder)).
   - The data root comes from `Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)` plus `GameOver`, never a literal `C:\ProgramData`.
   - The data root is not configurable through configuration, so no configuration file can redirect logs or the database into an unprotected folder. Tests pass another root through the composition parameter.
5. **Configuration sources, in order:** `appsettings.json` (content root) → `appsettings.{Environment}.json` (content root, optional; designer's call, so that `--environment` selects a file E01-F03-S04 can ship) → `appsettings.machine.json` (data root, optional, reload off) → command-line arguments. All files load with reload off. No environment variables, no user secrets: environment variables are the easiest source for a user to influence and the service does not need them. This includes the host bootstrap configuration: the default `Host.CreateApplicationBuilder(args)` also reads `DOTNET_`-prefixed variables for the environment name and content root ([host configuration](https://learn.microsoft.com/en-us/dotnet/core/extensions/generic-host#host-configuration)), so the factory builds with explicit `HostApplicationBuilderSettings` (defaults disabled, `ContentRootPath` set, filtered `Args`) and adds the three sources itself (designer's call, follows from the anti-goal). The host environment is `Production` unless the command line sets `--environment`; E01-F03-S04 may use that for its dev config.
6. **Run modes:** without `--console` the host calls `builder.Services.AddWindowsService(...)` (the `HostApplicationBuilder` form; package `Microsoft.Extensions.Hosting.WindowsServices`, MIT) with service name `GameOver`; outside the SCM that call already falls back to console lifetime, but `--console` makes the choice explicit. With `--console` the host does not call it and adds the console logger. `--console` is removed from the arguments before they reach the command-line configuration provider. The content root is `AppContext.BaseDirectory` in both modes, because the SCM starts services with `System32` as the working directory.
7. **Event Log:** keep the Event Log provider that `AddWindowsService()` adds (default Warning and above in the Application log), so a failing file log at startup is still visible.
8. **Graceful stop:** `HostOptions.ShutdownTimeout` is 10 seconds. Serilog is flushed and closed when the host is disposed (`dispose: true`). A new line in `.agents/rules/windows-client.md`: every hosted or background service observes its `stoppingToken` (or the `StopAsync` token) and finishes within the shutdown timeout; the timeout only abandons work that ignores it.
9. **Composition:** `GameOver.Windows.Service` gets an `internal static` factory that takes the arguments and the paths (data root and content root) and returns the configured builder; `Program.cs` passes the real paths and runs it. The Serilog logger is created inside the composition and handed to `AddSerilog(logger, dispose: true)`; no global `Log.Logger`. Composition lives in the service's `Bootstrap/` folder, like `GameOver.Host/Bootstrap/HostBootstrap.cs` (`csharp-style.md`, Structure). Names as fixed in the plan: `ServiceHostFactory.CreateBuilder(string[] args, ServiceHostPaths paths)`, `ServiceBootstrap` steps, `ServiceHostPaths` a record with `DataRoot` and `ContentRoot`, plus a static `ServiceHostPaths.ForMachine()`.
10. **No personal data in logs:** no Serilog enrichers (no machine name, user name, SID, process user). Levels come from the standard `Logging:LogLevel` section in `appsettings.json`, wired explicitly because the builder disables defaults. The console lifetime's status messages are suppressed (`ConsoleLifetimeOptions.SuppressStatusMessages`), because they log the content root path, which in console mode and in tests lies under the user profile and contains the user name; instead a small hosted service logs one line when the service has started (with the run mode) and one when it stops (designer's call, follows from this decision).
11. **Native AOT is not enabled in this story.** What matters to the owner is that the PC needs no installed .NET runtime; Native AOT or self-contained single-file both give that. A spike story decides (see Backlog changes). This story adds no AOT or trim analyzers.

## Acceptance criteria and tests

Tests that need `GameOver.Windows.Service` go into `src/tests/integration/GameOver.Windows.IntegrationTests` (`net11.0-windows`, Windows only, no Docker): `GameOver.Windows.UnitTests` targets `net11.0` and cannot reference a `net11.0-windows` project. The test project gets a project reference to the service and the service gets `<InternalsVisibleTo Include="GameOver.Windows.IntegrationTests" />`. The tests build the host through the factory with a fresh temporary data root per test and delete it afterwards; none calls the SCM.

| Acceptance criterion | Test | Level |
|---|---|---|
| Generic host, unit-testable composition, Mediator wired | `CreateBuilder_BuildsHostThatResolvesMediator_WhenPathsAreTemporary` | integration (Windows) |
| Console mode with `--console` | `CreateBuilder_AddsConsoleLogger_WhenConsoleArgumentIsGiven`, `CreateBuilder_AddsNoConsoleLogger_WhenConsoleArgumentIsMissing` (inspect `ILoggerProvider` registrations, do not run). `AddWindowsService()` registers `WindowsServiceLifetime` only when the process really runs under the SCM, so a test cannot observe it; the manual checklist covers service mode. | integration (Windows) |
| `--environment` from the command line | `CreateBuilder_UsesEnvironmentFromCommandLine_WhenEnvironmentArgumentIsGiven`, `CreateBuilder_UsesProductionEnvironment_WhenNoEnvironmentArgumentIsGiven`, `CreateBuilder_PrefersEnvironmentFile_WhenEnvironmentArgumentIsGiven` | integration (Windows) |
| `--console` does not reach configuration | `CreateBuilder_RemovesConsoleArgumentFromConfiguration_WhenConsoleArgumentIsGiven` | integration (Windows) |
| `appsettings.json` plus machine overrides | `CreateBuilder_PrefersMachineFile_WhenBothFilesSetSameKey`, `CreateBuilder_UsesAppSettings_WhenMachineFileIsMissing`, `CreateBuilder_PrefersCommandLine_WhenMachineFileSetsSameKey` (test content root with its own `appsettings.json`) | integration (Windows) |
| No environment variable source | `CreateBuilder_IgnoresEnvironmentVariables_WhenVariableSetsSameKey` (set a process variable for one key in the test, restore it in teardown); `CreateBuilder_IgnoresDotnetHostVariables_WhenEnvironmentAndContentRootAreSet` (`DOTNET_ENVIRONMENT=Development` and `DOTNET_CONTENTROOT=<other folder>` leave the environment `Production` and the content root unchanged) | integration (Windows) |
| Rolling file logs in the data folder | `StartAsync_WritesJsonLinesLogFile_WhenHostStartsAndStops` (file under `<root>\logs\`, each line parses as JSON) | integration (Windows) |
| No personal data in logs | `StartAsync_LogsNoUserOrMachineName_WhenHostStartsAndStops` (file text contains neither `Environment.UserName` nor `Environment.MachineName`, ordinal ignore case) | integration (Windows) |
| Graceful stop within 10 seconds | `CreateBuilder_SetsShutdownTimeoutToTenSeconds_WhenHostIsBuilt`; `StopAsync_CompletesWithinTimeout_WhenBackgroundServiceObservesCancellation` (test-only `BackgroundService` that waits on its token) | integration (Windows) |
| LocalSystem service | Manual checklist below | manual |

Constants in assertions are literals (`10` seconds, `logs`, `appsettings.machine.json`), per `csharp-style.md`, Tests. The architecture and inspection tests must stay green.

### Manual checklist (run once on the developer's machine, elevated PowerShell)

1. `dotnet publish windows/GameOver.Windows.Service -c Release -o <folder>` from `src/`.
2. `sc.exe create GameOver binPath= "<folder>\GameOver.Windows.Service.exe" obj= LocalSystem`, then `sc.exe start GameOver`: state `RUNNING`; a log file appears in `%ProgramData%\GameOver\logs\`.
3. `Measure-Command { sc.exe stop GameOver; while ((Get-Service GameOver).Status -ne 'Stopped') { Start-Sleep -Milliseconds 100 } }`: under 10 seconds.
4. `sc.exe delete GameOver`.
5. `dotnet run --project windows/GameOver.Windows.Service -- --console`: logs on the console and in the file; Ctrl+C stops it.

The results go into the PR description. E06-F01-S02 automates installation.

## How to run (for this and later Windows stories)

- This story needs only the developer's machine: console mode and the manual checklist above. The service does nothing yet, so registering it is harmless.
- Docker cannot test the client: Windows containers have no interactive sessions, user logons, fast user switching, or session change notifications.
- From E06-F02-S01 on, a Windows 11 VM (Hyper-V, [Windows 11 Enterprise evaluation](https://www.microsoft.com/en-us/evalcenter/evaluate-windows-11-enterprise)) with two standard accounts and checkpoints is required. After E06-F04 the service should not be installed on a working machine.
- Console mode as an administrator is not LocalSystem: for example `WTSQueryUserToken` (E06-F08) needs `SeTcbPrivilege`, which only SYSTEM has. Such stories are checked with the installed service on the VM.

## Security notes

- `%ProgramData%` grants `BUILTIN\Users` the right to create subfolders and files, and `CREATOR OWNER` gets full control of what it creates (checked with `icacls C:\ProgramData` on a Windows 11 Enterprise machine on 2026-12-18). Until E06-F05-S01 applies its ACL, `%ProgramData%\GameOver\` and `appsettings.machine.json` are writable by any user who creates them first. A child could also create `%ProgramData%\GameOver\` before installation and own it. Therefore E06-F05-S01 (or the installer) must take ownership and reset the ACL, not only repair loosened entries. This story only records the risk; it does not set ACLs.
- The service reads no environment variables and has no configurable data root (decisions 4 and 5).

## Documentation changes

- ADR-0014, Windows client: replace "Mediator on the client: default is the same as on the server; E06-F01-S01 decides and justifies any deviation" with decision 1 (update of 2026-12-18, owner decision, E06-F01-S01), including the self-contained rule.
- `docs/architecture/overview.md` section 6.5: the path layout (decision 4) and the configuration sources (decision 5).
- `docs/architecture/security-and-privacy.md` section 3: the folder pre-creation risk from Security notes, mitigated in E06-F05-S01.
- `.agents/rules/windows-client.md`: the stopping-token rule (decision 8); the data root and configuration sources rule (decisions 4, 5) in one line.
- `docs/operations/local-development.md`, "Run the Windows service": `--console` exists now (`dotnet run --project windows/GameOver.Windows.Service -- --console`) and where the logs go; E01-F03-S04 adds the dev config.
- `.agents/rules/tests.md`: list any reusable Windows test helper the story adds (for example a temporary data root helper).
- No cost change, no new kind of child data.

## Backlog changes

- E06-F01-S01: status `Done`; notes record the Mediator decision link (ADR-0014), the path layout, and the folder pre-creation risk for E06-F05-S01.
- E01-F01-S05 notes: the sentence saying E01-F03-S04 adds `--console` gets "(delivered by E06-F01-S01 instead)".
- ADR-0014 Windows client, Tests bullet: `GameOver.Windows.IntegrationTests` covers Infrastructure and the service host composition.
- E06-F05-S01 notes: take ownership and reset the ACL of `%ProgramData%\GameOver\` (pre-created folder risk).
- E01-F03-S04: `--console` is delivered by E06-F01-S01; S04 adds only the dev config (it may use `--environment Development` or the machine file, since environment variables are not read).
- New story (owner decision), added after E06-F05-S01 in `docs/backlog/epics/E06-windows-service.md`:

  ```
  ### E06-F01-S03 Publishing spike: Native AOT or self-contained single-file
  Milestone: M2 | Status: Todo | Depends on: E06-F05-S01

  The PC must run the service and the agent without an installed .NET runtime. Decide between Native AOT and self-contained single-file publishing for each of the two executables.

  Acceptance criteria:
  - Service (with EF Core and SQLite from E06-F05-S01) and agent (Avalonia) are published both ways; the outcome per executable (works or the blocking error, size, startup time) is recorded.
  - The chosen mode per executable is recorded in an ADR and applied to the publish settings used by the install scripts.

  Notes: no installed runtime is the goal; startup time is secondary. EF Core under Native AOT is documented as experimental (precompiled queries); confirm the state for the EF Core version in use.
  ```

  Milestone M2 is the designer's call: it must finish before the installer (E12, M3) and does not block the M1 walking skeleton.

- New story (owner decision: deferred, not part of this story), added after E01-F01-S06 in `docs/backlog/epics/E01-platform.md`:

  ```
  ### E01-F01-S07 Package rules for Windows client layers
  Milestone: M2 | Status: Todo | Depends on: E06-F05-S01

  The architecture tests restrict packages only for server layers. Add the same kind of rules for the Windows client layers, so a package cannot land in the wrong layer.

  Acceptance criteria:
  - Architecture tests fail when `GameOver.Windows.Domain` references Mediator, EF Core, or any other framework package; when `GameOver.Windows.Application` references EF Core, SQLite, or `Mediator.SourceGenerator`; when any project other than `GameOver.Windows.Service` references `Mediator.SourceGenerator`.
  - Each rule has fixtures that break it on purpose; the ADR-0014 Enforcement section lists the new rules.

  Notes: written after E06-F05-S01 so the rules reflect the packages the client really uses (EF Core, SQLite, Serilog, Mediator).
  ```

  Milestone M2 is the designer's call, as for E06-F01-S03.

## Dependencies and approvals

| Item | Status |
|---|---|
| ADR-0014 update (Mediator on the client) | approved by the owner |
| New packages: `Mediator.Abstractions` and `Mediator.SourceGenerator` (already central, MIT), `Microsoft.Extensions.Hosting.WindowsServices` (MIT), `Serilog.Extensions.Logging`, `Serilog.Sinks.File`, `Serilog.Formatting.Compact` (Apache-2.0) | approved by the owner; license check by the builder |
| Rules change in `windows-client.md` | approved by the owner |
| New backlog story E06-F01-S03 | approved by the owner |
| New backlog story E01-F01-S07 (Windows package rules, deferred) | approved by the owner |
| New kind of child data | none |
| Hosting cost | none |

## Left to the builder

- How the tests inspect registrations (service descriptors of the built builder) and how the test content root gets its `appsettings.json` (copied test file or a temporary folder).
- The exact Serilog `outputTemplate` for the console, if any.
- If `Mediator.SourceGenerator` does not produce a resolvable `IMediator` while the Windows assemblies declare no message type, do not add a throwaway command to production code: ask the designer through the channel.

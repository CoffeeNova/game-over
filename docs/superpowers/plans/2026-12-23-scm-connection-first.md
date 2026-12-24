# SCM Connection First Implementation Plan

Story: E06-F01-S04

Communication: branch `comm/e06-f01-s04`, file `communication.md`, script `.agents/scripts/story-comm.sh`

**The channel is local to this PC.** The branch is not on GitHub. In every `story-comm.sh` call of the `implement-story` skill, replace `bash .agents/scripts/story-comm.sh <arguments>` with this command, run in PowerShell from the root of the clone or worktree. It points `origin` to the local repository for this one command and changes no configuration. Use Git Bash by its full path: plain `bash` in PowerShell is WSL here, which loses the arguments and has no Git identity.

```
& "$env:ProgramFiles\Git\bin\bash.exe" -c 'export GIT_CONFIG_COUNT=1 GIT_CONFIG_KEY_0="url.$(git rev-parse --path-format=absolute --git-common-dir).insteadOf" GIT_CONFIG_VALUE_0="$(git config remote.origin.url)"; exec bash .agents/scripts/story-comm.sh "$@"' _ <arguments>
```

For example `<arguments>` is `wait e06-f01-s04 developer 30`. For `send`, pipe the message body into the command.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every end of the Windows service that the SCM did not ask for is written to the Event Log and followed by a restart, from the first moment of the process.

**Architecture:** `ServiceConnection` (a `ServiceBase`) connects to the SCM before anything else. `ServiceRunner` then creates and runs the host and turns its end into exit code 0 with `STOPPED` or exit code 1 without it. `ServiceConnectionLifetime` passes stop requests and session notifications from the connection to the host.

**Tech Stack:** .NET 11, C# 15, `System.ServiceProcess.ServiceController` (already present through `Microsoft.Extensions.Hosting.WindowsServices`), NUnit, Shouldly, NSubstitute, `FakeLogger`, Hyper-V.

**Spec:** `docs/superpowers/specs/2026-12-23-scm-connection-first-design.md`

## Global Constraints

- Run `dotnet` commands from `src/`. Read `.agents/rules/csharp.md`, `csharp-style.md`, `windows-client.md`, and `tests.md` before writing code.
- Failure: exit code 1, one `Critical` record with the exception, `STOPPED` never reported. Requested stop or shutdown: exit code 0, `STOPPED` reported.
- Stop timeout: 10 seconds, one constant for the connection and `HostOptions.ShutdownTimeout`. Wait for `RUNNING` in the failure path: at most 5 seconds.
- RedirectionGuard stays the first statement of `Main`. The data root rule and the lock still run before the host is built.
- The SCM connection stays in `GameOver.Windows.Service`, without a port in `Application` (spec, decision 5).
- Service name `GameOver`, Event Log source `GameOver.Windows.Service`.
- `--console`, and a start by hand without the SCM, behave as today.
- No new package, no change to `dev-install.cs`, the architecture tests, or rule severities.
- No SID, account name, or other personal data in a log record.
- Outside `docs/superpowers/` nothing links to the spec or this plan. No em-dashes, no hard-wrapped Markdown.

## Review Focus

- The Event Log is full or refuses the entry: Windows must still restart the service, and a requested stop must still end (Task 4, `Run_ThrowsWithoutReportingStopped_WhenLoggerThrows`, `Run_ReportsStopped_WhenLoggerThrowsDuringRequestedStop`).
- An administrator stops the service while it is still starting: it stays stopped, without an error entry (Task 4, `Run_ReportsStopped_WhenStopIsRequestedDuringStart`).
- A hosted service throws while an administrator stops the service: logged, but no restart (Task 4, `Run_ReportsStopped_WhenHostFailsDuringRequestedStop`).
- The host hangs on a stop: the SCM gets `STOPPED` after the timeout (Task 2, `Stop_Returns_WhenEndIsNotReportedInTime`).
- The host ends by itself without any exception: this is a failure too (Task 4, `Run_ReturnsOne_WhenHostEndsWithoutRequest`).

## Files

| File | Responsibility |
|---|---|
| `src/windows/GameOver.Windows.Service/Hosting/IServiceConnection.cs`, `ServiceConnection.cs` | The connection to the SCM |
| `.../Hosting/ServiceConnectionLifetime.cs` | Stop requests and notifications into the host |
| `.../Hosting/ServiceRunner.cs` | Order of the start, exit code |
| `.../Hosting/ServiceStartup.cs`, `Program.cs`, `Bootstrap/WindowsServiceBootstrap.cs` (modify) | Composition |
| `.../Hosting/SessionAwareServiceLifetime.cs` (delete) | Replaced by the connection |
| `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/` | `FakeServiceConnection` and tests |
| `docs/operations/test-scenarios/windows-service-host.md` | Manual checklist |

---

### Task 1: Probe on the test VM

Do this before any code. Nothing here is committed.

**Files:** create (git-ignored) `.scratch/scm-probe/`: a `net11.0-windows` console project with a `ServiceBase` whose first argument selects the case.

- [ ] **Step 1: Prepare.** Follow `docs/operations/local-development.md`, "Windows test VM", Use: restore the checkpoint `clean` and start the VM. If someone else is using the VM (it is running), ask the owner first. Publish the probe with `-r win-x64 --self-contained`, copy it with PowerShell Direct, and register it as LocalSystem with the recovery settings of `ConfigureRecovery` in `deploy/windows/dev-install.cs`.
- [ ] **Step 2: Run the cases without a reboot after the registration**, 90 seconds each, and record state, process IDs, and the System log entries of `Service Control Manager`:

| Case | Expected |
|---|---|
| `after-running`: `OnStart` returns, 2 seconds later the process exits with code 1; `failureflag` 1 | restarted |
| the same with `failureflag` 0 | restarted |
| `in-start`: the process exits with code 1 inside `OnStart` | unknown, record it |
| `clean-stop`: `Stop()` with `ExitCode` 0 | not restarted |

- [ ] **Step 3: Decide.** `after-running` is not restarted: stop and ask on the channel (blocking). `in-start` is restarted too: leave `WaitUntilRunning` out of Tasks 2 and 4 with its tests, and report that on the channel (non-blocking). Keep the raw results for Task 6.

### Task 2: Connection to the service control manager

**Files:**
- Create: `src/windows/GameOver.Windows.Service/Hosting/IServiceConnection.cs`, `ServiceConnection.cs`
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/ServiceConnectionTests.cs`

**Interfaces:**
- Produces:

```csharp
internal interface IServiceConnection
{
    event EventHandler? SessionChanged;
    CancellationToken StopRequested { get; }
    Task Connect();
    void WaitUntilRunning();
    Task ReportStopped();
}

internal sealed class ServiceConnection : ServiceBase, IServiceConnection
{
    public ServiceConnection(string serviceName, TimeSpan stopTimeout);
}
```

- [ ] **Step 1: Write the failing tests.** Every test sets `AutoLog = false`, so an elevated run creates no Event Log source, and uses a random service name.

| Test | Act | Assertion |
|---|---|---|
| `Constructor_AcceptsSessionChangesAndShutdown_WhenConnectionIsCreated` | constructor | `CanHandleSessionChangeEvent` and `CanShutdown` are true |
| `Connect_Throws_WhenProcessWasNotStartedByServiceManager` | `Connect()` | `Should.ThrowAsync<InvalidOperationException>` |
| `Stop_RequestsStopAndWaits_WhenServiceIsStopped` | `Task.Run(connection.Stop)` | `StopRequested` is cancelled within 5 seconds and the stop task is not completed |
| `ReportStopped_ReleasesStop_WhenStopWasRequested` | `_ = connection.ReportStopped()` after a pending `Stop` | the stop task completes within 5 seconds (stop timeout 1 minute) |
| `Stop_Returns_WhenEndIsNotReportedInTime` | `Stop()` with a stop timeout of 50 ms | returns; `StopRequested` is cancelled |
| `WaitUntilRunning_Returns_WhenServiceIsNotInstalled` | `WaitUntilRunning()` | does not throw |

`ReportStopped` itself does not complete without a dispatcher, so the test does not await it. `OnSessionChange` and `OnShutdown` run only under the SCM: say so in one comment, as `SessionAwareServiceLifetimeTests` does today.

- [ ] **Step 2: Run them**, expect a build failure: `dotnet test --project tests/integration/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj --filter "FullyQualifiedName~ServiceConnectionTests"`. If the runner rejects `--filter`, use the filter option that `dotnet test --help` shows; the same holds for later tasks.
- [ ] **Step 3: Implement.**
  - `Connect` starts a background thread that runs `ServiceBase.Run(this)` and returns a task completed by `OnStart`. When `Run` returns or throws, an incomplete connect task gets `InvalidOperationException` or that exception, and the "dispatcher ended" task completes. Task sources use `RunContinuationsAsynchronously`.
  - `OnStop` and `OnShutdown` share one private method: cancel `StopRequested`, then wait for `ReportStopped`, at most `stopTimeout`.
  - `OnSessionChange` calls the base method and raises `SessionChanged` without data.
  - `ReportStopped` releases the wait and returns the "dispatcher ended" task.
  - `WaitUntilRunning` uses `ServiceController.WaitForStatus(ServiceControllerStatus.Running, 5 seconds)` and one `catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or System.ServiceProcess.TimeoutException)`, with a comment: the failure is already logged and the process ends with it either way.
- [ ] **Step 4: Run the tests**, expect PASS.

### Task 3: Host lifetime on the connection

**Files:**
- Create: `src/windows/GameOver.Windows.Service/Hosting/ServiceConnectionLifetime.cs`
- Modify: `src/windows/GameOver.Windows.Service/Bootstrap/WindowsServiceBootstrap.cs`, `Hosting/ServiceStartup.cs`
- Delete: `Hosting/SessionAwareServiceLifetime.cs`, `SessionAwareServiceLifetimeTests.cs`
- Test: create `Hosting/FakeServiceConnection.cs`, `Hosting/StartupFiles.cs`, `Hosting/ServiceConnectionLifetimeTests.cs`; modify `Hosting/ServiceStartupTests.cs`

**Interfaces:**
- Consumes: `IServiceConnection` (Task 2).
- Produces:
  - `internal sealed class ServiceConnectionLifetime : IHostLifetime` with constructor `(IServiceConnection connection, ISessionTracker tracker, IHostApplicationLifetime application)`.
  - In `WindowsServiceBootstrap`: `HostApplicationBuilder UseServiceConnection(IServiceConnection connection)` (extension on `HostApplicationBuilder`), `internal const string ServiceName`, `internal static readonly TimeSpan StopTimeout` (10 seconds, also used for `HostOptions.ShutdownTimeout`).
  - `ServiceStartup.CreateHost(string[] args, ServiceHostPaths paths, RedirectionGuardResult redirectionGuard, IFileSystem files, IServiceConnection? connection = null)`.
  - Test helper `FakeServiceConnection : IServiceConnection` with `List<string> Calls` (names of the called methods, in order; tests add their own entries), `Exception? ConnectFailure`, `void RequestStop()`, `void ChangeSession()`.
  - Test helper `StartupFiles`: the substituted `IFileSystem` that `ServiceStartupTests` sets up today, moved out so Task 4 uses it too. Constructor `(ServiceHostPaths paths)`; `IFileSystem Files` (data root is a verified directory by default), `string LockFile`, `void UseSecurity(FolderSecurity security)`.

- [ ] **Step 1: Move the file system setup** of `ServiceStartupTests` into `StartupFiles`, run `ServiceStartupTests`, expect PASS, then write the failing tests.

| Test | Assertion |
|---|---|
| `WaitForStartAsync_RefreshesTracker_WhenSessionChanges` | after `ChangeSession()` the tracker received `Refresh` once |
| `WaitForStartAsync_StopsApplication_WhenStopIsRequested` | after `RequestStop()` `StopApplication` was received |
| `WaitForStartAsync_StopsApplication_WhenStopWasRequestedBefore` | the same with `RequestStop()` in Arrange |
| `StopAsync_EndsRefreshing_WhenHostStops` | `ChangeSession()` after `StopAsync` causes no `Refresh`; `Calls` is empty |
| `CreateHost_UsesConnectionLifetime_WhenConnectionIsGiven` (`ServiceStartupTests`) | `IHostLifetime` of the host is a `ServiceConnectionLifetime` |
| `CreateHost_UsesNoConnectionLifetime_WhenConnectionIsMissing` (`ServiceStartupTests`) | it is not |

- [ ] **Step 2: Run them**, expect a build failure (filter `ServiceConnectionLifetimeTests|ServiceStartupTests`).
- [ ] **Step 3: Implement.** `UseServiceConnection` registers the instance as `IServiceConnection` and then `AddSingleton<IHostLifetime, ServiceConnectionLifetime>()`; `CreateHost` calls it after `CreateBuilder`, so it is the last registration and wins. `AddServiceLifetime` keeps only `AddWindowsService()`, which adds the Event Log provider; replace its comment accordingly. The data root rule, the lock, and their order stay unchanged.
- [ ] **Step 4: Run the tests**, expect PASS. The solution does not register a lifetime for the SCM between this task and Task 4, so do not install it in between.

### Task 4: Runner and program

**Files:**
- Create: `src/windows/GameOver.Windows.Service/Hosting/ServiceRunner.cs`
- Modify: `src/windows/GameOver.Windows.Service/Program.cs`, `Bootstrap/WindowsServiceBootstrap.cs`
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/ServiceRunnerTests.cs`

**Interfaces:**
- Consumes: everything from Tasks 2 and 3, `SingleInstanceHost`, `SingleInstanceLock.Acquire(IFileSystem, string)`.
- Produces: `internal static class ServiceRunner { public static Task<int> Run(IServiceConnection connection, Func<SingleInstanceHost> createHost, ILogger logger); }` and `WindowsServiceBootstrap.CreateStartupLoggerFactory()` returning an `ILoggerFactory` with only the Event Log provider, `SourceName` `GameOver.Windows.Service`.

- [ ] **Step 1: Write the failing tests** with `FakeServiceConnection` and `FakeLogger`. Two ways to create the host: the real `ServiceStartup.CreateHost` with `StartupFiles` (Task 3), and a small `HostApplicationBuilder` (`DisableDefaults = true`) with `UseServiceConnection`, a substituted `ISessionTracker`, and one test hosted service. Its `SingleInstanceLock` comes from a substituted `IFileSystem` whose handle adds `"Dispose"` to `Calls`.

"Failure" below means: result 1; exactly one `Critical` record with the named exception; `Calls` contains `WaitUntilRunning` and not `ReportStopped`. "Stopped" means: result 0; `Calls` contains `ReportStopped` and not `WaitUntilRunning`; no `Critical` record.

| Test | Arrange | Assertion |
|---|---|---|
| `Run_ConnectsBeforeCreatingHost_WhenServiceStarts` | `createHost` adds `"CreateHost"` and throws | `Calls` starts with `Connect`, `CreateHost` |
| `Run_CreatesNoHost_WhenConnectionFails` | `ConnectFailure` set | failure; `createHost` not called |
| `Run_ReturnsOne_WhenDataRootIsRejected` | real host, foreign owner | failure, message contains `foreign owner` |
| `Run_ReturnsOne_WhenAnotherInstanceHoldsTheLock` | real host, `OpenExclusively` returns null | failure, message `Another GameOver service instance is running.` |
| `Run_ReturnsOne_WhenMachineSettingsAreInvalid` | real host, machine file `{` | failure, `InvalidDataException` |
| `Run_ReturnsOne_WhenHostStartFails` | real host, `appsettings.json` is `{}` | failure, `OptionsValidationException` naming `Server:BaseUrl` |
| `Run_ReturnsOne_WhenBackgroundServiceThrows` | test host, `ExecuteAsync` yields, then throws `InvalidOperationException("boom")` | failure with that exception |
| `Run_ReturnsOne_WhenHostEndsWithoutRequest` | test host, hosted service calls `StopApplication` after the start | failure, exception is null |
| `Run_ThrowsWithoutReportingStopped_WhenLoggerThrows` | `createHost` throws, substituted `ILogger` (`IsEnabled` true) throws on `Log` | the logger's exception escapes; `Calls` contains `WaitUntilRunning` and not `ReportStopped` |
| `Run_ReportsStopped_WhenLoggerThrowsDuringRequestedStop` | test host, `StopAsync` throws, the same logger | the logger's exception escapes; `Calls` contains `ReportStopped` |
| `Run_ReportsStopped_WhenStopIsRequested` | test host, `RequestStop()` after it started | stopped; no record at all |
| `Run_ReportsStopped_WhenStopIsRequestedDuringStart` | test host, `StartAsync` calls `RequestStop()` and waits for its token | stopped; no record at all |
| `Run_ReportsStopped_WhenHostFailsDuringRequestedStop` | test host, `StopAsync` throws | stopped; one `Error` record with the exception |
| `Run_DisposesHostBeforeReporting_WhenHostEnds` (cases: requested stop, failure) | test host | `Dispose` is in `Calls` before `ReportStopped` or `WaitUntilRunning` |

- [ ] **Step 2: Run them**, expect a build failure (filter `ServiceRunnerTests`).
- [ ] **Step 3: Implement `ServiceRunner`** in the order of the spec, section `ServiceRunner`. A private method connects, creates, runs, and disposes the host and returns the exception or null. Its `catch (Exception)` gets `#pragma warning disable CA1031` with a reason that names ADR-0030, as in `src/server/host/GameOver.Host/Jobs/CleanupCommand.cs`; the caller logs the exception, so nothing is swallowed. A log call is not caught: `WaitUntilRunning` and `ReportStopped` run in a `finally` after it. Whether the stop was requested is read once, after the host was disposed. Messages: `Critical` "GameOver service ended unexpectedly.", `Error` "GameOver service failed while stopping.".
- [ ] **Step 4: Change `Program.cs`.** RedirectionGuard first. When `ServiceHostFactory.RunModeOf(args)` is `Service` and `WindowsServiceHelpers.IsWindowsService()`: create the startup logger factory and `new ServiceConnection(WindowsServiceBootstrap.ServiceName, WindowsServiceBootstrap.StopTimeout)`, and return the result of `ServiceRunner.Run`. Otherwise create the host without a connection, `RunAsync`, return 0.
- [ ] **Step 5: Run the whole project** `GameOver.Windows.IntegrationTests`, expect PASS (elevated tests are inconclusive without elevation). Start `--console --environment Development` from an elevated terminal if one is available, otherwise report it as not run.

### Task 5: Manual checklist on the test VM

**Files:**
- Create: `docs/operations/test-scenarios/windows-service-host.md`
- Modify: `docs/operations/test-scenarios/windows-sessions.md` (results only), `docs/operations/test-scenarios/e2e/README.md` (name the new checklist next to `windows-sessions.md`)

- [ ] **Step 1: Write the checklist** in the format of `windows-sessions.md` (preconditions, cases, results table with date, Windows build, commit, case, result) with the eight cases of the spec, section "Manual checklist", and the exact commands. Preconditions: checkpoint `clean`; a self-contained Release publish in `%ProgramFiles%\GameOver\service\`, registered with the `sc.exe` options of `dev-install.cs`; `appsettings.machine.json` with `Server:BaseUrl` `https://127.0.0.1:1`; restart cases without a reboot after the installation. Case 6 names the throwaway build in words, without its code.
- [ ] **Step 2: Run all cases** and record them. Expected for cases 2 to 6: a `Critical` entry of source `GameOver.Windows.Service` with the reason, and at least 4 restarts with new process IDs (after about 5, 5, 30, and 30 seconds). Record which System log IDs the SCM writes. A failing case is a defect to fix, not a result to accept.
- [ ] **Step 3: Repeat cases 1, 2, 3, 4, and 11 of `windows-sessions.md`** and add the rows to its results table.

### Task 6: Documentation and definition of done

**Files:**
- Modify: `docs/architecture/decisions/0030-windows-client-local-storage.md`, `docs/architecture/decisions/0014-clean-architecture-modules.md`, `docs/architecture/overview.md` (6.5), `.agents/rules/windows-client.md`, `.agents/rules/tests.md`, `docs/operations/local-development.md`, `docs/backlog/epics/E06-windows-service.md`

- [ ] **Step 1: ADR-0030.** Add the owner decision of 2026-12-23 to the date line. Decision 3: the order RedirectionGuard, SCM connection, data root rule, lock, host build, outcomes, host start with the migration first; the service ends normally only on a stop request or shutdown, every other end is logged and exits with code 1 without reporting `STOPPED`, and why (independent of the failure flag). Decision 4: a failed migration follows the same rule. Alternatives: approaches B and C of the spec with their reasons. Consequences: replace the manual check of 2026-12-21 with the results of Tasks 1 and 5; "running" is shown before the service is ready.
- [ ] **Step 2: Other documents.**
  - ADR-0014, Infrastructure calls, one new item (owner decision of 2026-12-23, E06-F01-S04): connecting the process to the SCM is hosting, not an infrastructure call of the application; it stays in `GameOver.Windows.Service` behind an internal interface and has no port in `Application`, because no use case needs it and the SCM calls the process from outside, as Kestrel does in `GameOver.Host`.
  - `overview.md` 6.5: one paragraph with the connection and the failure rule, linked to ADR-0030.
  - `windows-client.md`: the SCM connection comes before the data root rule; a hosted service lets an unexpected exception escape, never calls `Environment.Exit`, and never reports to the SCM.
  - `tests.md`: `Hosting/FakeServiceConnection`, `Hosting/StartupFiles`.
  - `local-development.md`, Install as a service: `install` can print "is running" although the service fails right after; the reason is in the Application log, source `GameOver.Windows.Service`.
  - `E06-windows-service.md`, E06-F01-S04: status `Done`; new criterion "A failure of the running service, for example an exception in a background task, is written to the Event Log and restarted the same way; a stop requested through Windows is never restarted."; notes rewritten to the new state with links to ADR-0030 and the checklist.
- [ ] **Step 3: Verify** from `src/` and read the output: `dotnet build GameOver.slnx`, `dotnet test --solution windows.slnf`, the architecture tests, `dotnet csharpier check .`, and the inspection gate `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. All pass with no warnings.
- [ ] **Step 4: Search** the repository outside `docs/superpowers/` for `SessionAwareServiceLifetime` and for links to the spec or plan: no match. Search the added lines for em-dashes: none. Delete `.scratch/scm-probe/` and turn the VM off.

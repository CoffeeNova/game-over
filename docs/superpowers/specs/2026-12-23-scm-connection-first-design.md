# Connect to the service control manager first: design

Story: E06-F01-S04
Communication: comm/e06-f01-s04

The channel is local to this PC. Every `story-comm.sh` call needs the environment prefix given in the plan header.

## Intent

When the service process ends because of a failure, screen time control is off until somebody notices. Windows can restart the service, but only when the process was connected to the service control manager (SCM) and the SCM sees a failure. Today the data root rule, the single-instance lock, and the host build run before the connection, so a failure there is never restarted (measured, ADR-0030, Consequences). A background task that throws later has a similar gap: the host stops cleanly and the SCM gets "stopped, exit code 0".

Rule after this story: **the service ends normally only when the SCM asked it to stop or the PC shuts down. Every other end is a failure, is written to the Event Log, and Windows restarts the service.**

Non-goals: detecting a hung process; telling the parent (E06-F01-S06); recovery settings of the MSI (E12); changing `dev-install.cs`; changing `--console` mode.

Anti-goals: a service stopped by an administrator that starts again by itself; a failure hidden because the Event Log could not be written; a hosted service that must remember to call `Environment.Exit`.

## Verified facts

- `WindowsServiceLifetime` connects in `WaitForStartAsync`, which the host calls from `StartAsync`, so the host must be built before the connection ([source](https://github.com/dotnet/runtime/blob/main/src/libraries/Microsoft.Extensions.Hosting.WindowsServices/src/WindowsServiceLifetime.cs)). Its `OnStart` returns at once, so the SCM already shows "running" before the hosted services start.
- Its `StopAsync` calls `ServiceBase.Stop()`, which reports `STOPPED` with `ExitCode`, 0 by default ([source](https://github.com/dotnet/runtime/blob/main/src/libraries/System.ServiceProcess.ServiceController/src/System/ServiceProcess/ServiceBase.cs)). Microsoft documents that an exception in a `BackgroundService` therefore causes no restart ([docs](https://learn.microsoft.com/en-us/dotnet/core/extensions/windows-service#service-recovery-options-and-net-backgroundservice-instances)).
- Recovery actions run when the process ends without reporting `STOPPED`. For `STOPPED` with a non-zero code they run only with the failure flag, and a change of that flag "takes effect the next time the system is started" ([docs](https://learn.microsoft.com/en-us/windows/win32/api/winsvc/ns-winsvc-service_failure_actions_flag)).
- `ServiceBase` reports `RUNNING` only after `OnStart` returns and after it wrote its own Event Log entry. It has no notification for that moment.
- `ServiceBase.Run` does not throw when the process was not started by the SCM: it returns after `StartServiceCtrlDispatcher` failed.
- Building the host reads `appsettings.machine.json` from the data root, so the data root rule cannot move into the host.
- `System.ServiceProcess.ServiceController` (`ServiceBase`, `ServiceController`) already comes with `Microsoft.Extensions.Hosting.WindowsServices`. No new package.

Not verified: that Windows restarts a process that exits with code 1 after `RUNNING`, and what it does when the process exits while still `START_PENDING`. The documentation says both are restarted; the probe below checks it first.

## Approaches

| Approach | Trade-off | Verdict |
|---|---|---|
| A. Connect, report "running" at once, then data root rule, lock, host. On a failure write the reason and exit with code 1 without reporting `STOPPED` | One path for a failure at start and later; the restart does not depend on the failure flag; Microsoft [recommends early "running"](https://learn.microsoft.com/en-us/windows/win32/services/service-servicemain-function) for autostart services; same status behavior as today. "Running" is shown before the service is ready | **Chosen by the owner** |
| B. Stay "starting" until the host has started; on a failure report `STOPPED` with an error code | Honest status, `dev-install.cs` sees a failed start. Depends on the failure flag; a migration of up to 5 minutes needs wait hints and can delay other services | Rejected |
| C. Move the checks into the current host | The host build reads the data root before the rule runs, and a failing host build stays outside the connection | Rejected |

## Decisions taken with the owner

1. Scope: the story also covers a failure of the running service, not only of the start. Reason: the effect for the child is the same, the same class changes, and the next stories add more background work.
2. Approach A.
3. The first plan step is a probe on the test VM, before production code.
4. A permanent error restarts the service about every 30 seconds with an Event Log entry each time. ADR-0030 already accepts this for the start.
5. The SCM connection stays in `GameOver.Windows.Service`, behind an interface internal to that project, without a port in `Application`. Reason: no use case needs the SCM, so a port would bring a hosting concern into the inner layer; the SCM calls the process from outside, as Kestrel does in `GameOver.Host`. Rejected: port in `Application` and adapter in `Infrastructure`, which follows the letter of ADR-0014 but not its purpose and needs a direct package reference. ADR-0014 gets a sentence about it.

## Design

All types are `internal` in `GameOver.Windows.Service/Hosting/`.

### `IServiceConnection` and `ServiceConnection`

```csharp
internal interface IServiceConnection
{
    event EventHandler? SessionChanged;
    CancellationToken StopRequested { get; }
    Task Connect();
    void WaitUntilRunning();
    Task ReportStopped();
}
```

`ServiceConnection : ServiceBase, IServiceConnection` is the only class that talks to the SCM. It replaces `SessionAwareServiceLifetime`, which is deleted. It stays in the Service project like its predecessor (decision 5).

- Constructor: service name, `CanShutdown = true`, `CanHandleSessionChangeEvent = true`.
- `Connect` runs `ServiceBase.Run(this)` on a background thread and completes when `OnStart` is called. It fails with `InvalidOperationException` when the dispatcher returns without a start, and with the dispatcher's exception when it throws.
- `OnSessionChange` raises `SessionChanged` for every reason. Reason and session ID stay unused (ADR-0005).
- `OnStop` and `OnShutdown` cancel `StopRequested`, then wait until `ReportStopped` is called, at most `StopTimeout` (10 seconds, the same constant as the host's `ShutdownTimeout`). Then `ServiceBase` reports `STOPPED` with code 0.
- `ReportStopped` releases that wait and completes when the dispatcher has ended. It is called only after a stop request.
- `WaitUntilRunning` waits with `ServiceController.WaitForStatus` until the SCM shows `RUNNING`, at most 5 seconds. A timeout or a failing query does not stop the failure path. Only the failure path calls it, so a normal start is not delayed. Reason: the data root rule can fail within milliseconds, before `ServiceBase` has reported `RUNNING`.

### `ServiceRunner`

`static Task<int> Run(IServiceConnection connection, Func<SingleInstanceHost> createHost, ILogger logger)`, the exit code is the result:

1. `Connect`.
2. Create the host and run it until it ends. Dispose the host, which flushes the file log and releases `service.lock`, before anything is reported to the SCM.
3. Stop was requested: `ReportStopped`, return 0. An exception on this path is logged as `Error`, except the `OperationCanceledException` of a stop during the start. It never turns a requested stop into a failure, otherwise Windows would restart a service an administrator stopped.
4. Stop was not requested, with or without an exception: log `Critical` with the exception, `WaitUntilRunning`, return 1 without reporting `STOPPED`.

Catching every exception here is allowed as the top-level boundary of the process (`CA1031` suppressed with that reason, as in `CleanupCommand`). A log call that throws is not caught: `WaitUntilRunning` or `ReportStopped` still runs (`finally`), then the exception leaves `Main`. On the failure path the process then crashes without reporting `STOPPED`, so Windows restarts it as well; on a requested stop `STOPPED` was already reported.

Accepted race: a stop request that arrives after step 4 has begun ends in a restart.

### `ServiceConnectionLifetime : IHostLifetime`

Connects the host to the existing connection. Constructor: `IServiceConnection`, `ISessionTracker`, `IHostApplicationLifetime`.

- `WaitForStartAsync`: subscribes `ISessionTracker.Refresh` to `SessionChanged`, registers `StopApplication` on `StopRequested`, and returns. A stop requested before or during the start therefore cancels the start.
- `StopAsync`: unsubscribes. It reports nothing to the SCM.

Notifications before the subscription are dropped. No state is lost: `SessionMonitor` reads the full state after it.

### Composition

- `Program.cs`: RedirectionGuard stays the first statement. In service mode under the SCM (`RunModeOf(args)` is `Service` and `WindowsServiceHelpers.IsWindowsService()`), it runs `ServiceRunner`. Otherwise it creates and runs the host as today, exceptions included.
- `ServiceStartup.CreateHost` gets an optional `IServiceConnection`. When present, `WindowsServiceBootstrap` registers the instance and `ServiceConnectionLifetime` as the last `IHostLifetime`. `AddWindowsService` stays, because it adds the Event Log provider; its own lifetime is never resolved.
- The logger of `ServiceRunner` exists before the host: a `LoggerFactory` with only the Event Log provider and the source `GameOver.Windows.Service`, the source the host already uses and `dev-install.cs uninstall` removes. There is no file log for a failure before the host is built, because the data root is not trusted then.

Start order, replacing ADR-0030 decision 3: RedirectionGuard, SCM connection, data root rule, single-instance lock, host build, outcomes logged, host start with the migration first.

### Privacy

The Event Log entry carries the exception, which can contain paths below `%ProgramFiles%\GameOver\`, never SIDs or account names. No new kind of data, nothing leaves the PC.

## Acceptance criteria and tests

| Criterion | Proof | Level |
|---|---|---|
| Connects before the data root rule, the lock, and the host build | `ServiceRunner` calls `Connect` before `createHost`; `createHost` is not called when `Connect` fails | integration |
| A failure in one of these steps: exit code 1, reason logged, `STOPPED` not reported | `createHost` throws (rejected data root, held lock, invalid `appsettings.machine.json`) | integration |
| A failure of the host start | real host with a missing `Server:BaseUrl` | integration |
| A failure while running (new criterion) | real host with a throwing `BackgroundService`; a host that ends without a request and without an exception | integration |
| The host is disposed before the end is reported | order test for both paths | integration |
| A requested stop ends with code 0 and `STOPPED` | stop while running; stop during the start; exception during a requested stop is logged and still ends with 0 | integration |
| A failing Event Log prevents neither the restart nor a requested stop | logger that throws, on both paths | integration |
| Stop and shutdown signal the request and wait for the end, at most the timeout | `ServiceBase.Stop()` on the connection without an SCM | integration |
| `Connect` fails when the process was not started by the SCM | real `ServiceConnection` in the test process | integration |
| Session notifications still refresh the tracker, and no longer after the stop | `ServiceConnectionLifetime` with substitutes | integration |
| `--console` is unchanged | existing host tests; manual start | integration, manual |
| Windows restarts the service, the reason is in the Event Log | checklist on the test VM | manual |

All automated tests are in `GameOver.Windows.IntegrationTests` by the exception in the test rules: the classes are in `GameOver.Windows.Service`. No endpoint exists, so cross-family tests do not apply. The negative security case is that a rejected data root still builds no host and takes no lock; the existing `ServiceStartupTests` keep proving it.

### Probe before implementation

A throwaway service on the test VM, not committed, registered with the recovery settings of `dev-install.cs`:

| Case | Expected |
|---|---|
| Exit code 1 after `RUNNING`, failure flag on and off | restarted in both |
| Exit code 1 from inside `OnStart`, before `RUNNING` | not known; record it |
| `STOPPED` with code 0 | not restarted |

If the first case is not restarted, the design does not hold: stop and ask on the channel. If the second case is restarted as well, drop `WaitUntilRunning` from the design and report it on the channel as a non-blocking message.

### Manual checklist

New file `docs/operations/test-scenarios/windows-service-host.md`, format like `windows-sessions.md`, with a results table. Restart cases run right after an installation without a reboot. Cases:

1. Normal start; `sc stop` ends with exit code 0 and no restart within 60 seconds.
2. `service.lock` held by another process: entry with the reason, restarted at least 4 times; after the release the service runs without help.
3. An additional account in the data root permissions: the same, with the reason "permissions changed"; works again after the permission is removed.
4. Invalid `appsettings.machine.json`: the same.
5. A `gameover.db` that is not a database: failure after the host was built, restarted.
6. A background task that throws one minute after the start (throwaway build, not committed): restarted.
7. Restart of the PC: the service starts, and the shutdown wrote no `Critical` entry.
8. The Event Log entries of all cases contain no SID and no account name.

Cases 1 to 4 and 11 of `windows-sessions.md` are repeated, because the class that receives the notifications changed.

## Documentation

- ADR-0030 (update): decision 3 with the new order and the rule that an end without a stop request is a failure; decision 4, how a failed migration is restarted; Alternatives, approaches B and C; Consequences, the manual check of 2026-12-21 replaced by the probe and checklist results, and "running" shown before the service is ready.
- ADR-0014 (update), Infrastructure calls: connecting the process to the SCM is hosting; it stays in `GameOver.Windows.Service` and has no port in `Application`, with the reason of decision 5.
- `overview.md` 6.5: connection first, and the failure rule.
- `.agents/rules/windows-client.md`: the start order; a hosted service lets an unexpected exception escape and never calls `Environment.Exit` or reports to the SCM.
- `local-development.md`: `install` can print "is running" although the service fails right after; where to read the reason.
- `E06-windows-service.md`: the new criterion, notes, and status.
- `docs/operations/test-scenarios/e2e/README.md`: name the new checklist next to `windows-sessions.md`.

## Approvals

| Item | State |
|---|---|
| New acceptance criterion: a failure of the running service is restarted too | approved |
| Approach A | approved |
| Update of ADR-0030 | approved |
| Update of ADR-0014, Infrastructure calls (decision 5) | approved |
| New rule in `.agents/rules/windows-client.md` | approved |
| New dependency, new child data, hosting cost, API change | none |

## Left to the builder

Private helpers, exact log wording, and test names within the rules. The names of the new types are the designer's call.

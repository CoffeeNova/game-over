# Agent Launch and Supervision Implementation Plan

Story: E06-F08-S01
Communication: branch `comm/e06-f08-s01`, file `communication.md`, script `.agents/scripts/story-comm.sh`. The channel is local: use the command in the spec, section "Channel command".

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The Windows service starts the agent in every signed-in session, restarts it with backoff, and ends it with the session or the service.

**Architecture:** `AgentSupervisor` (Application) follows `ISessionTracker.Watch` and runs one supervision task per sign-in over the port `IAgentProcesses`. `WindowsAgentProcesses` (Infrastructure) holds the native calls. The hosted service `AgentSupervision` (Service) runs the supervisor in service mode only.

**Tech Stack:** .NET 11, C# 15, `LibraryImport`, NUnit, Shouldly, NSubstitute, `FakeTimeProvider`.

**Spec:** `docs/superpowers/specs/2026-12-23-agent-launch-design.md`

## Global Constraints

- Work in the worktree `E:\Repository\game-over-worktrees\E06-F08-S01`, branch `feat/e06-f08-s01-agent-launch`. Run `dotnet` from `src/`.
- Read `.agents/rules/csharp.md`, `csharp-style.md`, `windows-client.md`, and `tests.md` first.
- Restart delays: 1, 2, 5, 10 seconds, then always 10. Reset after a run of 60 seconds or longer.
- Wait for an ended agent: at most 5 seconds.
- Logs carry the session number, delays, counts, step, and Win32 error only. Never a SID, name, path, command line, or environment value.
- Native functions are `private` members of the adapter, `LibraryImport`, every return value checked.
- No new package in the solution.
- Keep edits in `WindowsServiceBootstrap.cs`, `windows-client.md`, and overview section 6.5 small: E06-F01-S04 changes them too.

## Review Focus

- A user signs out while a restart delay is running: no agent is started afterwards (Task 2).
- Windows gives a session number to another user between two reads: the old agent ends and the new user gets one (Task 2).
- One session cannot start its agent: agents of the other sessions are not affected (Task 2).
- The agent file is missing for an hour: one warning, not one every 10 seconds (Task 2).
- A leftover process exits while it is being examined: it is not reported as a failure (Task 3).

---

### Task 1: Port and restart backoff

**Files:**
- Create in `src/windows/GameOver.Windows.Application/Agents/`: `IAgentProcesses.cs`, `IAgentProcess.cs`, `AgentExecutable.cs`, `RestartBackoff.cs`
- Test: `src/tests/unit/GameOver.Windows.UnitTests/Agents/RestartBackoffTests.cs`

**Interfaces (produced):**

```csharp
public sealed record AgentExecutable(string Path);

public sealed record AgentStarted(IAgentProcess Process);
public sealed record SessionWithoutUser;
public enum AgentStartStep { ReadUserToken, CreateEnvironment, CreateProcess }
public sealed record AgentStartFailedError(AgentStartStep Step, int Win32Error);
public union StartAgentResult(AgentStarted, SessionWithoutUser, AgentStartFailedError);

public sealed record EndedAgents(int Ended, int Failed);

public interface IAgentProcesses
{
    StartAgentResult Start(string executable, int sessionId);

    // Every process that runs exactly this executable, in all sessions.
    Task<EndedAgents> EndAll(string executable, CancellationToken cancellationToken);
}

public interface IAgentProcess : IDisposable
{
    Task WaitForExit(CancellationToken cancellationToken);
    void End();
}

internal sealed class RestartBackoff
{
    public TimeSpan Next(TimeSpan runTime);
}
```

The result records, the enum, and `EndedAgents` live in `IAgentProcesses.cs`, as `IWindowsSessions.cs` does it.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test]
public void Next_ReturnsGrowingDelays_WhenRunsAreShort()
{
    // Act
    var delays = Enumerable.Range(0, 6).Select(_ => _backoff.Next(TimeSpan.Zero).TotalSeconds).ToList();

    // Assert
    delays.ShouldBe([1, 2, 5, 10, 10, 10]);
}

[TestCase(59, 5)]
[TestCase(60, 1)]
public void Next_StartsAgainOnlyAfterStableRun_WhenRunTimeIsNearLimit(int runSeconds, int expectedSeconds)
{
    // Arrange
    _backoff.Next(TimeSpan.Zero);
    _backoff.Next(TimeSpan.Zero);

    // Act
    var delay = _backoff.Next(TimeSpan.FromSeconds(runSeconds));

    // Assert
    delay.ShouldBe(TimeSpan.FromSeconds(expectedSeconds));
}

[Test]
public void Next_ReturnsTwoSeconds_WhenShortRunFollowsStableRun()
// Arrange: Next(0), Next(0), Next(60 s). Act: Next(0). Assert: 2 seconds.
```

- [ ] **Step 2:** Run `dotnet test --project tests/unit/GameOver.Windows.UnitTests/GameOver.Windows.UnitTests.csproj`. Expected: build failure, `RestartBackoff` missing.
- [ ] **Step 3:** Add the port files and `RestartBackoff` with the signatures above.
- [ ] **Step 4:** Run the same command. Expected: PASS.

### Task 2: Supervisor

**Files:**
- Create in `src/windows/GameOver.Windows.Application/Agents/`: `IAgentSupervisor.cs`, `AgentSupervisor.cs`
- Modify: `src/tests/unit/GameOver.Windows.UnitTests/GameOver.Windows.UnitTests.csproj` (`Microsoft.Extensions.TimeProvider.Testing`)
- Create in `src/tests/unit/GameOver.Windows.UnitTests/Agents/`: `FakeAgentProcesses.cs`, `RecordingTimeProvider.cs`, `SupervisorFixture.cs`, `AgentSupervisorTests.cs`, `AgentSupervisorLogTests.cs`

**Interfaces:**
- Consumes: Task 1; `ISessionTracker.Watch(CancellationToken)`; `UserSession(int SessionId, string UserSid, bool IsActiveConsole, bool IsLocked)`.
- Produces:

```csharp
public interface IAgentSupervisor
{
    /// <summary>Runs until cancelled, then ends every agent it started.</summary>
    Task Run(CancellationToken cancellationToken);
}

internal sealed class AgentSupervisor : IAgentSupervisor
{
    public AgentSupervisor(
        ISessionTracker sessions, IAgentProcesses processes, AgentExecutable executable,
        TimeProvider time, ILogger<AgentSupervisor> logger);
}
```

**How `Run` works** (decided here, because the obvious version loses failures):

1. Await `EndAll`, log its counts, then subscribe to `Watch`.
2. Keep a dictionary from `(SessionId, UserSid)` to the running supervision (its task and its cancellation source). For every state: cancel and await the supervisions whose key is gone, then start one for each new key. Awaiting before starting keeps one agent at a time in a reused session.
3. All supervisions and the `Watch` loop share one linked cancellation source. A supervision that ends with an exception cancels this source, so the `Watch` loop ends too. `Run` then awaits every supervision and the exception leaves `Run`. When only the caller's token was cancelled, `Run` returns normally.
4. One supervision loops: start, wait for exit, measure the run with `GetTimestamp`/`GetElapsedTime`, take `RestartBackoff.Next`, wait. A failed start and `SessionWithoutUser` count as a zero run. A successful start logs an Information line with the session number, an exit logs one with the session number and the delay, a failed start logs only the warning of its series, and `SessionWithoutUser` logs nothing. Create the delay task (`Task.Delay(delay, _time, token)`) before writing the exit line.
5. When it is cancelled with a running agent: `End()`, wait for the exit at most 5 seconds (`WaitAsync` with the `TimeProvider`), log a warning on timeout, `Dispose()`. A process is disposed on every path.

**Test helpers:**

- `FakeAgentProcesses : IAgentProcesses`: records `Starts` (session numbers) and `Calls` (`"EndAll"`, `"Start 1"`) in order; `Fail(sessionId, error)`, `Recover(sessionId)`, and `Throw(sessionId, exception)` script the next starts; `WaitForStart()` returns the next `FakeAgentProcess` (limit 5 seconds). `FakeAgentProcess` has `Exit()`, `IgnoreEnd()`, `IsEnded`, `IsDisposed`; `End()` completes the exit unless `IgnoreEnd()` was called.
- `RecordingTimeProvider : FakeTimeProvider`: overrides `CreateTimer`, calls the base first, then records the due time; `WaitForDelay()` returns the next recorded due time (limit 5 seconds). This removes the race between creating a delay and advancing the clock.
- `SupervisorFixture`: a `SessionTracker` from the existing `TrackerFixture`, the two fakes, a `FakeLogger<AgentSupervisor>`; `Start()` runs `Run` and keeps its task, `Stop()` cancels and awaits it, `DisposeAsync` stops it if it still runs.

- [ ] **Step 1: Write the failing tests.** Behavior tests in `AgentSupervisorTests`, sessions from `TestSessions` (`ChildA` is session 1, `ChildB` session 2):

| Test | Assertions |
|---|---|
| `Run_EndsLeftoversFirst_WhenServiceStarts` | `Calls` starts with `EndAll`, then `Start 1`; `EndAll` got the configured path |
| `Run_StartsAgentInEachSession_WhenTwoUsersAreSignedIn` | `Starts` is `[1, 2]` in any order |
| `Run_StartsAgent_WhenUserSignsInLater` | first no start; after `Read(ChildA())` one start in session 1 |
| `Run_KeepsAgent_WhenOnlyLockAndConsoleStateChange` | read A unlocked, then A locked and not on the console, then A plus B; after the start in session 2, session 1 was started once and its agent is not ended |
| `Run_RestartsWithGrowingDelays_WhenAgentKeepsExiting` | six exits; delays `[1, 2, 5, 10, 10, 10]` seconds |
| `Run_DoesNotRestartEarly_WhenDelayIsNotOver` | after the exit advance 999 ms: one start; advance 1 ms: second start |
| `Run_RestartsAfterOneSecond_WhenAgentRanForSixtySeconds` | exit three times, then advance 60 s, then exit: delay 1 second |
| `Run_RetriesWithGrowingDelays_WhenStartFails` | failure `(CreateProcess, 2)` three times: delays `[1, 2, 5]`; after `Recover` the agent starts |
| `Run_RetriesStart_WhenSessionHasNoUser` | `SessionWithoutUser`: delay 1 second, then a new start |
| `Run_StartsOtherSession_WhenOneSessionFails` | session 1 fails, session 2 has a running agent that is not ended |
| `Run_EndsAgent_WhenSessionEnds` | agent of session 1 `IsEnded` and `IsDisposed`, agent of session 2 not |
| `Run_DoesNotRestart_WhenSessionEndsDuringDelay` | exit A, wait for the delay, read only B, wait for B's start, advance 1 minute: session 1 was started once |
| `Run_ReplacesAgent_WhenSessionNumberIsReusedByAnotherUser` | session 1 changes from `SidA` to `SidB` in one read: first agent ended before the second `Start 1` |
| `Run_EndsAllAgentsAndReturns_WhenCancelled` | both agents ended and disposed; the task completed successfully |
| `Run_ReturnsAfterFiveSeconds_WhenAgentIgnoresEnd` | `IgnoreEnd()`, cancel, wait for the 5 second timer, advance 5 seconds: `Run` completes |
| `Run_Throws_WhenSupervisionOfOneSessionThrows` | `Throw(1, new InvalidOperationException("boom"))` with B running: `Run` throws that exception and B's agent is ended |

Log tests in `AgentSupervisorLogTests`:

| Test | Assertions |
|---|---|
| `Run_WarnsOncePerSeries_WhenSameStartErrorRepeats` | errors 2, 2, 2, 5, then success, then 2: three warnings after 2, 5, and 2, each with step and error |
| `Run_LogsNothing_WhenSessionHasNoUser` | no record at any level after two such starts |
| `Run_LogsStartAndExit_WhenAgentStartsAndExits` | one Information record for the start with session 1, one for the exit with session 1 and the delay |
| `Run_LogsLeftovers_WhenSomeWereEnded` | `EndedAgents(2, 1)`: one Information with 2, one Warning with 1 |
| `Run_LogsNoLeftovers_WhenNoneWereFound` | `EndedAgents(0, 0)`: no such record |
| `Run_LogsNoSid_WhenAgentStartsFailsAndEnds` | after a start, an exit, a failure, and a session end no log text contains `S-1-` |

- [ ] **Step 2:** Run the unit test project. Expected: build failure, `AgentSupervisor` missing.
- [ ] **Step 3:** Implement `AgentSupervisor` as described. Do not register it yet: the host validates every registration when it is built, and the adapter and `AgentExecutable` come in Tasks 3 and 4.
- [ ] **Step 4:** Run the unit test project five times. Expected: PASS every time; a single failure means a race in a helper.

### Task 3: Windows adapter

**Files:**
- Create in `src/windows/GameOver.Windows.Infrastructure/Agents/`: `WindowsAgentProcesses.cs`, `WindowsAgentProcess.cs`
- Modify: `src/windows/GameOver.Windows.Infrastructure/Bootstrap/WindowsInfrastructureBootstrap.cs` (`services.AddSingleton<IAgentProcesses, WindowsAgentProcesses>()`)
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Agents/WindowsAgentProcessesTests.cs`

**Interfaces:** consumes the port of Task 1; produces its implementation, both classes `internal sealed`.

**Native calls and their values:**

- `WTSQueryUserToken` (`wtsapi32.dll`): error 1008 gives `SessionWithoutUser`; any other error `AgentStartFailedError(ReadUserToken, error)`. Its primary token goes straight to `CreateProcessAsUserW`.
- `CreateEnvironmentBlock` (`userenv.dll`) with the token and `inherit: false`; `DestroyEnvironmentBlock` in `finally`.
- `CreateProcessAsUserW` (`advapi32.dll`): application name is the full path, command line null, `bInheritHandles` false, creation flag `CREATE_UNICODE_ENVIRONMENT` (`0x00000400`), working directory is the folder of the executable, `STARTUPINFO.lpDesktop` is `winsta0\default` and `cb` is set. Close the thread handle at once.
- `WindowsAgentProcess` keeps the process handle from `CreateProcessAsUserW` in a `SafeProcessHandle` and never opens the process again by its ID: that handle has full access, while [a later open may be refused](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-createprocessasuserw). `WaitForExit` waits on it through a registered thread pool wait, not a blocked thread. `End` is `TerminateProcess`; when it fails because the process has already exited, that is success, and any other failure is a `Win32Exception`.

**`EndAll`:** `Process.GetProcessesByName` with the file name without extension, then compare `MainModule.FileName` with the given path, ignoring case. Kill only an exact match and wait up to 5 seconds for its exit. A process that has already exited counts as nothing. One whose path cannot be read, that cannot be ended, or that does not exit in time counts as `Failed`. Dispose every `Process`.

- [ ] **Step 1: Write the failing tests.** The harmless executable is a copy of `%SystemRoot%\System32\cmd.exe` named `GameOver.TestAgent.exe` in a `TempFolder`, started with redirected standard input so that it stays alive:

| Test | Assertions |
|---|---|
| `Start_ReturnsStartFailed_WhenProcessIsNotLocalSystem` | own session number: `AgentStartFailedError(ReadUserToken, 1314)`; `Assume` that the test does not run as SYSTEM and not in session 0 |
| `EndAll_EndsOnlyExactPath_WhenCopyRunsFromAnotherFolder` | two folders, one process each: result `EndedAgents(1, 0)`, the first has exited, the second runs |
| `EndAll_EndsAgent_WhenPathDiffersOnlyInCase` | upper-case path: `EndedAgents(1, 0)` |
| `EndAll_ReturnsZero_WhenNoAgentRuns` | `EndedAgents(0, 0)` |

- [ ] **Step 2:** Run `dotnet test --project tests/integration/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj`. Expected: build failure, `WindowsAgentProcesses` missing.
- [ ] **Step 3:** Implement and register the adapter.
- [ ] **Step 4:** Run the same command. Expected: PASS (tests in category `Elevated` are inconclusive without elevation).

The successful start cannot be tested automatically; Task 5 covers it on the VM.

### Task 4: Host wiring

**Files:**
- Modify: `src/windows/GameOver.Windows.Service/Hosting/ServiceHostPaths.cs`
- Create: `src/windows/GameOver.Windows.Service/Hosting/AgentSupervision.cs`
- Modify: `src/windows/GameOver.Windows.Application/Bootstrap/WindowsApplicationBootstrap.cs` (`services.AddSingleton<IAgentSupervisor, AgentSupervisor>()`)
- Modify: `src/windows/GameOver.Windows.Service/Bootstrap/WindowsServiceBootstrap.cs`, `src/windows/GameOver.Windows.Service/Hosting/ServiceLifecycleLogger.cs`
- Test: in `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/` modify `ServiceHostFolders.cs`, `ServiceHostPathsTests.cs`, `ServiceHostFactoryTests.cs`, `ServiceLoggingTests.cs`; create `AgentSupervisionTests.cs`

**Interfaces:**

```csharp
internal sealed record ServiceHostPaths(string DataRoot, string ContentRoot, string AgentExecutable);

internal sealed class AgentSupervision : BackgroundService
{
    public AgentSupervision(IAgentSupervisor supervisor);
}
```

- `ForMachine` sets `AgentExecutable` to `<ProgramFiles>\GameOver\agent\GameOver.Windows.Agent.exe`.
- `ServiceHostFolders.Paths` uses `<temporary root>\agent\GameOver.Windows.Agent.exe`, which does not exist. A host test must never see the installed agent.
- `AddServiceHost` registers `new AgentExecutable(paths.AgentExecutable)` in both modes and `AgentSupervision` right after `SessionMonitor`, only for `ServiceRunMode.Service`.
- `ExecuteAsync` awaits `IAgentSupervisor.Run(stoppingToken)` and catches nothing.
- `ServiceLifecycleLogger.StartedAsync` additionally logs `"Agents are not started in console mode."` (Information) when the mode is `Console`.

- [ ] **Step 1: Write the failing tests**

| Test | Assertions |
|---|---|
| `ForMachine_ReturnsInstalledAgent_WhenProgramFilesIsGiven` | `AgentExecutable` is `Path.Combine(<program files>, "GameOver", "agent", "GameOver.Windows.Agent.exe")` |
| `CreateBuilder_StartsAgentSupervisionAfterSessionMonitor_WhenRunModeIsService` | hosted service names contain `SessionMonitor`, then `AgentSupervision` |
| `CreateBuilder_HasNoAgentSupervision_WhenRunModeIsConsole` | with `["--console"]` no `AgentSupervision` |
| `StartAsync_LogsThatAgentsAreNotStarted_WhenRunModeIsConsole` | the log file has that template |
| `StopAsync_CancelsSupervisor_WhenServiceStops` | substituted `IAgentSupervisor` that waits for its token; after `StopAsync` the token is cancelled and the execute task is finished |
| `ExecuteAsync_Fails_WhenSupervisorThrows` | `ExecuteTask` is faulted with the supervisor's exception |

- [ ] **Step 2:** Run the integration test project. Expected: build failure, `AgentSupervision` missing.
- [ ] **Step 3:** Implement the wiring. Fix every other construction of `ServiceHostPaths` that the compiler reports.
- [ ] **Step 4:** Run the integration and unit test projects. Expected: PASS.

### Task 5: Documentation and verification

**Files:** `docs/architecture/decisions/0005-windows-client-service-agent.md`, `docs/architecture/overview.md`, `.agents/rules/windows-client.md`, `.agents/rules/tests.md`, `docs/operations/local-development.md`, `docs/operations/test-scenarios/windows-sessions.md`, `docs/backlog/epics/E06-windows-service.md`, `docs/backlog/epics/E07-windows-agent.md`, `docs/backlog/epics/E08-anti-tamper.md` (check the exact file name)

None of these may mention files under `docs/superpowers/`.

- [ ] **Step 1:** ADR-0005: add `## Update 2026-12-23: agent launch` with the spec's Behavior items 1 to 9 in short form, the three approaches with reasons and the link about job objects, with item 9 stated only as "the host ends" (the restart by Windows belongs to ADR-0030 and is not described there on this branch yet), and the accepted gap that a hanging agent counts as running until the heartbeat exists.
- [ ] **Step 2:** Overview 6.5: one paragraph after "Session tracking": who gets an agent, the delays, the end with session and service, leftovers at start, none in console mode, link to ADR-0005.
- [ ] **Step 3:** `windows-client.md`, one bullet: `Start and end agents only through IAgentSupervisor; no other code calls IAgentProcesses.` with a link to ADR-0005. `tests.md`: add `FakeAgentProcesses`, `RecordingTimeProvider`, and `SupervisorFixture`, and mention the agent path in the `ServiceHostFolders` entry.
- [ ] **Step 4:** `local-development.md`: replace "The script only copies the agent; nothing starts it yet." with the fact that the service starts it in every signed-in session, and say that console mode starts none, so the agent is run from the IDE.
- [ ] **Step 5:** Backlog, exactly the changes in the spec, section "Documentation to change". In E06 remove the heartbeat criterion of E06-F08-S01 and "heartbeat" from the E06-F08 row; in E07-F01-S01 add the criterion "The service tracks the agent heartbeat per session" and the two notes; in E08-F01 the environment note.
- [ ] **Step 6:** `windows-sessions.md`: add the manual cases of the spec with the next free numbers.
- [ ] **Step 7:** Run from `src/` and read the output: `dotnet build GameOver.slnx`, `dotnet test --solution windows.slnf`, `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`, `dotnet csharpier check .`, `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no failures, no new warnings.
- [ ] **Step 8:** Run the new manual cases on the test VM and record them in the results table. If the VM is not available, or a case needs E06-F01-S04, set the story to `In progress` and list the open cases in its notes. Set it to `Done` only when all of them have passed.

# Session Tracking Implementation Plan

Story: E06-F02-S01

Communication: branch `comm/e06-f02-s01`, file `communication.md`, script `.agents/scripts/story-comm.sh`

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The Windows service always knows which Windows sessions have a signed-in user, their SID, which one is the active console session, and which are locked.

**Architecture:** A session notification and a timer are only signals: each makes `SessionTracker` (Application) read the full state from the port `IWindowsSessions` and publish it when it changed. The WTS adapter is in Infrastructure; the service lifetime and a hosted service in the Service project give the signals.

**Tech Stack:** .NET 11, C# 15, `System.Threading.Channels`, `LibraryImport` (`wtsapi32.dll`, `kernel32.dll`), NUnit, Shouldly, `FakeLogger`, `FakeTimeProvider`, Hyper-V.

**Spec:** `docs/superpowers/specs/2026-12-22-session-tracking-design.md`

## Global Constraints

- Run `dotnet` commands from `src/`. Read `.agents/rules/csharp.md`, `csharp-style.md`, `windows-client.md`, and `tests.md` before writing code.
- Application targets `net11.0` and has no Windows API. Native functions are `private` members of the adapter.
- No log record contains a SID or an account name. No session state leaves the process.
- `Sessions:RefreshInterval`: default 30 seconds, 5 seconds with `--console`, valid from 1 second to 5 minutes, a configured value wins.
- An unknown lock state counts as unlocked. A failed read keeps the last state.
- No new production package, no `unsafe` beyond what `LibraryImport` needs, no change to the architecture tests.
- Outside `docs/superpowers/` nothing links to the spec or this plan. No em-dashes, no hard-wrapped Markdown.
- Ask through the channel when the probe contradicts the spec in a way its "Outcomes" do not cover.

## Review Focus

- A notification and the timer refresh at the same moment: the newer read must win (Task 3, `Refresh_KeepsNewestState_WhenCallsOverlap`).
- A child signs out and another user gets the same session number: reported as another user (Task 3, `Refresh_LogsEndAndStart_WhenSessionIdGetsAnotherUser`).
- A subscriber stops reading: the service must not block or grow memory (Task 3, `Watch_YieldsOnlyLatestState_WhenSubscriberIsSlow`).
- A setting written as `"30"`: refused at start with the key name, not used as 30 days (Task 2, `Validate_Fails_WhenIntervalIsOutOfRange`).
- Reading fails for hours: one warning, not one per tick (Task 3, `Refresh_WarnsOnce_WhenReadKeepsFailing`).

## Files

| File | Responsibility |
|---|---|
| `src/windows/GameOver.Windows.Application/Sessions/UserSession.cs` | Public model |
| `.../Sessions/ISessionTracker.cs`, `SessionTracker.cs` | State, subscriptions, transitions, logs |
| `.../Sessions/IWindowsSessions.cs` | Port with its reading types |
| `.../Sessions/SessionOptions.cs`, `SessionOptionsValidator.cs` | Interval setting |
| `.../Bootstrap/WindowsApplicationBootstrap.cs` (modify) | Registration |
| `src/windows/GameOver.Windows.Infrastructure/Sessions/WindowsSessions.cs` | WTS adapter |
| `.../Bootstrap/WindowsInfrastructureBootstrap.cs` (modify) | Registration |
| `src/windows/GameOver.Windows.Service/Hosting/SessionMonitor.cs`, `SessionAwareServiceLifetime.cs` | Timer and notifications |
| `.../Bootstrap/WindowsServiceBootstrap.cs` (modify) | Registration, console default |
| `src/tests/unit/GameOver.Windows.UnitTests/Sessions/` | `FakeWindowsSessions`, tracker and validator tests |
| `src/tests/integration/GameOver.Windows.IntegrationTests/Sessions/`, `Hosting/` | Adapter, monitor, lifetime, and host tests |

---

### Task 1: Test VM and probe

Do this before any code. Nothing in this task is committed except the documentation of Step 5.

**Files:**
- Create (git-ignored): `.scratch/session-probe/` (project and VM scripts)
- Create (outside the repository): `E:\HyperV\gameover-win11\`
- Modify: `docs/operations/local-development.md`

**Produces:** a VM `gameover-win11` with checkpoint `clean`; measured answers for Tasks 3 and 4.

- [ ] **Step 1: Get access to Hyper-V.** Check `Get-VM` first. Without permission, ask the owner to run in an elevated terminal, then sign out and in:

```powershell
Add-LocalGroupMember -SID S-1-5-32-578 -Member "$env:USERDOMAIN\$env:USERNAME"
```

If sessions on another PC are used, check there that Hyper-V is on and 70 GB are free, and adapt the drive. If a step still needs elevation, give the owner the exact command; do not work around it.

- [ ] **Step 2: Create the VM.** Download the English (United States) 64-bit Enterprise ISO (not LTSC) linked on the [Evaluation Center page](https://www.microsoft.com/en-us/evalcenter/download-windows-11-enterprise) to `E:\HyperV\gameover-win11\`, and check that its Authenticode-signed `setup.exe` is valid after mounting. Create the VM with the values from the spec, Test VM (generation 2, Secure Boot, `Set-VMKeyProtector -NewLocalKeyProtector`, `Enable-VMTPM`, 4 processors, 6 GB, 64 GB dynamic). Install unattended with an `autounattend.xml` on a second small ISO or VHDX: skip network and Microsoft account setup, create `parent` (administrator), `child-a` and `child-b` (Users), passwords random and stored only in `E:\HyperV\gameover-win11\accounts.txt`.

- [ ] **Step 3: Verify and take the checkpoint.** With PowerShell Direct (`Invoke-Command -VMName gameover-win11`): `Get-LocalGroupMember Administrators` lists `parent` and neither child. Then `Checkpoint-VM -Name gameover-win11 -SnapshotName clean`. Turn off enhanced session for the console cases (`Set-VMHost -EnableEnhancedSessionMode $false`, tell the owner, because it applies to every VM on the PC, and restore the previous value at the end).

- [ ] **Step 4: Run the probe.** A throwaway Windows service in `.scratch/session-probe/` (published self-contained, copied with `Copy-Item -ToSession`, registered as LocalSystem). At each session notification, and 250 ms, 1 s, and 3 s later, it writes to a file: time, reason, session ID of the notification, `WTSGetActiveConsoleSessionId`, and for every session the ID, state, `WTSUserSid` result (error code or "SID of parent, child-a, child-b"), `WTSSessionInfoEx` level, flags, or error code. Drive these cases with keyboard input through `Msvm_Keyboard`: sign in `child-a`; lock; unlock; switch to `child-b` with `child-a` still signed in; switch back; sign out both; one remote desktop connection.

Record as a table: is the lock flag current at the notification, and if not after which delay; does `WTSUserSid` work for all users under LocalSystem; which other error codes appear; flags of disconnected sessions; is an enhanced session the console session.

- [ ] **Step 5: Apply the outcome and document the VM.** Compare with "Outcomes" in the spec. Send the table through the channel as `questions` only when it contradicts the spec beyond those outcomes. When the lock flag lags, Task 5 Step 5 applies. Write a section "Windows test VM" in `docs/operations/local-development.md`: purpose, requirements, the setup commands that worked, account names, where the passwords are, checkpoint `clean`, basic session versus enhanced session, the 90-day limit, how to delete the VM. Remove the probe service by restoring `clean`.

### Task 2: Interval setting

**Files:**
- Create: `src/windows/GameOver.Windows.Application/Sessions/SessionOptions.cs`, `SessionOptionsValidator.cs`
- Modify: `src/windows/GameOver.Windows.Application/Bootstrap/WindowsApplicationBootstrap.cs`, `src/windows/GameOver.Windows.Service/Bootstrap/WindowsServiceBootstrap.cs`
- Test: `src/tests/unit/GameOver.Windows.UnitTests/Sessions/SessionOptionsValidatorTests.cs`, `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/SessionOptionsHostTests.cs`

**Produces:** `public sealed class SessionOptions { public const string SectionName = "Sessions"; public TimeSpan RefreshInterval { get; set; } }` with the default 30 seconds; `internal sealed class SessionOptionsValidator : IValidateOptions<SessionOptions>`.

- [ ] **Step 1: Write the failing unit tests**

```csharp
[TestCase("00:00:01")]
[TestCase("00:00:30")]
[TestCase("00:05:00")]
public void Validate_Succeeds_WhenIntervalIsInRange(string value)   // result.Succeeded.ShouldBeTrue()

[TestCase("00:00:00")]
[TestCase("-00:00:05")]
[TestCase("00:00:00.999")]
[TestCase("00:05:00.001")]
[TestCase("30")] // TimeSpan reads a bare number as days.
public void Validate_Fails_WhenIntervalIsOutOfRange(string value)
// result.Failed.ShouldBeTrue(); result.FailureMessage.ShouldContain("Sessions:RefreshInterval");
```

Parse with `TimeSpan.Parse(value, CultureInfo.InvariantCulture)`.

- [ ] **Step 2: Write the failing host tests** (built host, `IOptions<SessionOptions>` from the root provider, settings through `ServiceHostFolders`; the `Server` section must stay in the written JSON)

| Test | Assertion |
|---|---|
| `CreateBuilder_SetsThirtySecondRefresh_WhenRunModeIsService` | `RefreshInterval` is 30 s for `[]` |
| `CreateBuilder_SetsFiveSecondRefresh_WhenRunModeIsConsole` | 5 s for `["--console"]` |
| `CreateBuilder_UsesConfiguredRefresh_WhenRunModeIsConsole` | machine file `"00:00:12"` with `--console` gives 12 s |
| `CreateBuilder_UsesConfiguredRefresh_WhenRunModeIsService` | machine file `"00:00:12"` gives 12 s |
| `StartAsync_Throws_WhenRefreshIntervalIsOutOfRange` | `"00:10:00"` throws `OptionsValidationException` naming `Sessions:RefreshInterval` |

- [ ] **Step 3: Run them.** Expected: compile errors for the missing types.

```
dotnet test --project tests/unit/GameOver.Windows.UnitTests/GameOver.Windows.UnitTests.csproj
dotnet test --project tests/integration/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj
```

- [ ] **Step 4: Implement.** Bind and `ValidateOnStart` in `AddWindowsApplication`, like `ServerOptions`. In `AddServiceHost`, before `AddWindowsApplication`, when `runMode == ServiceRunMode.Console`: `builder.Services.Configure<SessionOptions>(options => options.RefreshInterval = TimeSpan.FromSeconds(5))`. Options delegates run in registration order, so the bound value wins.

- [ ] **Step 5: Run the same commands.** Expected: PASS.

### Task 3: Session model and tracker

**Files:**
- Create: `src/windows/GameOver.Windows.Application/Sessions/UserSession.cs`, `ISessionTracker.cs`, `IWindowsSessions.cs`, `SessionTracker.cs`
- Test: `src/tests/unit/GameOver.Windows.UnitTests/Sessions/FakeWindowsSessions.cs`, `SessionTrackerTests.cs`, `SessionTrackerWatchTests.cs`, `SessionTrackerLogTests.cs`
- Modify: `.agents/rules/tests.md`

**Produces:** the types and signatures in the spec, Design, Application, copied exactly. `internal sealed class SessionTracker : ISessionTracker` with constructor `(IWindowsSessions sessions, ILogger<SessionTracker> logger)`. Register the tracker in Task 5, when its port has an adapter (`ValidateOnBuild` is on).

`FakeWindowsSessions : IWindowsSessions` (test project, internal): `void Set(params SessionReading[] sessions)`, `void Fail(int win32Error)`, `Action? DuringRead { get; set; }` (runs inside `Read`, after the result is captured).

Test data: child A session 1 `S-1-5-21-1-1-1-1001`, child B session 2 `S-1-5-21-1-1-1-1002`.

- [ ] **Step 1: Write the failing state tests** (`SessionTrackerTests`; each acts through `Refresh` and asserts `Current`)

| Test | Reading | Expected `Current` |
|---|---|---|
| `Current_IsEmpty_WhenNothingWasRead` | none | `[]` |
| `Refresh_ExposesSession_WhenUserIsSignedIn` | A console unlocked | `[new UserSession(1, sidA, true, false)]` |
| `Refresh_SkipsSession_WhenNoUserIsSignedIn` | session 3 with null SID, console | `[]` |
| `Refresh_SkipsSessionZero_WhenItIsReported` | session 0 with a SID | `[]` |
| `Refresh_MarksRemoteSessionInactive_WhenItIsNotTheConsole` | A not console, unlocked | one session, `IsActiveConsole` false |
| `Refresh_FollowsActiveChild_WhenUsersSwitch` | A console; then A and B, none console; then A no, B console; then A console, B no | both sessions stay from the second read on; the active one is A, none, B, A |
| `Refresh_FollowsLock_WhenSessionIsLockedAndUnlocked` | Unlocked, Locked, Locked, Unlocked | `IsLocked` false, true, true, false |
| `Refresh_TreatsSessionAsUnlocked_WhenLockStateIsUnknown` | A Unknown | `IsLocked` false |
| `Refresh_RemovesSession_WhenUserSignsOut` | A and B, then B | only B |
| `Refresh_OrdersSessionsById_WhenReadingIsUnordered` | B, A | A, B |
| `Refresh_KeepsLastState_WhenReadFails` | A, then `Fail(5)` | A |
| `Refresh_PublishesNewState_WhenReadWorksAgain` | A, `Fail(5)`, B | B |
| `Refresh_KeepsNewestState_WhenCallsOverlap` | first `Refresh` is held in `DuringRead` with A captured; a second one with B starts on another task; release the first | B after both finish |

- [ ] **Step 2: Write the failing subscription tests** (`SessionTrackerWatchTests`; use an `IAsyncEnumerator`, every wait has a 5 second limit)

| Test | Assertion |
|---|---|
| `Watch_YieldsCurrentState_WhenSubscribed` | first item equals `Current` |
| `Watch_YieldsNewState_WhenSessionsChange` | second item is the changed state |
| `Watch_YieldsNothing_WhenStateIsEqual` | after an equal refresh and then a changed one, the next item is the changed state |
| `Watch_YieldsOnlyLatestState_WhenSubscriberIsSlow` | after three changes without reading, the next item is the third |
| `Watch_ServesEachSubscriber_WhenOneIsSlow` | the fast one gets every state, the slow one the latest |
| `Watch_Ends_WhenCancelled` | `MoveNextAsync` throws `OperationCanceledException`; a later `Refresh` works |

- [ ] **Step 3: Write the failing log tests** (`SessionTrackerLogTests`, `FakeLogger<SessionTracker>`)

| Test | Assertion |
|---|---|
| `Refresh_LogsNothing_WhenStateIsEqual` | no new record for the second equal read |
| `Refresh_LogsChange_WhenSessionStartsLocksAndEnds` | Information for each, with `SessionId` 1 |
| `Refresh_LogsEndAndStart_WhenSessionIdGetsAnotherUser` | one ended and one started record for session 1 |
| `Refresh_WarnsOnce_WhenReadKeepsFailing` | three `Fail(5)`: one Warning with `Win32Error` 5; after a good read, one Information; another failure warns again |
| `Refresh_WarnsOnce_WhenConsoleLockStateStaysUnknown` | one Warning for two Unknown reads of the console session; again after it was known in between |
| `Refresh_WarnsAgain_WhenUnknownSessionReturnsToConsole` | A Unknown on the console, then A Unknown not on the console, then A Unknown on the console: two Warnings |
| `Refresh_DoesNotWarn_WhenOtherSessionLockStateIsUnknown` | no Warning for a session that is not the console |
| `Refresh_LogsNoSid_WhenSessionsChange` | no message or structured value in any record contains `S-1-` |

- [ ] **Step 4: Run the unit test project.** Expected: compile errors for the missing types.

- [ ] **Step 5: Implement `SessionTracker`.** One `Lock` guards read, compare, publish, and the subscriber list. Compare states with `SequenceEqual`. A subscriber is `Channel.CreateBounded<IReadOnlyList<UserSession>>` with capacity 1 and `BoundedChannelFullMode.DropOldest`; `Watch` adds it and writes the current state inside the lock, and removes it in `finally`. Log levels and transitions are exactly those of the spec, Design, Application, "Logging in `SessionTracker`".

- [ ] **Step 6: Run the unit test project.** Expected: PASS.

- [ ] **Step 7: Add `FakeWindowsSessions` to `.agents/rules/tests.md`** under "Other test projects", one line with its members.

### Task 4: WTS adapter

**Files:**
- Create: `src/windows/GameOver.Windows.Infrastructure/Sessions/WindowsSessions.cs`
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Sessions/WindowsSessionsTests.cs`

**Consumes:** `IWindowsSessions`, `ReadSessionsResult`, `SessionReading`, `SessionLockState` from Task 3; error codes measured in Task 1.

**Produces:** `internal sealed partial class WindowsSessions : IWindowsSessions` with a parameterless constructor.

- [ ] **Step 1: Write the failing tests**

| Test | Assertion |
|---|---|
| `Read_ReturnsSessionZeroWithoutUser_WhenCalled` | the result is `SessionReadings` with a session 0 whose `UserSid` is null and `LockState` is `Unknown` |
| `Read_ReturnsCurrentUserSid_WhenTestRunsInUserSession` | the reading with the test process's session ID has `WindowsIdentity.GetCurrent().User!.Value` as `UserSid`; `Assume.That(sessionId, Is.Not.Zero)` first |
| `Read_MarksAtMostOneSessionActive_WhenCalled` | at most one reading has `IsActiveConsole` |

On a PC where another user is signed in and the test is not elevated, the read may fail with access denied; in all three tests use `Assume` on that error (5), never on others.

- [ ] **Step 2: Run the Windows integration tests.** Expected: compile error for `WindowsSessions`.

- [ ] **Step 3: Implement.** Error handling and query order exactly as in the spec, Design, Infrastructure, plus the codes added by Task 1.

| Native item | Value |
|---|---|
| `WTSEnumerateSessionsW(server 0, reserved 0, version 1, out nint sessions, out int count)` | `WTS_SESSION_INFOW`: `uint SessionId`, `nint WinStationName`, `int State` |
| `WTSQuerySessionInformationW(server 0, sessionId, infoClass, out nint buffer, out uint bytes)` | `WTSUserName` = 5, `WTSDomainName` = 7, `WTSSessionInfoEx` = 25 |
| `WTSQueryUserToken(uint sessionId, out nint token)` | first source of the SID; the token handle is closed before `Read` returns; `1314` switches to the account name |
| `WTSINFOEX` | `Level` at 0 must be 1, `SessionFlags` at 16; 0 locked, 1 unlocked, anything else unknown |
| `WTSFreeMemory(nint)` | in `finally` for every buffer |
| `WTSGetActiveConsoleSessionId()` | `0xFFFFFFFF`: no active session |

Read the console session ID once per `Read`. SID source: spec, decision 10 and Design, Infrastructure. The tests of Step 1 run without LocalSystem, so they cover the account name path; Task 7 covers the token path on the VM.

- [ ] **Step 4: Run the Windows integration tests.** Expected: PASS. Then run the architecture tests (`dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`). Expected: PASS.

### Task 5: Notifications and timer

**Files:**
- Create: `src/windows/GameOver.Windows.Service/Hosting/SessionMonitor.cs`, `SessionAwareServiceLifetime.cs`
- Modify: the three bootstrap files, `src/tests/integration/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj` (add `Microsoft.Extensions.TimeProvider.Testing`)
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/SessionMonitorTests.cs`, `SessionAwareServiceLifetimeTests.cs`, `ServiceHostFactoryTests.cs` (modify)

**Consumes:** `ISessionTracker.Refresh()`, `SessionOptions.RefreshInterval`, `WindowsSessions`.

**Produces:** `internal sealed class SessionMonitor : BackgroundService` with constructor `(ISessionTracker tracker, IOptions<SessionOptions> options, TimeProvider time)`; `internal sealed class SessionAwareServiceLifetime : WindowsServiceLifetime` with the framework's five constructor parameters followed by `ISessionTracker tracker`.

- [ ] **Step 1: Write the failing tests** (`ISessionTracker` substitute, `FakeTimeProvider`)

| Test | Assertion |
|---|---|
| `StartAsync_ReadsSessions_WhenServiceStarts` | exactly one `Refresh` when `StartAsync` has returned, without advancing time |
| `ExecuteAsync_ReadsSessionsAgain_WhenIntervalPasses` | interval 30 s: after 29 s still one call, after 30 s two, after 60 s three (advance in steps, wait for the call with a 5 second limit) |
| `StopAsync_EndsTimer_WhenServiceStops` | `ExecuteTask` completes successfully; advancing the time adds no call |
| `Constructor_AcceptsSessionChanges_WhenLifetimeIsCreated` | `CanHandleSessionChangeEvent` is true and `CanShutdown` is still true |
| `CreateBuilder_BuildsHostThatResolvesSessionTracker_WhenPathsAreTemporary` | `ISessionTracker` resolves from the root provider and is the same instance twice |
| `CreateBuilder_StartsSessionMonitorBeforeServerCheck_WhenHostIsBuilt` | among `IHostedService` types the order is `LocalDatabaseMigration`, `SessionMonitor`, `ServerReachabilityCheck` |

`OnSessionChange` itself cannot run outside the service control manager; the checklist covers it.

- [ ] **Step 2: Run the Windows integration tests.** Expected: compile errors for the missing types.

- [ ] **Step 3: Implement.** `SessionMonitor.StartAsync` calls `Refresh`, then `base.StartAsync`; `ExecuteAsync` loops on `new PeriodicTimer(interval, time)`. `OnSessionChange` calls `base.OnSessionChange` and `Refresh`. Register `ISessionTracker` as a singleton in `AddWindowsApplication`, `IWindowsSessions` as a singleton in `AddWindowsInfrastructure`, `SessionMonitor` before `ServerReachabilityCheck`. After `AddWindowsService`, when `WindowsServiceHelpers.IsWindowsService()`, add `services.AddSingleton<IHostLifetime, SessionAwareServiceLifetime>()`: the last registration wins.

- [ ] **Step 4: Run the Windows integration tests.** Expected: PASS.

- [ ] **Step 5: Only when Task 1 showed that the lock flag lags:** after a notification, refresh at once and once more after the delay from Task 1 (1 second, or the smallest sufficient measured value). Create `src/windows/GameOver.Windows.Service/Hosting/ISessionChangeSignal.cs` (`internal interface ISessionChangeSignal { void Notify(); }`) and `SessionChangeSignal.cs` (singleton; constructor `(ISessionTracker tracker, IHostApplicationLifetime lifetime, TimeProvider time)`, the later read ends when `ApplicationStopping` fires). The last constructor parameter of `SessionAwareServiceLifetime` becomes `ISessionChangeSignal signal` instead of `ISessionTracker tracker`, and `OnSessionChange` calls `Notify`; several notifications within the delay share one later read. Tests: `Notify_ReadsAtOnceAndAfterDelay_WhenSessionChanges`, `Notify_ReadsLaterOnlyOnce_WhenSeveralChangesArrive`, `Notify_CancelsLaterRead_WhenServiceStops`, in `Hosting/SessionChangeSignalTests.cs`. Without the lag, skip this step and say so in the PR.

### Task 6: Documentation and checklist

**Files:**
- Create: `docs/operations/test-scenarios/windows-sessions.md`
- Modify: `docs/architecture/decisions/0005-windows-client-service-agent.md`, `docs/architecture/overview.md`, `docs/architecture/security-and-privacy.md`, `docs/operations/local-development.md`, `.agents/rules/windows-client.md`, `docs/backlog/epics/E06-windows-service.md`

- [ ] **Step 1: Write the checklist.** Preconditions (test VM, basic session, installed service), then one numbered case per item of the spec's "Manual checklist cases", each with action, expected log line or state, and the later stories' note that they add their cases here. End with a results table: date, Windows build, commit, case, result.

- [ ] **Step 2: Update the documents** exactly as listed in the spec, Documentation. In ADR-0005 write "Update of 2026-12-22 (owner decision, E06-F02-S01)" with the facts measured in Task 1. Set the story status to `Done` only after Task 7.

- [ ] **Step 3: Check.** `git grep -n "docs/superpowers"` shows no new reference outside that folder, and no em-dash is in the changed files.

### Task 7: Verification on the VM

- [ ] **Step 1: Run all checks from `src/`.** Expected: all pass, no new warnings.

```
dotnet csharpier check .
dotnet build GameOver.slnx
dotnet test --solution windows.slnf
dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj
dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj
```

- [ ] **Step 2: Install the service on the VM.** Restore `clean`, publish the service self-contained on the host, copy it to `%ProgramFiles%\GameOver\service\`, register it as the LocalSystem service `GameOver` with automatic start. `Server:BaseUrl` can be `https://localhost` in the published `appsettings.json` on the VM: an unreachable server only logs a warning.

- [ ] **Step 3: Run every checklist case** with keyboard input through `Msvm_Keyboard` and read the logs through PowerShell Direct. Ask the owner only for cases that cannot be driven. A failed case is fixed and the case run again.

- [ ] **Step 4: Record** the results in the checklist's table, set the story to `Done` with its notes, restore the host's enhanced session setting.


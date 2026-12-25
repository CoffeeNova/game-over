# Time accounting Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

Story: E06-F03-S01
Communication: comm/e06-f03-s01, file `communication.md`, script `bash "$(git rev-parse --git-common-dir)/story-comm-local.sh"` (local channel, same arguments as `.agents/scripts/story-comm.sh`, never pushes; use it wherever a skill names that script; on Windows run it with Git Bash, `C:\Program Files\Git\bin\bash.exe`, not the WSL `bash`)

**Goal:** Count the screen time of controlled Windows accounts and store it as local usage intervals.

**Architecture:** A singleton meter decides per step how much time to add and to whom from `ISessionTracker` and a monotonic clock. A scoped recorder writes intervals through the repositories. A hosted service runs one step per scope every 5 seconds and on session changes.

**Tech Stack:** .NET 11, EF Core SQLite, Ardalis.Specification, NUnit, Shouldly, NSubstitute.

**Spec:** `docs/superpowers/specs/2026-12-23-time-accounting-design.md`

## Global Constraints

- Failures resolve in the child's favour and stay visible; no time is counted that the service cannot vouch for.
- An unknown lock state keeps the last known one of that sign-in for 2 min, then or if never known counts as locked.
- Step period 5 s; stale when `StateAge` > 2 min; a gap > 30 s is dropped; an interval closes at 5 min.
- `Sessions:RefreshInterval` valid from 1 second to 1 minute.
- Never log a SID or account name. Durations only from the unbiased clock. No native call outside a port adapter.
- `Domain` and `Application` stay `net11.0`. Commands run from `src/`.

## Review Focus

- The PC wakes from sleep with an old session state: the gap is not counted (Task 3, unbiased clock).
- The wall clock jumps backwards during an interval: duration unchanged (Task 4).
- A step runs twice within the clock resolution (zero gap): the interval stays open (Task 3, Task 4).
- One child signed in twice (console and remote): counted once (Task 3).
- The controlled list changes while the child is active: removal closes the interval at the next step (Task 4).

---

### Task 1: Clock port and tracker age

**Files:**
- Create: `windows/GameOver.Windows.Application/Accounting/IUnbiasedClock.cs`, `windows/GameOver.Windows.Infrastructure/Accounting/WindowsUnbiasedClock.cs`, `tests/unit/GameOver.Windows.UnitTests/Accounting/FakeUnbiasedClock.cs`, `tests/integration/GameOver.Windows.IntegrationTests/Accounting/WindowsUnbiasedClockTests.cs`
- Modify: `Sessions/ISessionTracker.cs`, `Sessions/SessionTracker.cs`, `Sessions/SessionOptionsValidator.cs`, `WindowsInfrastructureBootstrap.cs`, `tests/unit/.../Sessions/TrackerFixture.cs`, `SessionTrackerTests.cs`, `SessionOptionsValidatorTests.cs`

**Interfaces:**
- Produces: `public interface IUnbiasedClock { TimeSpan Elapsed { get; } }`; `TimeSpan? ISessionTracker.StateAge { get; }` (null before the first successful read); `FakeUnbiasedClock : IUnbiasedClock` with `void Advance(TimeSpan by)`; `TrackerFixture.Clock`.

- [ ] **Step 1: Write failing tests:** `StateAge_IsNull_WhenNothingWasRead`; `StateAge_Grows_WhenReadsFail` (read, `Advance(3 min)`, fail, age == 3 min); `StateAge_IsZero_WhenReadSucceedsAgain`; `Validate_Fails_WhenIntervalIsAboveOneMinute` (61 s) and `Validate_Succeeds_WhenIntervalIsOneMinute` (60 s); update the old 5 minute cases; `Elapsed_Advances_WhenTimePasses` (second read after `Task.Delay(100)` is greater than the first).
- [ ] **Step 2: Run** `dotnet test --solution windows.slnf`, expect the new tests to fail.
- [ ] **Step 3: Implement.** Adapter: `internal sealed partial`, private `LibraryImport` `QueryUnbiasedInterruptTime(out ulong)` in `kernel32.dll`, units of 100 ns (`TimeSpan.FromTicks`); a false return throws `Win32Exception`. Tracker stamps the clock after each successful read; `StateAge` must not take the refresh lock (a hung read must not stall it) and must be safe to read from another thread. Register the adapter as singleton.
- [ ] **Step 4: Run tests,** expect PASS.

### Task 1b: Unknown lock state

**Files:**
- Modify: `windows/GameOver.Windows.Application/Sessions/SessionTracker.cs`, `tests/unit/GameOver.Windows.UnitTests/Sessions/{SessionTrackerTests,SessionTrackerLogTests}.cs`

**Interfaces:**
- Consumes: `IUnbiasedClock`, `TrackerFixture.Clock` (Task 1).
- Produces: `UserSession.IsLocked` is true for a lock state that is unknown and has no known value of the same sign-in from the last 2 minutes. `UserSession` itself is unchanged.

- [ ] **Step 1: Write failing tests** and change the existing ones that expect unknown to be unlocked:
  - `Refresh_KeepsLastLockState_WhenStateBecomesUnknown` (cases locked and unlocked; advance 2 min, still the last value)
  - `Refresh_ReportsLocked_WhenStateIsUnknownForOverTwoMinutes`
  - `Refresh_ReportsLocked_WhenStateWasNeverKnown`
  - `Refresh_ReportsLocked_WhenNewSignInHasUnknownState` (same session ID, another SID)
  - `Refresh_KeepsLastLockState_WhenUserIsUnreadableAndStateUnknown`
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Windows.UnitTests/GameOver.Windows.UnitTests.csproj`, expect FAIL.
- [ ] **Step 3: Implement** in the tracker as in the spec, "Unknown lock state". Remembered states of ended sign-ins are dropped. The warning message no longer says the state counts as unlocked.
- [ ] **Step 4: Run,** expect PASS.

### Task 2: Entities and local storage

**Files:**
- Create: `windows/GameOver.Windows.Domain/Accounting/{ControlledAccount,UsageInterval}.cs`, `windows/GameOver.Windows.Application/Accounting/{ControlledAccounts,OpenUsageIntervals}.cs` (specifications), `windows/GameOver.Windows.Infrastructure/Accounting/{ControlledAccountConfiguration,UsageIntervalConfiguration}.cs`, a migration `AddUsageAccounting`, `tests/unit/.../Accounting/UsageIntervalTests.cs`, `tests/integration/.../Accounting/UsageStorageTests.cs`
- Modify: `Data/IRepository.cs`, `Data/EfRepository.cs`, `Data/LocalDbContext.cs`, both `.csproj` (Ardalis packages, no versions), `WindowsInfrastructureBootstrap.cs`

**Interfaces:**
- Produces:
  - `public sealed class ControlledAccount : AggregateRoot` with `ControlledAccount(string sid)`, `string Sid`.
  - `public sealed class UsageInterval : AggregateRoot` with `UsageInterval(string sid, DateTimeOffset startedAt, TimeSpan duration)`, `string Sid`, `DateTimeOffset StartedAt`, `TimeSpan Duration`, `DateTimeOffset EndedAt`, `bool IsClosed`, `void Extend(TimeSpan by)`, `void Close()`, `static readonly TimeSpan MaximumDuration` = 5 min. `Extend` closes the interval when the duration reaches the maximum.
  - `Task<IReadOnlyList<T>> IRepository<T>.List(ISpecification<T> specification, CancellationToken cancellationToken)`.
  - `ControlledAccounts : Specification<ControlledAccount>`, `OpenUsageIntervals : Specification<UsageInterval>`.

- [ ] **Step 1: Write failing tests:** `Extend_ClosesInterval_WhenMaximumIsReached`; `Extend_Throws_WhenIntervalIsClosed` (`InvalidOperationException`); `EndedAt_IsStartPlusDuration_WhenExtended`; `Constructor_Throws_WhenDurationIsNotPositive`; integration: `List_ReturnsOnlyOpenIntervals_WhenSomeAreClosed` (values survive a new scope), `SaveChanges_Throws_WhenSidIsControlledTwice`.
- [ ] **Step 2: Run,** expect FAIL.
- [ ] **Step 3: Implement.** Tables `controlled_accounts` (unique index on `sid`) and `usage_intervals`; IDs `ValueGeneratedNever()`; `EndedAt` not mapped. `List` uses `SpecificationEvaluator.Default`. Migration: `dotnet ef migrations add AddUsageAccounting --project windows/GameOver.Windows.Infrastructure --output-dir Data/Migrations`.
- [ ] **Step 4: Run** tests and `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`, expect PASS. If an architecture rule rejects the packages, ask on the channel; do not change the rule.

### Task 3: Usage meter

**Files:**
- Create: `windows/GameOver.Windows.Application/Accounting/{IUsageMeter,UsageMeter,UsageReading}.cs`, `tests/unit/.../Accounting/{UsageMeterTests,UsageMeterLogTests}.cs`
- Modify: `Bootstrap/WindowsApplicationBootstrap.cs`

**Interfaces:**
- Consumes: `ISessionTracker.Current`, `.StateAge`, `IUnbiasedClock`.
- Produces:
  - `public enum AccountingStatus { Counting, NotCounting, SessionsUnknown }`
  - `public sealed record UsageReading(AccountingStatus Status, string? Sid, TimeSpan? Gap)`: `Sid` is the counting account; `Gap` is the time to add, null when this step does not continue the previous one.
  - `public interface IUsageMeter { UsageReading Measure(IReadOnlySet<string> controlledSids); }`, registered singleton.

- [ ] **Step 1: Write failing tests** (child A, child B from `TestSessions`):
  - `Measure_ReturnsNoGap_WhenAccountStartsCounting`
  - `Measure_ReturnsGap_WhenSameAccountStillCounts` (advance 5 s, gap 5 s)
  - `Measure_ReturnsZeroGap_WhenNoTimePassed`
  - `Measure_ReturnsNotCounting_WhenAccountIsNotControlled` / `_WhenSessionIsLocked` / `_WhenSessionIsNotActiveConsole` / `_WhenNobodyIsSignedIn`
  - `Measure_ReturnsNoGap_WhenAnotherChildTakesTheConsole`
  - `Measure_ReturnsNoGap_WhenGapIsAboveThirtySeconds` (30 s is kept, 31 s is dropped)
  - `Measure_ReturnsSessionsUnknown_WhenNothingWasRead`
  - `Measure_ReturnsCounting_WhenStateIsTwoMinutesOld` and `Measure_ReturnsSessionsUnknown_WhenStateIsOlderThanTwoMinutes`
  - `Measure_CountsOnce_WhenAccountHasTwoSessions`
  - log: `Measure_LogsOneWarning_WhenStateStaysUnknown`, `Measure_LogsRecovery_WhenStateIsKnownAgain`, `Measure_LogsNoSid_WhenStateChanges` (all log records, use the existing no-SID assertion style of `SessionTrackerLogTests`)
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Windows.UnitTests/GameOver.Windows.UnitTests.csproj`, expect FAIL.
- [ ] **Step 3: Implement** the counting rule of the spec. The meter keeps only the previous counting SID, clock value, and status. The limits are constants in one `AccountingLimits` class.
- [ ] **Step 4: Run,** expect PASS.

### Task 4: Usage recorder

**Files:**
- Create: `windows/GameOver.Windows.Application/Accounting/{IUsageRecorder,UsageRecorder}.cs`, `tests/integration/GameOver.Windows.IntegrationTests/Accounting/UsageRecorderTests.cs` (real SQLite, ADR-0014: code that queries data is not tested against list-backed fakes; substitute `IUsageMeter`, `FakeTimeProvider`)
- Modify: `Bootstrap/WindowsApplicationBootstrap.cs`

**Interfaces:**
- Consumes: `IUsageMeter`, `IRepository<ControlledAccount>`, `IRepository<UsageInterval>`, `TimeProvider`.
- Produces: `public interface IUsageRecorder { Task<AccountingStatus> Record(CancellationToken cancellationToken); Task CloseOpen(CancellationToken cancellationToken); }`, scoped. Neither saves.

- [ ] **Step 1: Write failing tests:**
  - `Record_CreatesNoInterval_WhenAccountStartsCounting`
  - `Record_CreatesInterval_WhenFirstGapIsCounted` (`StartedAt` = now - gap, `Duration` = gap)
  - `Record_ExtendsOpenInterval_WhenAccountStillCounts`
  - `Record_KeepsIntervalOpen_WhenGapIsZero`
  - `Record_ClosesInterval_WhenAccountStopsCounting` / `_WhenAccountIsNoLongerControlled` / `_WhenStateIsUnknown`
  - `Record_StartsNewInterval_WhenOpenOneReachedFiveMinutes`
  - `Record_KeepsDuration_WhenWallClockJumpsBack` (`FakeTimeProvider`)
  - `CloseOpen_ClosesEveryOpenInterval_WhenSeveralAreOpen` (durations unchanged)
  - `Record_LogsNoSid_WhenAccountIsCounting`
- [ ] **Step 2: Run** `dotnet test --solution windows.slnf`, expect FAIL.
- [ ] **Step 3: Implement.** A null `Gap` closes all open intervals. Otherwise close open intervals of other SIDs, then, for a positive gap, extend the open interval of `Sid` or create one.
- [ ] **Step 4: Run,** expect PASS.

### Task 5: Hosted service

**Files:**
- Create: `windows/GameOver.Windows.Service/Hosting/UsageMonitor.cs`, `tests/integration/.../Hosting/UsageMonitorTests.cs`
- Modify: `Bootstrap/WindowsServiceBootstrap.cs` (register right after `SessionMonitor`)

**Interfaces:**
- Consumes: `IUsageRecorder` and `IUnitOfWork` from a new scope per operation, `ISessionTracker.Watch`, `TimeProvider`, `IUnbiasedClock`.

- [ ] **Step 1: Write failing host tests** (real SQLite through `ServiceHostFolders` or `Support/LocalDatabase`, fake sessions and clocks):
  - `StartAsync_ClosesLeftoverIntervals_WhenServiceCrashed`
  - `ExecuteAsync_SavesInterval_WhenTimerFiresForControlledAccount`
  - `ExecuteAsync_ClosesInterval_WhenSessionLocks` (without advancing to the next tick)
  - `StopAsync_ClosesOpenInterval_WhenServiceStops`
  - `ExecuteAsync_LogsNoSid_WhenCounting`
  - `ExecuteAsync_UsesNewScope_WhenNextStepRuns` (a scoped registration observes a new instance per step)
- [ ] **Step 2: Run** `dotnet test --solution windows.slnf`, expect FAIL.
- [ ] **Step 3: Implement.** Leftovers are closed in `StartAsync`, after the migration has run. A step is `Record` then `SaveChanges`; steps never overlap. `StopAsync` waits for the running step, then `CloseOpen` and `SaveChanges`, within the 10 second shutdown. Local database failures are handled as in the spec, "Database failures" (tests: `ExecuteAsync_KeepsRunning_WhenSaveFails`, `ExecuteAsync_LogsOneWarning_WhenSavesKeepFailing`, `ExecuteAsync_ClosesOpenIntervals_WhenSavingWorksAgain`, `StartAsync_Succeeds_WhenLeftoversCannotBeClosed`, `StopAsync_Completes_WhenSaveFails`, and no SID in those logs). No `catch (Exception)`: any other failure ends the host as elsewhere.
- [ ] **Step 4: Run,** expect PASS.

### Task 6: Documentation and verification

**Files:**
- Modify: ADR-0005, ADR-0030, `docs/architecture/overview.md` (6.5, 8.3), `docs/architecture/security-and-privacy.md`, `.agents/rules/windows-client.md`, `.agents/rules/tests.md` (`FakeUnbiasedClock`, `TrackerFixture.Clock`), `docs/operations/local-development.md` (refresh interval range), `docs/operations/test-scenarios/windows-sessions.md`, `docs/backlog/epics/E06-windows-service.md`

- [ ] **Step 1: Write the documents** as listed in the spec, "Documentation, dependencies, data". Nothing outside `docs/superpowers/` links to the spec or plan.
- [ ] **Step 2: Add checklist cases** and run them on the test VM: child counted while active (rows grow, split at 5 minutes); no time while locked, after switching to the other account, or for an uncontrolled account; service restart closes the interval and counts no time for the gap; logs contain no SID. Precondition: insert the child's SID into `controlled_accounts` with `sqlite3` as administrator (ID is any new GUID in the text form EF Core writes; verify the row is picked up).
- [ ] **Step 3: Verify:** `dotnet build GameOver.slnx`; `dotnet test --solution linux.slnf`; `dotnet test --solution windows.slnf`; architecture tests; `dotnet csharpier check .`; `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. All pass with no new warnings.
- [ ] **Step 4: Set the story status** in the backlog

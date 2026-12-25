# Day boundary from server time Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

Story: E06-F03-S02
Communication: comm/e06-f03-s02, file `communication.md`, script `.agents/scripts/story-comm.sh` (local channel: work in this clone or one of its worktrees; `send` and `wait` find it on their own and push nothing; on Windows run the script with Git Bash, `C:\Program Files\Git\bin\bash.exe`)

**Goal:** The Windows service computes the current time and the family's date from server time, and counts usage for the right day.

**Architecture:** A singleton `ServiceClock` anchors UTC time to a clock that counts through sleep. A scoped `TimeKeeping` stores and restores its state and is the entry point for sync. `UsageRecorder` takes interval starts from the clock and moves the records of the current run once server time is known. Today's usage is summed with a pure function in `GameOver.Shared.Policy`.

**Tech Stack:** .NET 11, EF Core SQLite, Ardalis.Specification, NodaTime (inside `GameOver.Shared.Policy` only), NUnit, Shouldly, NSubstitute.

**Spec:** `docs/superpowers/specs/2026-12-25-day-boundary-design.md`

## Global Constraints

- A fault of the clock never takes time from a child, except the accepted limits in the spec. Never block or fail on an unknown day.
- Durations come only from `IUnbiasedClock`, the current time only from `IServiceClock`. `TimeProvider.GetUtcNow` is read for it once per run, in the `ServiceClock` constructor.
- Never log a SID, an account name, or a time zone ID.
- A gap above 30 seconds is dropped; the last known moment is written when it differs by 1 minute or more.
- `TimeKeeping`, `UsageRecorder`, and `UsageToday` never save; the caller of the operation does.
- Migration additive only. No new dependency. `Domain` and `Application` stay `net11.0`.
- Paths below are relative to `src/`; commands run from `src/`.

## Review Focus

- Server time arrives and the service stops before the next step: the records are still moved (Task 5, `CloseOpen`).
- The save of the moved records fails: the next step moves them once, not twice (Task 6).
- The stored time zone is not in this build's TZDB: the day is unknown, nothing throws (Task 2).
- The read of the stored state fails at start, later saves work: the stored time zone survives (Task 3, Task 6).
- Server time is behind the PC's clock, so the correction is negative: records move back and the last known moment moves back too (Task 3, Task 5).

---

### Task 1: Share of an interval in a family day

**Files:**
- Modify: `shared/policy/GameOver.Shared.Policy/Days/FamilyDay.cs`
- Test: `tests/unit/GameOver.Shared.Policy.UnitTests/Days/FamilyDayTests.cs`

**Interfaces:**
- Produces: `public TimeSpan Overlap(DateTimeOffset start, TimeSpan duration)` on `FamilyDay`. Never negative; `ArgumentOutOfRangeException` for a negative duration.

- [ ] **Step 1: Write failing tests** with the day 2027-01-04 in Berlin (`2027-01-03T23:00Z` to `2027-01-04T23:00Z`):
  - `Overlap_ReturnsDuration_WhenIntervalIsInside` (12:00Z, 5 min: 5 min)
  - `Overlap_ReturnsZero_WhenIntervalIsOutside` (cases: ends exactly at `Start`; begins exactly at `End`; a day earlier; a day later)
  - `Overlap_ReturnsLastPart_WhenIntervalCrossesStart` (22:58Z, 5 min: 3 min)
  - `Overlap_ReturnsFirstPart_WhenIntervalCrossesEnd` (22:58Z on the 4th, 5 min: 2 min)
  - `Overlap_ReturnsDayLength_WhenIntervalCoversDay` (the 23-hour day 2027-03-28 and the 25-hour day 2027-10-31 from `FamilyCalendar.Day`, 48 h interval)
  - `Overlap_IgnoresOffset_WhenStartHasAnotherOffset`
  - `Overlap_Throws_WhenDurationIsNegative`
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Shared.Policy.UnitTests/GameOver.Shared.Policy.UnitTests.csproj`, expect a build failure for the missing member.
- [ ] **Step 3: Implement** as a pure member with BCL types only.
- [ ] **Step 4: Run,** expect PASS.

### Task 2: Uptime clock and service clock

**Files:**
- Create: `windows/GameOver.Windows.Application/Time/{IUptimeClock,IServiceClock,ServiceClock,ClockReading,CurrentDay}.cs`, `windows/GameOver.Windows.Infrastructure/Time/WindowsUptimeClock.cs`
- Modify: `Bootstrap/WindowsApplicationBootstrap.cs`, `Bootstrap/WindowsInfrastructureBootstrap.cs` (both singletons)
- Test: `tests/unit/GameOver.Windows.UnitTests/Time/{FakeUptimeClock,ServiceClockTests,ServiceClockLogTests}.cs`, `tests/integration/GameOver.Windows.IntegrationTests/Time/WindowsUptimeClockTests.cs`

**Interfaces:**
- Consumes: `FamilyCalendar.Day(DateTimeOffset, string)`, `TimeProvider`.
- Produces:
  - `public interface IUptimeClock { TimeSpan Elapsed { get; } }`, documented as time since Windows started, sleep and hibernation included.
  - `internal interface IServiceClock { ClockReading Read(); void Restore(DateTimeOffset? lastKnownAt, string? timeZoneId); void Synchronize(DateTimeOffset serverTime, string timeZoneId); }`
  - `internal sealed record ClockReading(DateTimeOffset Now, Guid RunId, TimeSpan? Correction, string? TimeZoneId, CurrentDay Day)` with `bool IsVerified => Correction is not null`. `Now` is UTC.
  - `internal sealed record DayUnknown;` and `internal union CurrentDay(FamilyDay, DayUnknown);`. These types stay internal until another layer uses them (`csharp-style.md`, Structure); NSubstitute cannot proxy internal interfaces here, so tests use the real `ServiceClock` with fake clocks
  - `FakeUptimeClock : IUptimeClock` with `void Advance(TimeSpan by)`.

- [ ] **Step 1: Write failing tests:**
  - `Read_ReturnsDeviceTime_WhenNothingIsKnown` (not verified, `Correction` null, `Day` is `DayUnknown`)
  - `Read_AdvancesWithUptime_WhenTimePasses` (8 h)
  - `Read_IgnoresDeviceClock_WhenItChangesAfterStart` (`FakeTimeProvider.AdjustTime`)
  - `Restore_ContinuesFromLastKnownMoment_WhenDeviceClockIsBehind`; `Restore_KeepsDeviceTime_WhenDeviceClockIsAhead` (a day ahead)
  - `Restore_ChangesNothing_WhenTimeIsVerified`
  - `Synchronize_UsesServerTime_WhenDeviceClockIsWrong` (cases: device a day ahead gives `Correction` -1 day; a day behind gives +1 day; uptime advances before and after)
  - `Synchronize_KeepsCorrection_WhenCalledAgain` (second server time 3 s off: `Now` follows it, `Correction` unchanged)
  - `Read_ReturnsNextDate_WhenLocalMidnightPasses` (`Europe/Berlin`, 2027-01-03T22:59:59Z, then 1 s later)
  - `Synchronize_KeepsPreviousTimeZone_WhenIdIsUnknown` (`"Not/AZone"`; time still verified); `Synchronize_LeavesDayUnknown_WhenFirstIdIsUnknown`
  - `Read_ReturnsDayUnknown_WhenRestoredTimeZoneIsUnknown`
  - `Read_ReturnsSameRunId_WhenCalledTwice`; two clocks have different IDs
  - logs: `Synchronize_LogsCorrectionOnce_WhenTimeBecomesVerified` (whole seconds, Information); `Restore_LogsStoredMomentUse_WhenDeviceClockIsBehind`; `Synchronize_LogsWarningWithoutId_WhenTimeZoneIsUnknown`; no log text contains `Europe/Berlin` or `Not/AZone` (`LogTexts.Of`)
  - integration: `Elapsed_Advances_WhenTimePasses` (after `Task.Delay(100)`); `Elapsed_IsNotBehindUnbiasedClock_WhenRead` (allow 1 s for clock resolution)
- [ ] **Step 2: Run** `dotnet test --solution windows.slnf`, expect a build failure for the missing types.
- [ ] **Step 3: Implement.** `ServiceClock` reads `TimeProvider.GetUtcNow` and `IUptimeClock` in its constructor. One `Lock` guards all state, and `Read` builds the reading from one snapshot. The adapter follows `WindowsUnbiasedClock`: private `LibraryImport` of `GetTickCount64` in `kernel32.dll`, `ulong` milliseconds. It has no error return.
- [ ] **Step 4: Run,** expect PASS.

### Task 3: Stored clock state and time keeping

**Files:**
- Create: `windows/GameOver.Windows.Domain/Time/ClockState.cs`, `windows/GameOver.Windows.Application/Time/{ITimeKeeping,TimeKeeping}.cs`, `windows/GameOver.Windows.Infrastructure/Time/ClockStateConfiguration.cs`, migration `AddFamilyTime` (also holds the changes of Task 4, so generate it there)
- Modify: `Data/LocalDbContext.cs`, both bootstrap files
- Test: `tests/unit/GameOver.Windows.UnitTests/Time/TimeKeepingTests.cs`, `tests/integration/GameOver.Windows.IntegrationTests/Time/ClockStateStorageTests.cs`

**Interfaces:**
- Consumes: `IServiceClock`, `IRepository<T>.GetById`.
- Produces:
  - `public sealed class ClockState : AggregateRoot` with `static readonly Guid SingleId` (`00000000-0000-0000-0000-000000000001`), `DateTimeOffset? LastKnownAt`, `string? TimeZoneId`, `void Remember(DateTimeOffset now)`, `void SetTimeZone(string timeZoneId)`.
  - `internal interface ITimeKeeping`, scoped: `Task Restore(CancellationToken)`; `Task RememberNow(CancellationToken)`; `Task Synchronize(DateTimeOffset serverTime, string timeZoneId, CancellationToken)`. The last one is the entry point for sync. Document that it does not commit, as `IDeviceCredentials.Save` does.

- [ ] **Step 1: Write failing tests.** Integration, real SQLite (`LocalDatabase`, `ServiceClock` with fake clocks, a new scope per operation):
  - `Restore_RestoresTimeZoneAndMoment_WhenServiceRestarts` (synchronize, save, new `ServiceClock` with a device clock a year behind)
  - `Restore_ChangesNothing_WhenDatabaseIsNew`

  Unit, `IRepository<ClockState>.GetById` substituted with one `ClockState`:
  - `RememberNow_WritesMoment_WhenItDiffersByOneMinute`; `RememberNow_WritesNothing_WhenItDiffersByLess` (59 s); `RememberNow_WritesMoment_WhenNothingWasStored`
  - `RememberNow_MovesMomentBack_WhenServerTimeIsBehind`; `RememberNow_KeepsMoment_WhenUnverifiedTimeIsBehind` (state not restored, device clock a year behind)
  - `RememberNow_KeepsTimeZone_WhenStateWasNotRestored`
  - `Synchronize_KeepsStoredTimeZone_WhenIdIsUnknown` (cases: state restored; state not restored, so the clock has no time zone)
- [ ] **Step 2: Implement** the types. Table `clock_state`, ID `ValueGeneratedNever()`, one seeded row (`HasData`) with the fixed ID and nulls. `Synchronize` updates the clock first, then stores `Now` of its reading, and `TimeZoneId` only when it is not null, so it never erases a stored one. `RememberNow` moves the moment back only when the reading is verified. A missing row is a broken invariant and throws.
- [ ] **Step 3:** Continue with Task 4 before running: both share the migration.

### Task 4: Provisional intervals and migration

**Files:**
- Modify: `windows/GameOver.Windows.Domain/Accounting/UsageInterval.cs`, `windows/GameOver.Windows.Infrastructure/Accounting/UsageIntervalConfiguration.cs`
- Create: `windows/GameOver.Windows.Application/Accounting/{ProvisionalUsageIntervals,AccountUsageIntervals}.cs` (specifications), the migration
- Test: `UsageIntervalTests.cs`, `UsageStorageTests.cs`, `Data/LocalDatabaseMigrationTests.cs`

**Interfaces:**
- Produces: `UsageInterval(string sid, DateTimeOffset startedAt, TimeSpan duration, Guid? provisionalRun = null)`, `Guid? ProvisionalRun`, `void Move(TimeSpan by)` (moves `StartedAt`, clears `ProvisionalRun`; `InvalidOperationException` when it is already null; allowed on closed intervals); `ProvisionalUsageIntervals(Guid runId)`, `AccountUsageIntervals(string sid)`.

- [ ] **Step 1: Write failing tests:** `Move_ShiftsStartAndClearsRun_WhenIntervalIsProvisional` (duration and closed state unchanged); `Move_Throws_WhenIntervalIsNotProvisional`; `List_ReturnsIntervalsOfRun_WhenOtherRunsExist`; `List_ReturnsIntervalsOfAccount_WhenOthersExist`; both queries use their index (as `List_SearchesTheOpenIntervalIndex_...`); migration: `StartAsync_KeepsIntervals_WhenUpgradingFromPreviousSchema` (migrate to `AddUsageAccounting` with EF's `IMigrator`, insert a row by SQL, migrate, the row is there with a null run, `clock_state` has one row). Update the history counts in `LocalDatabaseMigrationTests` (2 to 3, 3 to 4) and drop `clock_state` in the stale lock test.
- [ ] **Step 2: Implement** with indexes on `sid` and on `provisional_run`. Generate: `dotnet ef migrations add AddFamilyTime --project windows/GameOver.Windows.Infrastructure --startup-project windows/GameOver.Windows.Infrastructure --context LocalDbContext --output-dir Data/Migrations`. Review: one new table with one inserted row, one nullable column, two indexes, no table rebuild.
- [ ] **Step 3: Run** `dotnet test --solution windows.slnf`, expect the tests of Tasks 3 and 4 to PASS.

### Task 5: Recording with the service clock

**Files:**
- Modify: `windows/GameOver.Windows.Application/Accounting/{UsageMeter,IUsageRecorder,UsageRecorder}.cs`
- Test: `UsageMeterTests.cs`, `MeterFixture.cs`, `UsageRecorderTests.cs`

**Interfaces:**
- Consumes: `IUptimeClock`, `IServiceClock`, `ITimeKeeping`, `ProvisionalUsageIntervals`, `UsageInterval.Move`.
- Produces: `Task IUsageRecorder.Start(CancellationToken cancellationToken)`: `ITimeKeeping.Restore`, then close the leftovers. `MeterFixture.Sleep(TimeSpan)` advances only the uptime; `MeasureAfter` advances both clocks.

- [ ] **Step 1: Write failing tests.** Meter:
  - `Measure_ReturnsNoGap_WhenPcSleptOverThirtySeconds` (unbiased 5 s, uptime 31 s); `Measure_ReturnsGap_WhenPcSleptBriefly` (unbiased 5 s, uptime 30 s: gap 5 s)

  Recorder (replace `_time` by a `ServiceClock` with fake clocks; keep the existing cases):
  - `Record_StartsIntervalAtServiceTime_WhenDeviceClockChanged` (replaces `Record_KeepsDuration_WhenWallClockJumpsBack`; duration still correct)
  - `Record_MarksInterval_WhenTimeIsUnverified` (`ProvisionalRun` is the run ID); `Record_LeavesIntervalUnmarked_WhenTimeIsVerified`
  - `Record_MovesIntervalsOfRun_WhenServerTimeArrives` (one closed, one open, device a day ahead: both a day earlier and unmarked, the open one extended by the step)
  - `Record_MovesIntervalsOnce_WhenStepsFollow`
  - `Record_KeepsIntervals_WhenTheyBelongToEarlierRun`
  - `Record_KeepsIntervals_WhenTheyWereRecordedVerified`
  - `CloseOpen_MovesIntervalsOfRun_WhenServerTimeArrivedBeforeStop`
  - `Record_RemembersNow_WhenOneMinutePassed`
  - `Start_ClosesLeftoversAndRestoresClock_WhenServiceStarts`
- [ ] **Step 2: Run** `dotnet test --solution windows.slnf`, expect FAIL.
- [ ] **Step 3: Implement.** The meter keeps the previous uptime next to the previous unbiased time; both gaps must be at most `AccountingLimits.MaximumGap`. The recorder takes one `ClockReading` per operation. `Record` and `CloseOpen` first move the provisional intervals of the run when `Correction` is set, and call `RememberNow`. A new interval starts at `Now - gap` with `ProvisionalRun` = `RunId` when unverified. `TimeProvider` leaves the recorder.
- [ ] **Step 4: Run,** expect PASS except host tests that need Task 6.

### Task 6: Host wiring

**Files:**
- Modify: `windows/GameOver.Windows.Service/Hosting/UsageMonitor.cs` (`StartAsync` runs `IUsageRecorder.Start`)
- Test: `tests/integration/GameOver.Windows.IntegrationTests/Hosting/{UsageTestHost,UsageMonitorTests}.cs`

**Interfaces:**
- Produces: `UsageTestHost.SyncTime(DateTimeOffset serverTime, string timeZoneId, CancellationToken)`: resolves `ITimeKeeping` in a scope, calls `Synchronize`, saves, and consumes that save from `SaveProbe`. `UsageTestHost.StoreClockState(DateTimeOffset lastKnownAt, string timeZoneId, CancellationToken)`: an SQL `UPDATE` of the seeded row, because `Store` only inserts. `UsageTestHost.Start(CancellationToken, int saves = 2)`: the number of saves to wait for. `Step` advances the uptime too.

- [ ] **Step 1: Write failing tests:**
  - `StartAsync_ContinuesFromStoredMoment_WhenDeviceClockIsBehind` (stored state a year ahead of the fake clock: the first interval starts there)
  - `ExecuteAsync_MovesIntervals_WhenServerTimeArrives`
  - `ExecuteAsync_MovesIntervalsOnce_WhenSaveFailedBefore` (`SyncTime`, `RefuseWrites`, a step, `AllowWrites`, `Step` with `saves: 2`, `Step`: moved by the correction exactly once)
  - `StartAsync_Succeeds_WhenClockStateCannotBeRead` (`StoreClockState`, rename `clock_state`, `Start` with `saves: 0` because no operation reaches its save, wait for the warning as the `RefuseReads` tests do, rename it back, step until a save: the host runs, the stored time zone is unchanged)
  - extend `ExecuteAsync_LogsNoSid_WhenCounting` with `SyncTime`, and assert that no log contains the time zone ID
- [ ] **Step 2: Run,** expect FAIL.
- [ ] **Step 3: Implement.** A failed `Start` keeps today's behavior: it is reported, and the next step closes the leftovers first. Nothing retries `Restore`; the next sync brings the time zone.
- [ ] **Step 4: Run** `dotnet test --solution windows.slnf`, expect PASS. The existing log tests must pass unchanged: a close without intervals writes no row within the first minute.

### Task 7: Usage of today

**Files:**
- Create: `windows/GameOver.Windows.Application/Accounting/{IUsageToday,UsageToday,UsageTodayResult}.cs`
- Modify: `Bootstrap/WindowsApplicationBootstrap.cs`
- Test: `tests/integration/GameOver.Windows.IntegrationTests/Accounting/UsageTodayTests.cs`, `tests/unit/GameOver.Windows.UnitTests/Accounting/UsageTodayTests.cs`

**Interfaces:**
- Consumes: `AccountUsageIntervals`, `FamilyDay.Overlap`, `IServiceClock`.
- Produces: `internal interface IUsageToday { Task<UsageTodayResult> Get(string sid, CancellationToken cancellationToken); }` (scoped); `internal sealed record DayUsage(FamilyDay Day, TimeSpan Counted, bool IsVerified)`; `internal union UsageTodayResult(DayUsage, DayUnknown)`.

- [ ] **Step 1: Write failing tests** on real SQLite, `Europe/Berlin` (ADR-0014: code that queries data is not tested against list-backed fakes):
  - `Get_SumsOnlyToday_WhenIntervalCrossesMidnight` (interval 23:58 to 00:03 local plus one of 5 min at 10:00: 8 min)
  - `Get_IncludesOpenInterval_WhenAccountIsCounting`
  - `Get_IgnoresOtherAccounts_WhenTheyWereUsedToday`
  - `Get_ReturnsZero_WhenNothingWasRecorded`
  - `Get_ReturnsNewDay_WhenMidnightPasses` (same data, uptime advanced over midnight)
  - unit: `Get_ReturnsDayUnknown_WhenTimeZoneIsMissing` (returns before the query)
  - `Get_ReportsUnverified_WhenServerTimeIsMissing` (restored time zone)
- [ ] **Step 2: Run,** expect a build failure for the missing types.
- [ ] **Step 3: Implement:** filter by SID in the database, sum `Overlap` in memory.
- [ ] **Step 4: Run,** expect PASS.

### Task 8: Documentation and final checks

**Files:** exactly those in the spec, "Documentation, dependencies, data", plus `docs/operations/test-scenarios/windows-sessions.md`.

- [ ] **Step 1: ADRs.** ADR-0010: dated update with the decisions, the approach table, and the accepted limits of the spec. ADR-0005: dated update; mark the sentence about the start of an interval in the 2026-12-24 update as replaced; add the sleep rule. Nothing outside `docs/superpowers/` may mention that folder.
  ADR-0014, Infrastructure calls: name `IUptimeClock` next to `IUnbiasedClock` as an exception to `TimeProvider`, with the reason (it must count through sleep).
- [ ] **Step 2:** `overview.md` 6.5 and 8.3, `security-and-privacy.md` 3 and 7.
- [ ] **Step 3: Rules.** `windows-client.md`: durations through `IUnbiasedClock`, current time and family day through `IServiceClock`; replace "Never use the device wall clock or time zone for limits" with: the PC's clock is read only once per run, by `ServiceClock` at the start, and never the PC's time zone; usage per day through `IUsageToday` or `FamilyDay.Overlap`, sync hands server time to `ITimeKeeping.Synchronize`. `tests.md`: `FakeUptimeClock`, `MeterFixture.Sleep`, `UsageTestHost.SyncTime`.
- [ ] **Step 4: Backlog** as listed in the spec for E06-F03-S02 (status `Done`), E06-F04-S01, E06-F06-S01, and E06-F06-S02.
- [ ] **Step 5: Checklist.** Add the three manual cases of the spec after case 26 and extend the precondition for cases 21 to 26 to them. Run the first two on the test VM and record them; record the sleep case as not run if no real PC is available. Report cases you could not run to the owner.
- [ ] **Step 6: Run and read the output:** `dotnet build GameOver.slnx`; `dotnet test --solution windows.slnf`; `dotnet test --project tests/unit/GameOver.Shared.Policy.UnitTests/GameOver.Shared.Policy.UnitTests.csproj`; `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`; `dotnet csharpier check .`; `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. All pass without warnings.

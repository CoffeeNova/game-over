# Policy engine: daily limit Implementation Plan

Story: E05-F01-S01
Communication: branch `comm/e05-f01-s01`, file `communication.md`, script `.agents/scripts/story-comm.sh`

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Pure daily limit evaluation for one child on one PC (device limit plus shared limit, targeted grants, family day boundaries) in `GameOver.Shared.Policy`, plus the architecture and backlog updates for the new limit model.

**Architecture:** Static, pure functions over records. NodaTime's embedded TZDB resolves the family time zone and day boundaries; NodaTime types never appear in the public API. `FamilyCalendar.Day` defines the family day; `DailyLimitEngine.Evaluate` uses it and applies the rule from the spec.

**Tech Stack:** .NET 11, C# 15, NodaTime 3.3.7 (Apache-2.0), NUnit 5, Shouldly.

**Spec:** `docs/superpowers/specs/2026-12-18-policy-engine-daily-limit-design.md` (read it first; "the rule" and the decisions live there).

## Global Constraints

- Run every `dotnet` command from `src/`.
- Read `.agents/rules/csharp.md`, `csharp-style.md`, `backend.md`, `tests.md` before writing C#.
- Public API uses only BCL types: `DateTimeOffset`, `DateOnly`, `DayOfWeek`, `Guid`, `string`, `int`, `long`, `bool`, collections. No NodaTime type is public.
- No I/O, no `TimeProvider`, no `DateTime.Now`/`UtcNow`, no static mutable fields, no machine time zone (`TimeZoneInfo.Local`) anywhere in `GameOver.Shared.Policy`.
- Limits: 0 to 1440 minutes per weekday, `null` = unlimited. Defaults unlimited.
- Expected error: unknown time zone ID returns `UnknownTimeZoneError`; programmer errors throw (`ArgumentNullException`, `ArgumentOutOfRangeException`, `ArgumentException`).
- Instants returned are UTC (`DateTimeOffset` with offset zero).
- Comments, docs, commit messages: English, no em-dashes, Markdown paragraphs not hard-wrapped. Nothing outside `docs/superpowers/` may mention the spec or this plan.
- Do not commit unless you work in a dedicated worktree or the owner asks.

## Review Focus

- Usage exactly equal to the effective limit: `SecondsLeft` 0, `AllowedNow` false (Task 4, test `Evaluate_ReturnsZeroAndNotAllowed_WhenUsageEqualsLimit`).
- `now` inside the repeated hour on 2027-10-31 in Berlin (`2027-10-31T00:30Z` and `2027-10-31T01:30Z` are both local 02:30): same local date 2027-10-31, same `NextDayStart` `2027-10-31T23:00Z` (Task 2, `Day_ReturnsSameDay_WhenLocalTimeIsRepeated`).
- `now` with a non-zero offset gives the same result as its UTC equivalent (Task 2, `Day_IgnoresInputOffset_WhenSameInstantHasDifferentOffsets`).
- Shared limit limited, device limit unlimited, grants present: grants raise only the limited side (Task 4, `Evaluate_AddsGrantToSharedOnly_WhenDeviceLimitIsUnlimited`).
- Large values: limit 1440 plus grants totalling 100 000 minutes and usage `long` values above `int.MaxValue` compute without overflow (Task 4, `Evaluate_ComputesInSeconds_WhenValuesExceedIntRange`).

---

### Task 1: Architecture and backlog documents for the new limit model

**Files:**
- Create: `docs/architecture/decisions/0027-device-and-shared-daily-limits.md`
- Create: `docs/architecture/decisions/0028-nodatime-time-zone-rules.md`
- Modify: `docs/architecture/decisions/README.md` (two index rows, status `Accepted`)
- Modify: `docs/architecture/overview.md` (sections 6.5, 7, 8.2, 8.4, 11, 12)
- Modify: `docs/backlog/epics/E05-policies.md`, `docs/backlog/README.md`, `docs/backlog/epics/E09-web-panel.md`, `docs/backlog/epics/E03-family.md`
- Modify: `.agents/project-context.md` (glossary `Policy` row)

**Interfaces:** none (documents only).

- [ ] **Step 1: Write ADR-0027** "Device and shared daily limits", format of `decisions/README.md` (Status, Context, Decision, Alternatives, Consequences). Status `Accepted`. Content from spec decisions 2 to 4 and "The rule": device limit per PC per weekday and shared limit per weekday, both 0 to 1440 or unlimited, both default unlimited; smaller remainder wins; grant targets (one PC or all PCs; PIN grants target their PC); variant A with the side effect stated; grants sum and never change an unlimited limit; other PCs' daily totals come in the sync payload (M2), until then the shared limit counts only the current PC. Alternatives: the old per-child mode `SharedAcrossDevices`/`PerDevice`; variant B (raise shared only up to the device limit, rejected: the child gets less than granted); grant only on the shared limit. Consequences: no limit mode; stored policy holds device limits per PC and a shared limit (E05-F02-S01); status is per PC (E05-F02-S02); eventual consistency across PCs as before ([ADR-0010](0010-offline-first-sync.md)).
- [ ] **Step 2: Write ADR-0028** "NodaTime for time zone rules in the policy engine". Status `Accepted`. Decision: `GameOver.Shared.Policy` resolves IANA IDs and day starts with NodaTime's embedded TZDB (`DateTimeZoneProviders.Tzdb`), internal only; public API uses BCL types. Context: server on Linux tzdata, PC on Windows where .NET maps IANA IDs to Windows zones ([.NET ICU time zone conversion](https://learn.microsoft.com/en-us/dotnet/core/extensions/globalization-icu#time-zone-conversion)); identical rules on both sides is the engine's purpose; difference between the two was not measured, it is the avoided risk. Alternatives: `TimeZoneInfo` (no dependency, platform data, hand-written skipped-midnight handling). Consequences: TZDB updates only with a NodaTime package update; a PC client a release behind the server may use an older TZDB (accepted, eventual consistency); Native AOT and trimming behavior of NodaTime is checked in the Windows publishing spike (overview section 13); Families should validate time zones with the same source (E03 note).
- [ ] **Step 3: Index rows** in `docs/architecture/decisions/README.md` for 0027 and 0028, status `Accepted`.
- [ ] **Step 4: Overview.** 6.5: name the engine `GameOver.Shared.Policy`, link ADR-0028. 7: `Policy` row: "child, version, shared limit per weekday, device limits per weekday for each PC of the child, rules (JSONB)" without limit mode; `TimeGrant` row: add "target: one PC or all PCs"; replace the paragraph starting "The parent chooses the limit mode per child" and its two bullets with the two-limit rule and grant targets in a few sentences, link ADR-0027; replace the sentence "Allowed time windows and extra time grants apply on every device in both modes." with "Allowed time windows apply on every PC of the child; extra time grants apply as described above." 8.2 step 3: "per-device daily totals of the child on other PCs". 8.4: PIN grant targets the PC it was entered on. 11: replace "Daily limit mode is a per-child parent setting: shared across PCs or per PC." with "Each PC of a child has its own daily limit, and a shared daily limit covers all PCs of the child; both default to unlimited (ADR-0027)." 12: replace the `SharedAcrossDevices` line with "Shared limit usage is the sum of per-device time, with eventual consistency (ADR-0027)."
- [ ] **Step 5: Backlog.** In `E05-policies.md`: E05-F01 description "inputs (device and shared limits, usage per PC, targeted grants, current instant, time zone)"; E05-F01-S01 acceptance criteria rewritten to the spec's inputs and outputs (keep the test coverage line, add device/shared/grant target cases); E05-F02-S01 criteria: policy holds device limits per PC of the child and a shared limit, 0 to 1440 or null per weekday, new children and newly mapped PCs default to unlimited; E05-F02-S02: status per PC of the child; E05-F04 row renamed "Shared limit", description "Shared daily limit across a child's PCs; server provides other devices' totals in the sync payload"; E05-F05 row: grants target one PC or all PCs, PIN grants target their PC. `docs/backlog/README.md` E05 summary: "limit modes" to "device and shared limits". `E09-web-panel.md` E09-F03: "limit mode" to "device and shared limits". `E03-family.md` E03-F01-S01 notes: add "Follow-up: validate the family time zone with NodaTime's TZDB, the source the policy engine uses ([ADR-0028](../../architecture/decisions/0028-nodatime-time-zone-rules.md)), so every accepted zone is known to the engine."
- [ ] **Step 6: Project context** glossary `Policy` row: "Versioned screen time rules of a child (daily limit per weekday for each PC and a shared daily limit across PCs, allowed time windows)".
- [ ] **Step 7: Verify** no stale references: `git grep -n -i "limit mode\|SharedAcrossDevices\|PerDevice" -- docs .agents ':!docs/superpowers'` prints only lines inside ADR-0027 that describe the replaced alternative.

### Task 2: Family day boundaries with NodaTime

**Files:**
- Modify: `src/Directory.Packages.props` (add `<PackageVersion Include="NodaTime" Version="3.3.7" />` to the first `ItemGroup`, alphabetical)
- Modify: `src/shared/policy/GameOver.Shared.Policy/GameOver.Shared.Policy.csproj` (`<PackageReference Include="NodaTime" />`)
- Create: `src/shared/policy/GameOver.Shared.Policy/Days/FamilyCalendar.cs`, `Days/FamilyDay.cs`, `Days/FamilyDayResult.cs`, `Days/UnknownTimeZoneError.cs`
- Test: `src/tests/unit/GameOver.Shared.Policy.UnitTests/Days/FamilyCalendarTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record UnknownTimeZoneError(string TimeZoneId);`
  - `public sealed record FamilyDay(DateOnly Date, DateTimeOffset Start, DateTimeOffset End);` (`Start`, `End` UTC; `End` = next day's start)
  - `public union FamilyDayResult(FamilyDay, UnknownTimeZoneError);`
  - `public static class FamilyCalendar { public static FamilyDayResult Day(DateTimeOffset now, string timeZoneId); }`

- [ ] **Step 1: Check license.** NodaTime 3.3.7 is Apache-2.0 on [NuGet](https://www.nuget.org/packages/NodaTime/3.3.7); confirm it is in `build/license-allowlist.json` (it is) and that the package restores for `net11.0`.
- [ ] **Step 2: Write failing tests** in `FamilyCalendarTests` (zone `Europe/Berlin` unless stated):
  - `Day_ReturnsLocalDateAndBounds_WhenNowIsMidday`: `2027-01-04T11:00Z` gives `Date 2027-01-04`, `Start 2027-01-03T23:00Z`, `End 2027-01-04T23:00Z`.
  - `Day_ReturnsNextDate_WhenUtcDateIsPreviousDay`: `2027-01-03T23:30Z` (local Monday 00:30) gives `2027-01-04`.
  - `Day_UsesNewDay_WhenNowIsLocalMidnight`: `2027-01-03T23:00Z` gives `2027-01-04`; `2027-01-03T22:59:59.9999999Z` gives `2027-01-03`.
  - `Day_Returns23HourDay_WhenDstStarts`: any instant on 2027-03-28 gives `Start 2027-03-27T23:00Z`, `End 2027-03-28T22:00Z`.
  - `Day_Returns25HourDay_WhenDstEnds`: 2027-10-31 gives `Start 2027-10-30T22:00Z`, `End 2027-10-31T23:00Z`.
  - `Day_ReturnsSameDay_WhenLocalTimeIsRepeated`: `2027-10-31T00:30Z` and `2027-10-31T01:30Z` both give `Date 2027-10-31`, `End 2027-10-31T23:00Z`.
  - `Day_IgnoresInputOffset_WhenSameInstantHasDifferentOffsets`: `2027-01-04T11:00Z` and `2027-01-04T16:00+05:00` give equal `FamilyDay`; returned `Start.Offset` and `End.Offset` are `TimeSpan.Zero`.
  - `Day_StartsAtFirstValidInstant_WhenMidnightIsSkipped`: `America/Santiago` on 2024-09-08 (clocks go 00:00 to 01:00 local); `Start` is local 01:00 (`2024-09-08T04:00Z`). Confirm the transition with NodaTime before fixing the values; if TZDB shows otherwise, pick another TZDB zone and date with a midnight gap and note it in the test name's condition.
  - `Day_ReturnsUnknownTimeZone_WhenIdIsNotInTzdb`: `[TestCase("Not/AZone")]`, `[TestCase("W. Europe Standard Time")]`; result `ShouldBeOfType<UnknownTimeZoneError>()` with `TimeZoneId` equal to the input.
  - `Day_Throws_WhenTimeZoneIdIsNull`: `ArgumentNullException`.
- [ ] **Step 3: Run** `dotnet test --project tests/unit/GameOver.Shared.Policy.UnitTests/GameOver.Shared.Policy.UnitTests.csproj`. Expected: build fails (types missing).
- [ ] **Step 4: Implement `FamilyCalendar.Day`.** `DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZoneId)`; `Instant.FromDateTimeOffset(now)`; local date = `instant.InZone(zone).Date`; `Start = zone.AtStartOfDay(date)`, `End = zone.AtStartOfDay(date.PlusDays(1))`, both `.ToInstant().ToDateTimeOffset()`; `DateOnly` from the `LocalDate`.
- [ ] **Step 5: Run** the same command. Expected: all pass.

### Task 3: Daily limits per weekday

**Files:**
- Create: `src/shared/policy/GameOver.Shared.Policy/Limits/DailyLimits.cs`
- Test: `src/tests/unit/GameOver.Shared.Policy.UnitTests/Limits/DailyLimitsTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record DailyLimits` with `public const int MaxMinutes = 1440;`, `public static DailyLimits Unlimited { get; }`, `public static DailyLimits Create(int? monday, int? tuesday, int? wednesday, int? thursday, int? friday, int? saturday, int? sunday)`, and `public int? For(DayOfWeek day)` (minutes, `null` = unlimited). Value equality must hold for two instances with the same seven values (if storage is a collection, override equality, or store seven properties).

- [ ] **Step 1: Write failing tests:**
  - `Create_ReturnsLimitPerDay_WhenValuesAreInRange`: `Create(60, 0, 1440, null, 30, 120, 90)`; `For(Monday)` 60, `For(Tuesday)` 0, `For(Wednesday)` 1440, `For(Thursday)` null, `For(Sunday)` 90.
  - `Create_Throws_WhenLimitIsOutOfRange`: `[TestCase(-1)]`, `[TestCase(1441)]` on any one day: `ArgumentOutOfRangeException`.
  - `Unlimited_ReturnsNull_WhenAnyDayIsRead`: all seven days null.
  - `Equals_ReturnsTrue_WhenValuesAreEqual`: two `Create` calls with the same values are equal.
- [ ] **Step 2: Run** the test project. Expected: build fails.
- [ ] **Step 3: Implement** `DailyLimits` in `Limits/DailyLimits.cs`.
- [ ] **Step 4: Run** the test project. Expected: all pass.

### Task 4: Daily limit evaluation

**Files:**
- Create in `src/shared/policy/GameOver.Shared.Policy/Limits/`: `DailyLimitPolicy.cs`, `DeviceUsage.cs`, `GrantedTime.cs`, `DailyLimitInput.cs`, `DailyLimitEvaluation.cs`, `DailyLimitResult.cs`, `DailyLimitEngine.cs`
- Test: `src/tests/unit/GameOver.Shared.Policy.UnitTests/Limits/DailyLimitEngineTests.cs`, plus a test-local builder for inputs (for example `Limits/DailyLimitInputBuilder.cs`) so each test stays within the method size rule

**Interfaces:**
- Consumes: `FamilyCalendar.Day`, `FamilyDay`, `UnknownTimeZoneError` (Task 2); `DailyLimits` (Task 3).
- Produces:
  - `public sealed record DailyLimitPolicy(DailyLimits Device, DailyLimits Shared);`
  - `public sealed record DeviceUsage(Guid DeviceId, long Seconds);`
  - `public sealed record GrantedTime(int Minutes, Guid? DeviceId);` (`null` = all PCs)
  - `public sealed record DailyLimitInput { required DailyLimitPolicy Policy; required Guid DeviceId; required IReadOnlyList<DeviceUsage> Usage; required IReadOnlyList<GrantedTime> Grants; required DateTimeOffset Now; required string TimeZoneId; }` (`init` properties)
  - `public sealed record DailyLimitEvaluation(bool AllowedNow, long? SecondsLeft, DateOnly LocalDate, DateTimeOffset NextDayStart);`
  - `public union DailyLimitResult(DailyLimitEvaluation, UnknownTimeZoneError);`
  - `public static class DailyLimitEngine { public static DailyLimitResult Evaluate(DailyLimitInput input); }`

Default test inputs unless stated: zone `Europe/Berlin`, `Now = 2027-01-04T11:00Z` (Monday), evaluated PC `laptop`, another PC `desktop`, limits on Monday.

- [ ] **Step 1: Write failing tests** (minutes and hours converted to seconds in assertions):
  - `Evaluate_ReturnsUnlimited_WhenBothLimitsAreUnlimited`: `SecondsLeft` null, `AllowedNow` true, `LocalDate 2027-01-04`, `NextDayStart 2027-01-04T23:00Z`.
  - `Evaluate_ReturnsUnlimited_WhenBothLimitsAreUnlimitedAndGrantsExist`: grants 30 for all and 30 for laptop: still null.
  - `Evaluate_UsesLimitOfLocalWeekday_WhenUtcDateDiffers`: Sunday limit 10, Monday limit 120 (device), `Now 2027-01-03T23:30Z`: `SecondsLeft 7200`, `LocalDate 2027-01-04`.
  - `Evaluate_UsesNewDay_WhenNowIsLocalMidnight`: Sunday device limit 10, Monday 120, `Now 2027-01-03T23:00Z`: `LocalDate 2027-01-04`, `SecondsLeft 7200`, `NextDayStart 2027-01-04T23:00Z`.
  - `Evaluate_UsesPreviousDay_WhenNowIsOneTickBeforeLocalMidnight`: same limits, `Now 2027-01-03T22:59:59.9999999Z`: `LocalDate 2027-01-03`, `SecondsLeft 600`, `NextDayStart 2027-01-03T23:00Z`.
  - `Evaluate_KeepsFullLimit_WhenDayIs23Hours`: Sunday 2027-03-28 device limit 1440, no usage, `Now 2027-03-28T10:00Z`: `SecondsLeft 86400`, `NextDayStart 2027-03-28T22:00Z`.
  - `Evaluate_ReturnsNextDayStart_WhenNowIsOnDstDay`: Sunday 2027-10-31: `NextDayStart 2027-10-31T23:00Z`.
  - `Evaluate_ReturnsNotAllowed_WhenLimitIsZero`: device 0: `SecondsLeft 0`, `AllowedNow` false.
  - `Evaluate_ReturnsGrantOnly_WhenLimitIsZeroAndGrantExists`: device 0, grant 30 for laptop: `1800`, allowed.
  - `Evaluate_ReturnsDeviceRemainder_WhenDeviceLimitIsSmaller`: device 60, shared 120, laptop usage 600: `3000`.
  - `Evaluate_ReturnsSharedRemainder_WhenSharedLimitIsSmaller`: device 120, shared 60, laptop usage 600: `3000`.
  - `Evaluate_ReturnsSharedRemainder_WhenDeviceLimitIsUnlimited`: device null, shared 60, usage 600: `3000`.
  - `Evaluate_ReturnsDeviceRemainder_WhenSharedLimitIsUnlimited`: device 60, shared null, usage 600: `3000`.
  - `Evaluate_CountsOtherDevicesAgainstSharedLimitOnly_WhenUsageHasSeveralDevices`: device 60, shared 120; laptop 1800, desktop 3600: device side 1800, shared side 1800: `1800`. Second case shared 90: shared side 0: `0`, not allowed.
  - `Evaluate_AddsGrantToBothLimits_WhenGrantIsForAllDevices`: device 60, shared 60, laptop usage 3600, grant 30 for all: `1800`.
  - `Evaluate_AddsGrantToDeviceAndSharedLimit_WhenGrantIsForThisDevice` (spec worked example): device 120, shared 150, laptop 7200, desktop 1800, grant 60 for laptop: `3600`; same input without the grant: `0`, not allowed.
  - `Evaluate_AddsGrantToSharedLimitOnly_WhenGrantIsForAnotherDevice`: device 60, shared 60, laptop usage 3600, grant 30 for desktop: device side 0: `0`; with device 120 instead: `1800`.
  - `Evaluate_SumsGrants_WhenSeveralGrantsTargetDifferentDevices`: device 60, shared 60, laptop 3600, grants 60 for laptop and 60 for desktop: device side 3600, shared side `(60+120)*60 - 3600 = 7200`: `3600`; plus desktop usage 6000: shared side 1200: `1200`.
  - `Evaluate_AddsGrantToSharedOnly_WhenDeviceLimitIsUnlimited`: device null, shared 60, usage 3600, grant 30 for laptop: `1800`.
  - `Evaluate_ReturnsZeroAndNotAllowed_WhenUsageExceedsLimit`: device 60, usage 5000: `0`, not allowed.
  - `Evaluate_ReturnsZeroAndNotAllowed_WhenUsageEqualsLimit`: device 60, usage 3600: `0`, not allowed.
  - `Evaluate_ComputesInSeconds_WhenValuesExceedIntRange`: device 1440, shared null, grants 100 000 minutes for all: `SecondsLeft 6_086_400`; usage `3_000_000_000` on laptop: `0`.
  - `Evaluate_TreatsDeviceAsUnused_WhenUsageHasNoEntryForIt`: device 60, usage only desktop 1800, shared null: `3600`.
  - `Evaluate_ReturnsUnknownTimeZone_WhenIdIsNotInTzdb`: `"Not/AZone"`, `"W. Europe Standard Time"`: `ShouldBeOfType<UnknownTimeZoneError>()`.
  - `Evaluate_Throws_WhenUsageIsNegative` (`ArgumentOutOfRangeException`), `Evaluate_Throws_WhenGrantMinutesAreBelowOne` (`[TestCase(0)]`, `[TestCase(-5)]`, `ArgumentOutOfRangeException`), `Evaluate_Throws_WhenDeviceRepeatsInUsage` (`ArgumentException`), `Evaluate_Throws_WhenInputIsNull` (`ArgumentNullException`).
  - `Evaluate_ReturnsEqualResults_WhenCalledTwiceWithSameInput`: two calls, results equal by value.
- [ ] **Step 2: Run** the test project. Expected: build fails.
- [ ] **Step 3: Implement `DailyLimitEngine.Evaluate`** following "The rule" in the spec: validate, call `FamilyCalendar.Day(input.Now, input.TimeZoneId)` and return its `UnknownTimeZoneError` early, pick both limits by `Date.DayOfWeek`, compute each limited side in `long` seconds, take the minimum, clamp at 0. Split into private steps (validate, grant totals, side remainder) to meet the method size rule.
- [ ] **Step 4: Run** the test project. Expected: all pass.

### Task 5: Verification and story status

**Files:**
- Modify: `docs/backlog/epics/E05-policies.md` (E05-F01-S01 `Status: Done`)
- Modify: `.agents/rules/tests.md` only if a test helper is reusable outside its test class (the input builder is test-local: do not list it)

- [ ] **Step 1: Format** `dotnet csharpier format .` then `dotnet csharpier check .`. Expected: no changes reported by the check.
- [ ] **Step 2: Build** `dotnet build linux.slnf`. Expected: 0 warnings, 0 errors. Then `dotnet build GameOver.slnx` on Windows (the Windows Application project references `GameOver.Shared.Policy`). Expected: 0 warnings, 0 errors.
- [ ] **Step 3: Tests** `dotnet test --project tests/unit/GameOver.Shared.Policy.UnitTests/GameOver.Shared.Policy.UnitTests.csproj` and `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: all pass.
- [ ] **Step 4: Inspection gate** `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: pass with no warnings or errors.
- [ ] **Step 5: License check** of NodaTime with the CI license script in `build/` (find it with `git grep -l license-allowlist build .github`), run as CI runs it. Expected: no violations.
- [ ] **Step 6: Purity review**: `git grep -n "TimeProvider\|DateTime.Now\|DateTime.UtcNow\|TimeZoneInfo\|System.IO" -- src/shared/policy` prints nothing. Read the project's static members: only methods, constants, and `static readonly` immutable values (such as `DailyLimits.Unlimited`).
- [ ] **Step 7: Set** E05-F01-S01 `Status: Done` in `docs/backlog/epics/E05-policies.md`.

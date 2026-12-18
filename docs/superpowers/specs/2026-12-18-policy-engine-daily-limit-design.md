# Policy engine: daily limit (design)

Story: E05-F01-S01
Communication: branch `comm/e05-f01-s01`, file `communication.md`, script `.agents/scripts/story-comm.sh`

## Intent

`GameOver.Shared.Policy` gets its first code: a pure, deterministic evaluation of a child's daily limit on one PC. The Windows service uses it to enforce, the server uses it to show the parent what the PC enforces (overview 6.5, [ADR-0017](../../architecture/decisions/0017-independent-web-panel.md)). Both must get the same answer for the same inputs, on Linux and on Windows.

## Goals, non-goals, anti-goals

- Goal: given the limits, usage, grants, the current instant, and the family time zone, return allowed now, seconds left (or unlimited), the local date, and the instant the next family day starts.
- Goal: one public function that tells callers which family day an instant belongs to, so usage and grants are summed on the same day boundaries the engine uses.
- Non-goal: allowed time windows (E05-F01-S02, M2), storage, API endpoints, sync payload, delivery of other devices' totals (M2). Lock now, time requests.
- Anti-goal: any I/O, clock access, static mutable state, or dependency on the machine's time zone data. A result that differs between server and PC for the same inputs.

## Owner decisions (2026-12-18)

1. **Time zone rules from NodaTime** (Apache-2.0, on the [ADR-0011](../../architecture/decisions/0011-license-agpl.md) allowlist), not `TimeZoneInfo`. Reason: NodaTime embeds its own IANA TZDB, so the server (Linux tzdata) and the PC (Windows translates IANA IDs to Windows zones with its own rules, see [.NET ICU time zone conversion](https://learn.microsoft.com/en-us/dotnet/core/extensions/globalization-icu#time-zone-conversion)) use identical rules. Whether `TimeZoneInfo` actually differs between the two for our zones was not tested; it is the risk being avoided. NodaTime also gives the start of a day where midnight does not exist. NodaTime stays internal to the engine: the public API uses only BCL types (`DateTimeOffset`, `DateOnly`, `DayOfWeek`, `string` time zone ID). Needs a new ADR (approved, see Documentation changes).
2. **Two limits instead of a limit mode.** The per-child limit mode (`SharedAcrossDevices` or `PerDevice`) is removed. A child has:
   - a **device limit** per PC: its own daily limit per weekday for each PC mapped to the child;
   - a **shared limit**: one daily limit per weekday on the sum of the child's time across all PCs.
   Both are 0 to 1440 minutes per weekday or unlimited; **both default to unlimited** (new child, newly mapped PC). On a PC the child has the smaller of the two remainders. Replaces the owner decision in overview section 11 ("Daily limit mode is a per-child parent setting"). Needs a new ADR (approved).
3. **Other devices' usage is an engine input now.** The engine takes usage per device. Until M2 delivers other devices' totals, callers pass only the current PC, and the shared limit is checked against that PC's usage alone.
4. **Grants have a target**: one PC or all PCs. A PIN grant is entered on a PC and always targets that PC.
   - Grant for all PCs of X minutes: +X on the shared limit and +X on every device limit.
   - Grant for one PC of X minutes (variant A): +X on that PC's device limit and +X on the shared limit, so that PC gets exactly X more minutes no matter where the child spent time before. Side effect accepted: the raised shared limit can also let other PCs use up to X of it, if their device limits allow; the X minutes can only be spent once.
   - A grant never changes an unlimited limit.
5. **Follow-up note, not in this story:** Families validates the family time zone with `TimeZoneInfo` (E03-F01-S01); it should validate with the same source as the engine so every accepted zone is known to the engine. Recorded as a note in the backlog (see Documentation changes).

## The rule

For PC `D` on family day `d` with weekday `w`:

- `deviceLimit = DeviceLimits[w]`, `sharedLimit = SharedLimits[w]` (minutes or unlimited).
- `allGrants` = minutes of grants for all PCs; `thisGrants` = minutes of grants for `D`; `anyDeviceGrants` = sum of minutes of every grant that targets a single PC, whichever PC (including `D`). All three are sums: two grants of 1 h for two different PCs raise the shared limit by 2 h, because each grant independently gives its PC its full minutes (decision 4).
- `effectiveDevice = deviceLimit + allGrants + thisGrants` (unlimited stays unlimited).
- `effectiveShared = sharedLimit + allGrants + anyDeviceGrants` (unlimited stays unlimited).
- `deviceLeft = effectiveDevice * 60 - usage(D)`; `sharedLeft = effectiveShared * 60 - sum of usage over all PCs given`.
- `secondsLeft = max(0, min(deviceLeft, sharedLeft))` over the limited sides; unlimited when both are unlimited.
- `allowedNow = secondsLeft is unlimited or secondsLeft > 0`.
- The weekday is the weekday of the family-local date of `now`. A limit does not depend on the day's length: 23- and 25-hour DST days have the same limit.
- `nextDayStart` = start of the next local date in the family zone (NodaTime `AtStartOfDay`, so the first instant of the day when midnight is skipped), returned as a UTC `DateTimeOffset`.

Worked example (also a test): device limit laptop 2 h, shared 2.5 h; usage desktop 0.5 h, laptop 2 h; grant 1 h for the laptop. Laptop: `min(3 h - 2 h, 3.5 h - 2.5 h)` = 1 h left. Without the grant: 0 left, not allowed.

## Public API (shape agreed; exact names are the builder's call within these rules)

All public, namespace `GameOver.Shared.Policy` with domain subfolders (for example `Days/`, `Limits/`).

- `DailyLimits`: daily limit per `DayOfWeek`, each `int?` minutes (null = unlimited), validated 0 to 1440 on creation (`ArgumentOutOfRangeException` otherwise); `DailyLimits.Unlimited`; lookup by `DayOfWeek`.
- `DailyLimitPolicy(DailyLimits Device, DailyLimits Shared)`: the limits that apply to one child on one PC.
- `DeviceUsage(Guid DeviceId, long Seconds)`: a PC's usage on the family day.
- `GrantedTime(int Minutes, Guid? DeviceId)`: a grant on the family day; `null` device = all PCs.
- `DailyLimitInput`: policy, the evaluated PC's `DeviceId`, usage list, grants list, `Now` (`DateTimeOffset`), `TimeZoneId` (IANA).
- `DailyLimitEvaluation(bool AllowedNow, long? SecondsLeft, DateOnly LocalDate, DateTimeOffset NextDayStart)`; `null` seconds = unlimited.
- `UnknownTimeZoneError(string TimeZoneId)`: `sealed record`. It cannot implement `IError` (`GameOver.BuildingBlocks.Contracts` is a server project and shared projects reference only shared projects); the name still ends with `Error`.
- `DailyLimitEngine.Evaluate(DailyLimitInput) -> union DailyLimitResult(DailyLimitEvaluation, UnknownTimeZoneError)`. Static class, pure.
- `FamilyCalendar.Day(DateTimeOffset now, string timeZoneId) -> union FamilyDayResult(FamilyDay, UnknownTimeZoneError)`; `FamilyDay(DateOnly Date, DateTimeOffset Start, DateTimeOffset End)`, `End` = next day's start, both UTC. `Evaluate` uses the same function, so callers and the engine agree on boundaries.

Input contract:
- Callers pass only usage and grants of the family day returned by `FamilyCalendar.Day` for the same `now`; the engine does not filter by date.
- The evaluated PC missing from the usage list means 0 seconds on it.
- Programmer errors throw (ADR-0013, `csharp-style.md`): null arguments, negative usage seconds, grant minutes below 1, the same `DeviceId` twice in the usage list, limit outside 0 to 1440. An unknown time zone ID is an expected error (version skew of TZDB or bad synced data) and is returned as `UnknownTimeZoneError`.
- The time zone ID is resolved with NodaTime's embedded TZDB (`DateTimeZoneProviders.Tzdb.GetZoneOrNull`); Windows zone IDs are unknown.

Why a static function: the engine has no state and no dependencies, so an interface for DI adds nothing; the server and the service wrap it where they need a seam. A `static` class is not resolved from DI, so the interface rule in `csharp-style.md` does not apply.

## Constraints

- `net11.0`, C# 15 per `.agents/rules/csharp.md` and `csharp-style.md`; `backend.md` applies to `src/shared/**`.
- `GameOver.Shared.Policy` references no project except other shared projects (architecture tests); NodaTime is the only package it adds. Pin it in `src/Directory.Packages.props` (latest stable at design time: 3.3.7, from [NuGet](https://www.nuget.org/packages/NodaTime)), license check per `build/license-allowlist.json`.
- Server and PC use the same pinned NodaTime version from the same repository; a PC client one release behind the server can use an older TZDB. Accepted as eventual consistency, like cross-device usage. Note it in the ADR.
- Windows client publishing (Native AOT versus self-contained, overview 13) is not decided; NodaTime's trimming and AOT behavior is unknown here and is checked by that spike, not this story. Note it in the ADR.
- No tests depend on the machine's time zone or clock.

## Acceptance criteria and tests

All are unit tests in `src/tests/unit/GameOver.Shared.Policy.UnitTests` (`.agents/rules/tests.md`, Choosing the test level): the engine is a pure function, nothing needs a host or database, and the story adds no endpoint, so the integration minimum does not apply. Table tests with NUnit `[TestCase]` / `[TestCaseSource]`; no property-based library (no new test dependency). Instants in tests are written as UTC literals with the expected local time in a comment or the case name.

| # | Criterion | Tests (method names follow `Method_Outcome_WhenCondition`) |
|---|---|---|
| 1 | Unlimited when both limits are unlimited, grants change nothing | `Evaluate_ReturnsUnlimited_WhenBothLimitsAreUnlimited`, `..._WhenBothLimitsAreUnlimitedAndGrantsExist` |
| 2 | Weekday limit picked from the family-local date | `Evaluate_UsesLimitOfLocalWeekday_WhenUtcDateDiffers` (UTC Sunday 23:30 is Monday 00:30 in Berlin) |
| 3 | Midnight rollover | `Evaluate_UsesNewDay_WhenNowIsLocalMidnight`, `Evaluate_UsesPreviousDay_WhenNowIsOneTickBeforeLocalMidnight`; `NextDayStart` and `LocalDate` asserted |
| 4 | DST start and end in `Europe/Berlin` | `Day_Returns23HourDay_WhenDstStarts` (2027-03-28), `Day_Returns25HourDay_WhenDstEnds` (2027-10-31), `Evaluate_KeepsFullLimit_WhenDayIs23Hours`, `Evaluate_ReturnsNextDayStart_WhenNowIsOnDstDay` |
| 5 | Day start when midnight does not exist | `Day_StartsAtFirstValidInstant_WhenMidnightIsSkipped` (a TZDB zone whose transition skips 00:00, for example `America/Santiago` on 2024-09-08; the builder verifies the date against NodaTime) |
| 6 | Limit 0 | `Evaluate_ReturnsNotAllowed_WhenLimitIsZero`, `Evaluate_ReturnsGrantOnly_WhenLimitIsZeroAndGrantExists` |
| 7 | Device limit, shared limit, the smaller wins | `Evaluate_ReturnsDeviceRemainder_WhenDeviceLimitIsSmaller`, `..._SharedRemainder_WhenSharedLimitIsSmaller`, `..._WhenDeviceLimitIsUnlimited`, `..._WhenSharedLimitIsUnlimited` |
| 8 | Other devices count only against the shared limit | `Evaluate_CountsOtherDevicesAgainstSharedLimitOnly_WhenUsageHasSeveralDevices` |
| 9 | Grant for all PCs raises both limits | `Evaluate_AddsGrantToBothLimits_WhenGrantIsForAllDevices` |
| 10 | Grant for this PC raises this device limit and the shared limit (variant A, worked example) | `Evaluate_AddsGrantToDeviceAndSharedLimit_WhenGrantIsForThisDevice` |
| 11 | Grant for another PC raises only the shared limit | `Evaluate_AddsGrantToSharedLimitOnly_WhenGrantIsForAnotherDevice` |
| 11a | Grants are summed, including grants for several different PCs | `Evaluate_SumsGrants_WhenSeveralGrantsTargetDifferentDevices` (1 h for this PC and 1 h for another PC: device limit +1 h, shared limit +2 h) |
| 12 | Usage over the limit gives 0, not negative | `Evaluate_ReturnsZeroAndNotAllowed_WhenUsageExceedsLimit` |
| 13 | Unknown time zone is an expected error | `Evaluate_ReturnsUnknownTimeZone_WhenIdIsNotInTzdb` (`"Not/AZone"`, `"W. Europe Standard Time"`), same for `Day` |
| 14 | Programmer errors throw | `Create_Throws_WhenLimitIsOutOfRange` (-1, 1441; 0 and 1440 accepted), `Evaluate_Throws_WhenUsageIsNegative`, `..._WhenGrantMinutesAreBelowOne`, `..._WhenDeviceRepeatsInUsage` |
| 15 | Missing evaluated PC in usage means 0 | `Evaluate_TreatsDeviceAsUnused_WhenUsageHasNoEntryForIt` |
| 16 | Deterministic | `Evaluate_ReturnsEqualResults_WhenCalledTwiceWithSameInput` (records compare by value); purity is by construction: no `TimeProvider`, `DateTime.Now`, I/O, or static mutable fields (reviewed) |

## Documentation changes (part of this story, approved by the owner)

- New ADR `0027-device-and-shared-daily-limits.md` (status Accepted): two limits instead of a limit mode, defaults unlimited, grant targets and variant A, usage of other PCs through the sync payload (M2). Context: the old either/or mode in overview 7 and 11. Index entry in `docs/architecture/decisions/README.md`.
- New ADR `0028-nodatime-time-zone-rules.md` (status Accepted): NodaTime embedded TZDB for the policy engine, internal to `GameOver.Shared.Policy`; alternatives (`TimeZoneInfo`); consequences (TZDB updates only with the package, version skew between server and PC, AOT check deferred to the Windows publishing spike). Index entry.
- `docs/architecture/overview.md`: section 6.5 policy engine name `GameOver.Shared.Policy` and NodaTime link; section 7 Policy entity (shared limit per weekday, device limits per PC, no limit mode), TimeGrant (target: one PC or all PCs; PIN grants target their PC), replace the limit mode paragraph with the two-limit rule and variant A; section 8.2 sync payload wording ("usage of the child from other devices"), 8.4 PIN grant targets its PC; section 11 replace the limit mode decision with the new one (link ADR-0027); section 12 replace the `SharedAcrossDevices` default line.
- `docs/backlog/epics/E05-policies.md`: E05-F01 description; E05-F01-S01 acceptance criteria rewritten to the inputs above, status `Done` at the end; E05-F04 renamed to "Shared limit" (shared limit per weekday and other devices' totals in the sync payload); E05-F02-S01 policy shape (device limits per PC and shared limit, both default unlimited); E05-F02-S02 status per PC of the child; E05-F05 grant target (one PC or all PCs). `docs/backlog/README.md` E05 summary ("limit modes" to "device and shared limits"); `docs/backlog/epics/E09-web-panel.md` E09-F03 ("limit mode" to "device and shared limits").
- `docs/backlog/epics/E03-family.md`, E03-F01-S01 notes: follow-up that time zone validation should use the policy engine's source (NodaTime TZDB) so every accepted zone is known to the engine.
- `.agents/project-context.md`: glossary Policy line (device and shared limits).
- `.agents/rules/tests.md`: nothing unless a reusable helper is added.

## Approvals

- New dependency NodaTime: approved by the owner.
- ADR-0027 and ADR-0028: approved by the owner (content as above).
- No new kind of child data: per-device usage totals were already in the design (overview 7, sync payload); grant targets reference a device ID.
- No hosting cost, no rules change.

## Left to the builder

- Exact type and folder names within the shape above, file split, private helpers.
- How `DailyLimits` stores its seven values.
- Which zone and date prove the skipped-midnight case, verified against NodaTime's TZDB.

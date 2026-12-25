# Day boundary from server time design

Story: E06-F03-S02
Communication: comm/e06-f03-s02

The channel is local (`story-comm.sh init --local`): the developer works in this clone or one of its worktrees. `send` and `wait` find it on their own and push nothing.

## Intent

The Windows service knows the current time and the family's date without trusting the PC's clock, so that the daily limit starts again at the family's midnight, and time spent around midnight counts for the right day. Product principle: a child loses time only through parents' rules, never through a fault of the clock or of Game Over.

Non-goals: the sync request itself (E06-F06), enforcement and warnings (E06-F04-S01), clock tamper detection (E08-F02), idle detection, any server change.

Anti-goals: a child blocked because the date is unknown; a wrong clock that costs the child the next day's time after the PC was online again.

## Decisions taken with the owner

1. After a start without a connection the service trusts the PC's clock, even when it shows tomorrow and the child gets a new daily limit. Reason: children rarely stay offline for long.
2. Every start of the service, after a reboot or not, begins unverified and stays so until server time arrives. Reason: one rule, no detection of reboots; sync at start verifies the time quickly.
3. The time never starts before the last known moment, which is stored locally. Reason: a clock that fell back (empty battery) would give a new limit and records in the wrong year. Proposed by the designer, no objection.
4. When server time arrives, usage recorded in the current run is moved to the real time, even when this uses up today's limit at once. Records of earlier runs stay as they are, because their error is unknown. Reason: otherwise the child loses tomorrow's time through a clock fault.
5. A block is never sudden: when time runs out unexpectedly during use (moved records, sync, a limit changed by a parent), the child is warned first and gets time to leave the game. This belongs to E06-F04-S01, whose design also sets the length. This story only records the requirement there.
6. Usage is divided by day when it is summed (approach A).
7. A sleep of more than 30 seconds ends the interval, at the cost of at most one uncounted step, in the child's favour.

## Approaches

| Approach | Trade-off | Verdict |
|---|---|---|
| A. Store whole intervals, compute the share of a day when summing | Moved records and a changed time zone need no extra work; server and PC share one function. Consumers must call it instead of adding durations | **Chosen by the owner** |
| B. Split the interval at midnight when recording | Simple sums, but moved records and a changed time zone need a new split | Rejected |
| C. Store the local date in the interval | Simplest query, but the date must be recomputed on every change, and the server must trust it | Rejected |

## Design

### Time source

Two clocks count from the start of Windows: `IUnbiasedClock` (existing, stops during sleep) measures durations, and a new port `IUptimeClock` (continues during sleep and hibernation) carries the current time. Its adapter calls `GetTickCount64` from `kernel32.dll`, which Microsoft names for [elapsed time that accounts for sleep](https://learn.microsoft.com/en-us/windows/win32/sysinfo/interrupt-time). Do not use `Environment.TickCount64`: its behavior during sleep in .NET 11 was not checked. `QueryInterruptTime` is not exported by `kernel32.dll` (checked on Windows 11 build 26300).

`ServiceClock` (singleton, in memory, thread-safe) holds an anchor: a UTC time and the uptime at that moment. Now is the anchor time plus the uptime passed since.

- Start: the anchor is the later of the PC's UTC clock and the stored last known moment. The time is unverified. The PC's clock is read only here, so the error of the whole run is one constant.
- Server time arrives: the anchor becomes the server time and the time is verified for the rest of the run. The first time, the clock keeps the correction: new now minus old now. Later server times only replace the anchor; the correction of the run does not change.
- One read returns now, whether it is verified, the correction (only when verified), and the ID of the run, all from one consistent state. The run ID is a new GUID per process.

Network delay of the server time is ignored: seconds do not matter here.

### Family day

The clock also holds the family time zone ID. The family day of now comes from `FamilyCalendar.Day`. Before the first sync there is no time zone, and the day is an explicit "unknown" value. Consumers must not block on it. Nothing is counted then anyway, because `controlled_accounts` is empty too.

A time zone ID that `FamilyCalendar` does not know is refused: the previous one stays, one warning is logged without the ID, and the server time is still accepted.

### Entry point for sync

A scoped service takes server time and time zone ID, updates the clock, and changes the stored state. It does not commit; its caller does, as for `IDeviceCredentials`. E06-F06-S02 calls it. When the commit fails, the clock in memory is still right.

### Stored state

One new table with one row (fixed ID, as `StoredDeviceCredential`): last known moment and time zone ID, both nullable. The migration inserts the empty row, so accounting and sync, which run in separate scopes, only ever update it and cannot collide on an insert. Accounting changes only the last known moment; only the sync entry point changes the time zone, so a failed read at start never erases it.

- The last known moment is the clock's now. Accounting (a step, and closing at a start or stop) writes it when it differs from the stored one by a minute or more, so it is at most about a minute old after a stop. The sync entry point writes it always. Closing does not write it always, because a written row is taken as the proof that saving works again after a failure. It moves back only while the time is verified: server time corrects a clock that was ahead. While unverified it only moves forward, so a failed read at start cannot replace it with the time of a PC clock that fell back.
- It is loaded before the first accounting operation of a run. When the read fails, the service starts with the PC's clock and no time zone until the next sync; the failure is reported through the existing `ILocalDatabaseGuard` path and does not end the service.

### Recording

- The start of a new interval is the clock's now minus the first gap, instead of the PC's clock.
- `UsageInterval` gets a nullable `ProvisionalRun`: the run ID when it was recorded with unverified time, otherwise null.
- In every step, and when the open intervals are closed (also at a stop), when the time is verified, the intervals whose `ProvisionalRun` is the current run are moved by the correction and the field is cleared. This happens in the same save as the step, so a failed save is repeated by the next step and never applied twice. It includes the open interval, which continues.
- Intervals of earlier runs keep their value and are never moved.
- `UsageMeter` drops a gap when the uptime gap is above 30 seconds, as it already does for the unbiased gap. The open interval is then closed and a new one starts, so start plus duration is the real end of an interval.

### Usage of today

- `FamilyDay` in `GameOver.Shared.Policy` gets a pure function: the part of an interval (start, duration) that lies inside the day.
- A scoped query in the client returns, for a SID, the family day, the counted time in it (open interval included), and whether the time is verified, or "day unknown". E06-F04-S01 uses it.
- EF Core cannot compare `DateTimeOffset` or `TimeSpan` [in SQLite](https://learn.microsoft.com/en-us/ef/core/providers/sqlite/limitations). The specification filters by SID (with an index) and the code does the rest. The number of rows is bounded by what sync has not uploaded yet.

### Logs

One information entry when the time becomes verified, with the correction in whole seconds. One when the start uses the stored moment because the PC's clock is behind it. No SID, no time zone.

### Migration

One additive migration: the new table, the nullable column, and indexes on SID and on `ProvisionalRun`. The previous release keeps working on the new schema (ADR-0026).

## Accepted limits

- Offline with a clock that is wrong and behind: each start continues from the last known moment, so days pass only while the PC runs, and a new daily limit can come late. Ends with the next sync.
- Offline with a clock that was ahead once: the last known moment is ahead too, with the same effect until the next sync.
- For up to one step (5 seconds) after server time arrives, today's usage does not include the moved records yet.
- An unverified run that ends before server time arrives keeps its times forever.

## Acceptance criteria and tests

| Criterion | Proof | Level |
|---|---|---|
| Now comes from server time plus uptime | clock tests: advances with uptime, also over a sleep; a changed PC clock has no effect after the start | unit |
| Unverified before the first server time | PC clock used; later stored moment wins; verified after server time; correction set once, positive and negative | unit |
| Local date from the family time zone | day before and after midnight; no time zone; unknown time zone keeps the previous one and logs no ID | unit |
| Usage belongs to the right date across midnight | `FamilyDay` function: inside, before, after, across the start, across the end, touching the bounds, a 23-hour and a 25-hour day | unit |
| Usage of today | sums over midnight, only the given SID, open interval included; day unknown | integration (real SQLite), unit |
| Records of the run are moved | recorder: closed and open intervals moved once, also by a stop right after server time arrives; earlier runs and verified records untouched; a failed save repeated | integration |
| Sleep ends the interval | meter: uptime gap of 30 seconds counts, above it is dropped while the unbiased gap is small | unit |
| Real uptime clock | value advances and is not behind the unbiased clock | integration |
| State survives a restart | time zone and last known moment restored from SQLite; minute threshold, moves back after server time, stored time zone never erased | integration, unit |
| Wiring | host: start loads the state before the first step; server time through the entry point moves records at the next step; failed read at start does not end the host | integration |
| No SID and no time zone in logs | log capture on the clock and on the running host; the recorder and time keeping write no logs of their own | unit, integration |
| Migration | upgrade of a database with intervals of the previous schema keeps them | integration |

There is no family-scoped endpoint, so there are no cross-family tests. All behavior is tested by handing server time to the entry point; no server is needed.

Manual cases for `windows-sessions.md`: with a controlled child, turn the PC's clock back a day as administrator and restart the service (new intervals do not start in the past); turn it back while the service runs (no effect on the next interval); sleep for over 30 seconds without a lock (the interval ends, a new one starts). The last case needs a real PC, because the test VM has no sleep states.

## Documentation, dependencies, data

- ADR-0010: dated update with the time source, the unverified state, the last known moment, the moved records, division by day when summing, rejected approaches, and accepted limits. ADR-0014 (Infrastructure calls): `IUptimeClock` as a second clock port next to `IUnbiasedClock`, because `TimeProvider` does not promise to count through sleep. ADR-0005: dated note that replaces the rule for the start of an interval and adds the sleep rule. Approved by the owner through the decisions above; no new ADR.
- `overview.md` sections 6.5 and 8.3. `security-and-privacy.md`: the clock row in section 3 (offline after a start, the PC's clock is used; standard users [cannot change it by default](https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-10/security/threat-protection/security-policy-settings/change-the-system-time)) and section 7 (the local database also holds the family time zone and the last known moment). No new kind of data about children.
- `.agents/rules/windows-client.md`: which clock for what; the PC's clock is read only at the start by `ServiceClock`; daily sums only through the shared function. `.agents/rules/tests.md`: changed and new helpers.
- Backlog, E06:
  - E06-F03-S02: status; remove the note about the device clock.
  - E06-F04-S01: decision 5 as an acceptance criterion; do not block while the day is unknown.
  - E06-F06-S01: daily totals divide intervals with the shared function.
  - E06-F06-S02: hand server time and time zone to the entry point; do not upload intervals whose `ProvisionalRun` is the current run, because the server recognizes intervals by ID and would treat the moved version as a duplicate; delete uploaded intervals only after their family day has ended, because today's usage is summed from them.
- No new dependency, no hosting cost, no API change.

## Left to the builder

Type and file names not fixed above, private helpers, log wording, and how `UsageMonitor` loads the state before its first operation.

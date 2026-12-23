# Time accounting design

Story: E06-F03-S01
Communication: comm/e06-f03-s01

The channel is local (the developer works on the same PC): use `bash "$(git rev-parse --git-common-dir)/story-comm-local.sh"` with the same arguments as `.agents/scripts/story-comm.sh`. It never pushes.

## Intent

The Windows service counts the screen time of children per Windows account and stores it locally as intervals. It counts only time it can vouch for. It enforces nothing and sends nothing.

Product principle (owner, recorded in `.agents/project-context.md`): the child must not come to hate the product. Blocks and lost time come only from parents' rules, never from faults or bugs. A failure is resolved in the child's favour and stays visible (log, state), never silent.

Non-goals: daily totals, day boundary, server time (E06-F03-S02); upload and deletion of old intervals (E06-F06-S02); idle detection (M2); enforcement (E06-F04-S01); HMAC over state (M2, E08).

## Decisions taken with the owner

1. Only accounts mapped to a child are counted. Other accounts, adults included, are neither counted nor stored. Time before the mapping is never counted.
2. The filter is built now: a local table of controlled SIDs, empty until the sync client fills it (E06-F06-S02). The E06-F06-S02 backlog story gets a note that sync fills the table and adjusts it where needed.
3. While sessions cannot be read, counting continues on the last known state for 2 minutes, then stops. The status becomes "sessions unknown" and a warning is logged. Never read is "sessions unknown", not "nobody is signed in". Reason: a child must not lose time because of our fault; the free time is visible, not silent.
4. A timer step plus session change notifications, with one open interval per account that is extended in place (approach A).
5. An open interval is closed after 5 minutes of counted time and a new one starts, so that sync, which uploads closed intervals only, shows the parent time at most 5 minutes late.

6. An unknown lock state no longer counts as unlocked (this replaces the rule in ADR-0005, approved by the owner). The session keeps its last known lock state for 2 minutes; after that, or when it was never known for this sign-in, it counts as locked. Reason: a failure must not take time from a child.

7. A failure of the local database does not end the service (owner, after the developer's Q1: a child can fill the disk). The time of a failed step is lost, in the child's favour.
8. Ardalis.Specification and Ardalis.Specification.EntityFrameworkCore 10.0.0 in the client are approved by the owner.

9. The service log file must apply the configured log levels (owner, after the developer's Q5). The bug predates this story, but with a step every 5 seconds the debug output would push warnings out of the retained files. Fixed here, in a commit of its own, with a test.

## Approaches

| Approach | Trade-off | Verdict |
|---|---|---|
| A. Timer step, woken early by session changes, one open interval closed every 5 minutes | Repairs a missed notification, one mechanism for counting and staleness, about 12 rows per hour | **Chosen by the owner** |
| B. Same step, a new closed row every 30 seconds | Immutable rows, about 120 rows per hour locally and on the server | Rejected |
| C. Events only, timer only for saving | Less idle work, but `Watch` may skip states and staleness needs its own timer anyway | Rejected |

## Design

### Counting rule

A step runs every 5 seconds and after every session state change. Steps never run concurrently. An account is counting at a step when its SID is controlled and a session of it is the active console session and not locked, in a state that is not stale.

The gap since the previous step is measured with `QueryUnbiasedInterruptTime` and is added only when:

- the same account was counting at the previous step and is counting now, and
- the gap is not longer than 30 seconds (a longer gap means the service itself stalled).

Otherwise the gap is dropped and the open intervals are closed. So every switch, lock, and unlock loses at most one step, in the child's favour.

### Staleness

`ISessionTracker` gets `TimeSpan? StateAge`: unbiased time since the last successful read, null before the first one. The state is stale when the age is above 2 minutes. `Sessions:RefreshInterval` may now be at most 1 minute (was 5), otherwise a healthy service would be stale between two reads.

A session whose user cannot be read and was never read is not tracked and therefore not counted. The tracker already logs it; this stays as it is.

### Unknown lock state

The tracker remembers, per sign-in (session ID and SID), the last known lock state and the unbiased time of the read that gave it. A read with an unknown state uses the remembered one while it is at most 2 minutes old, otherwise the session is reported as locked. The change takes effect at a read, so it can be up to one refresh interval late. This applies to sessions with a read user and to kept sessions. The existing warning for the active console session stays, with a message that no longer says it counts as unlocked.

### Statuses

Each step yields `Counting`, `NotCounting` (nobody to count), or `SessionsUnknown` (never read or stale). Entering `SessionsUnknown` logs one warning, leaving it logs one information entry. No SID or account name is logged.

### Intervals

`UsageInterval`: ID (UUIDv7), SID, start (UTC), duration, closed flag. The end is start plus duration. The duration comes only from the unbiased clock; the start is the device's UTC clock minus the first gap, until E06-F03-S02 brings server time, so a clock change can make intervals overlap or shift.

- An interval is created at the first counted gap, never with zero duration.
- It is saved at every step that adds time, so a crash loses at most one step.
- It is closed when the account stops counting, when a gap is dropped, when it reaches 5 minutes, and when the service stops. An interval left open by a crash is closed at the next start with the saved duration. The gap at a stop or restart is not counted.

### Storage

Tables `controlled_accounts` (ID, SID, unique) and `usage_intervals` in the local database, one additive migration. Queries follow ADR-0030: specifications are added by the first story that needs them, so the client gets Ardalis.Specification (already used by the server, MIT) and `IRepository<T>.List(specification)`.

### Database failures

Only failures of the local database (`SqliteException`, `DbUpdateException`, on reads and writes of accounting) are handled. `Infrastructure` translates them into an expected error value (ADR-0013), so `Application` and `Service` see no EF or SQLite type; the shape of the port is left to the builder. The monitor discards the scope, logs one warning when failures start and one information entry when saving works again, and tries again at the next step. The log carries the SQLite error code only, never the exception or its message, which can contain a SID. After a failed step, and after a failed close of leftovers at start, the open intervals are closed before any interval is extended. A failed close at stop is logged and the stop continues. Any other exception still ends the host. The database migration at start is unchanged (ADR-0030). ADR-0030 gets a dated note about this.

### Code

- `GameOver.Windows.Domain/Accounting/`: `ControlledAccount`, `UsageInterval` (aggregates).
- `GameOver.Windows.Application/Accounting/`: port `IUnbiasedClock`, `UsageMeter` (singleton, in memory: status and gap), `UsageRecorder` (scoped: writes intervals), specifications.
- `GameOver.Windows.Infrastructure/Accounting/`: `WindowsUnbiasedClock`, entity configurations.
- `GameOver.Windows.Service/Hosting/UsageMonitor`: hosted service, one scope and one `SaveChanges` per step, registered after `SessionMonitor`.

## Acceptance criteria and tests

| Criterion | Proof | Level |
|---|---|---|
| Time accrues only for a controlled SID on the active console, unlocked | meter tests: controlled, not controlled, not console, locked, switch between two children | unit |
| Monotonic deltas; sleep, hibernate, wall clock changes add and remove nothing | fake unbiased clock; wall clock jumps do not change durations; a long gap is dropped | unit |
| The real clock works | the adapter returns a value that does not decrease and advances | integration |
| Saved at least every 30 seconds, closed intervals with client IDs, a crash loses at most 30 seconds | recorder tests: extend, 5 minute split, close; host tests: saved per step, leftover closed at start | integration |
| An unknown lock state takes no time after 2 minutes | tracker tests: last known kept, 2 minute boundary, never known, new sign-in | unit |
| A database failure does not end the service; no time is added for the failed step | host test with a database that refuses writes: host runs on, one warning, recovery logged, leftover closed before extending, no SID in logs | integration |
| Stale or never read differs from "nobody signed in" | statuses for never read, stale, empty state; 2 minute boundary | unit |
| Tracker age | null before a read, grows on failures, resets on success | unit |
| Intervals and accounts persist; SID unique; migration | real SQLite | integration |
| Wiring: steps run on timer and on change, open intervals closed at start and stop, one scope per step | host tests with fake clock and fake sessions | integration |
| No SID in logs | log capture over recorder and monitor | unit, integration |
| Refresh interval above 1 minute is rejected | validator | unit |
| Manual checks | new cases in the sessions checklist | manual |

No family-scoped endpoint, so no cross-family tests.

## Manual check

No mapping exists on a real installation until sync, so the checklist inserts the test child's SID into `controlled_accounts` by hand, as administrator, with the SQLite command line tool on the test VM. No code is added for it.

## Documentation, dependencies, data

- ADR-0005: dated update with the counting rules and the rejected approaches; it resolves the two open points about stale and missing state. Approved by the owner through the decisions above.
- ADR-0030: note that specifications were added by this story.
- `overview.md` sections 6.5 and 8.3; `security-and-privacy.md`: the service now stores SIDs of mapped child accounts and their intervals in the protected data root (the sentence that SIDs stay in memory only changes to cover session tracking only). Approved by the owner with decisions 1 and 2.
- `.agents/rules/windows-client.md`, `.agents/rules/tests.md`, the sessions checklist, E06 backlog (status; notes in E06-F03-S02 about device clock start times and in E06-F06-S02 about the controlled accounts table, closed-only upload, and deletion of uploaded intervals).
- New package references in the client: `Ardalis.Specification`, `Ardalis.Specification.EntityFrameworkCore` (versions already pinned). No hosting cost, no API change.

## Related work in progress

PR #64 (service start) and PR #65 (agent launch) change `WindowsServiceBootstrap.cs`, `windows-client.md`, overview section 6.5, and the sessions checklist. Whoever merges second resolves the conflicts.

## Left to the builder

Private helpers, file split within the folders above, log wording, how `UsageMonitor` combines the timer and `Watch`.

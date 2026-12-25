# E06 Windows service

Goal: a LocalSystem service that reliably counts and enforces screen time per Windows account, online and offline.

Architecture: [ADR-0005](../../architecture/decisions/0005-windows-client-service-agent.md), [ADR-0010](../../architecture/decisions/0010-offline-first-sync.md), [overview](../../architecture/overview.md) sections 6.5, 8.3, 8.5.

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E06-F01 | Service host | .NET Windows service, LocalSystem, recovery options, configuration, logging, publishing spike (Native AOT or single-file) | MVP | Must | E01-F01 |
| E06-F02 | Session tracking | Session change notifications, SID resolution, active console session, lock and unlock, fast user switching, RDP | MVP | Must | E06-F01 |
| E06-F03 | Time accounting | Monotonic accounting per SID, idle from agent, sleep and hibernate, day boundary from server time and family time zone | MVP | Must | E06-F02, E05-F01 |
| E06-F04 | Enforcement | Warnings at 15, 5, 1 minutes; overlay at zero or outside allowed hours; logoff backstop after grace period; enforcement at logon | MVP | Must | E06-F03, E06-F08 |
| E06-F05 | Protected local storage | SQLite with SYSTEM-only ACL, DPAPI for credentials, HMAC over state | MVP | Must | E06-F01 |
| E06-F06 | Sync client | Sync endpoint client, periodic and nudge-triggered sync, offline queue with idempotent uploads of usage and events | MVP | Must | E06-F05, E02-F05 |
| E06-F07 | Realtime client | SignalR connection with device token, reconnect with backoff, nudge handling | MVP | Must | E06-F06, E11-F01 |
| E06-F08 | Agent launch and supervision | Start the agent in each interactive session with the user's token, restart on exit | MVP | Must | E06-F02 |
| E06-F09 | Local PIN unlock | Verify PIN against synced hashes, shared backoff, create local grant with PIN ID | MVP | Must | E06-F05, E03-F05 |

## Stories

Every story that touches sessions or enforcement adds its cases to the manual checklist `docs/operations/test-scenarios/windows-sessions.md` (created by E06-F02-S01).

### E06-F01-S01 Service host
Milestone: M1 | Status: Done | Depends on: E01-F01-S03

Acceptance criteria:
- .NET generic host running as a Windows service (LocalSystem) and in console mode with `--console`.
- Rolling file logs in the service's data folder, no personal data; configuration from `appsettings.json` plus machine-level overrides.
- Graceful stop within 10 seconds; unit-testable composition (no static singletons).

Notes:
- The client uses Mediator, same as the server; the decision is in [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md) (Windows client).
- Path layout and configuration sources are in [overview](../../architecture/overview.md) section 6.5. `--environment <name>` selects `appsettings.<name>.json`; environment variables, including the `DOTNET_` host variables, are not read. `--console` was delivered here instead of E01-F03-S04.
- Logs use Serilog as an `ILogger` sink (`service-.log`, daily and 10 MB roll, 14 files, compact JSON lines, no enrichers).
- E06-F05-S01 moved the data folder from `%ProgramData%\GameOver\` to `%ProgramFiles%\GameOver\data\` ([ADR-0030](../../architecture/decisions/0030-windows-client-local-storage.md)).
- The service-mode checks (LocalSystem under the SCM, stop time) are a manual checklist; automated tests cannot run under the SCM.

### E06-F01-S02 Developer install scripts
Milestone: M1 | Status: Done | Depends on: E06-F01-S01

Acceptance criteria:
- `deploy/windows/dev-install.cs` (C# file-based app) with `install`, which publishes service and agent to `%ProgramFiles%\GameOver\service\` and `agent\` and registers the service with automatic start and restart-on-failure recovery, and `uninstall`, which removes service, binaries, and Event Log source, keeping `%ProgramFiles%\GameOver\data\` unless `--purge` is given. Both require elevation and say so.

Notes:
- Replaced by the MSI in E12; kept for development.
- One C# script instead of PowerShell, per [deploy.md](../../../.agents/rules/deploy.md).
- Data is kept by default because later it holds the local database and the device credential.

### E06-F05-S01 Protected local storage
Milestone: M1 | Status: Done | Depends on: E06-F01-S01

Acceptance criteria:
- SQLite database in `%ProgramFiles%\GameOver\data\` whose folder ACL grants full control only to SYSTEM and Administrators, inheritance disabled; created when missing; a folder with another owner, other permissions, or that is a link is rejected with the reason (test on a temp folder).
- Device credential stored encrypted with DPAPI user scope under the LocalSystem account, no additional entropy (machine scope lets any user of the PC decrypt, [CryptProtectData](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata)).
- Schema migrations for the local database run at service start.

Notes: decisions, rejected alternatives, and residual risks are in [ADR-0030](../../architecture/decisions/0030-windows-client-local-storage.md). The data root is in Program Files because standard users can create entries in `%ProgramData%`. The HMAC key (M2, E08) uses the same DPAPI protection. The MSI (E12-F01) uses the same data root code. HMAC over state is M2 (E08). The service is a long-lived process: one operation is one scope with its own `DbContext`, never one for the process lifetime. Changes go through `IRepository<T>` and are committed by `IUnitOfWork`; saving the credential does not commit, so pairing (E04-F01-S03) commits it together with its state. Local schema upgrades for client updates are backward compatible with the previous release (expand/contract), so a rolled-back older client version opens the newer database ([ADR-0026](../../architecture/decisions/0026-client-update-rollback.md)); the updater keeps a database copy as a fallback.

### E06-F01-S04 Connect to the service control manager before initialization
Milestone: M1 | Status: Done | Depends on: E06-F05-S01

Acceptance criteria:
- The service connects to the service control manager before the data root rule, the single-instance lock, and the host build run.
- A failure in any of these steps ends the service with a non-zero exit code, is written to the Event Log with its reason, and is restarted by the recovery actions (manual check on an installed service).
- A failure of the running service, for example an exception in a background task, is written to the Event Log and restarted the same way; a stop requested through Windows is never restarted.

Notes: the start order, the failure rule, and the rejected alternatives are in [ADR-0030](../../architecture/decisions/0030-windows-client-local-storage.md), decision 3. The restart was checked on the test VM with the [service host checklist](../../operations/test-scenarios/windows-service-host.md); cases 1 to 5, 7, and 11 of the [Windows sessions checklist](../../operations/test-scenarios/windows-sessions.md) were repeated, because another class now receives the notifications.

### E06-F01-S05 Restrict access to the service program folder
Milestone: M2 | Status: Todo | Depends on: E06-F05-S01

Acceptance criteria:
- After an installation, `%ProgramFiles%\GameOver\service\` is accessible only to SYSTEM and Administrators; `agent\` stays readable and executable for standard users, because the agent runs in their session.
- `dev-install.cs` applies this, and the MSI (E12-F01) does the same.
- Manual check with a standard account: the service folder cannot be listed or read, and the agent starts.

Notes: least privilege; standard users have no reason to read the service's files.

### E06-F01-S06 Explain a refused service start
Milestone: M2 | Status: Todo | Depends on: E06-F01-S04

Acceptance criteria:
- When the service refuses to start because of its data folder, a parent learns that screen time control is off, why, and what to do, without reading the Event Log.
- The steps are safe for a non-technical parent and restore the start without losing data when only the permissions of the folder changed; they restore the permissions of its files and subfolders too.

Notes: the reasons are in [ADR-0030](../../architecture/decisions/0030-windows-client-local-storage.md), decision 1. The service is not running in this state, so decide first who shows the message (installer repair, agent, or the device silent alert in the panel, E08-F05).

### E06-F01-S07 Remove duplicated code in the Windows client
Milestone: M1 | Status: Done | Depends on: E06-F03-S01, E06-F08-S01

Rules that exist twice in `src/windows` get one definition, so that a later change cannot miss a copy. Behavior stays the same.

Acceptance criteria:
- One `SignIn` type (session number and SID) decides whether two sessions belong to the same sign-in; session tracking and agent supervision both use it.
- The time limit for an ended agent to exit is defined once.
- The configuration files are added without repeating default arguments; sources and their order do not change.
- The existing tests of the Windows client pass without changes.

Notes: these repetitions stay on purpose:
- `WTSQueryUserToken` in two adapters: every adapter declares its native functions privately ([csharp-style.md](../../../.agents/rules/csharp-style.md), Structure).
- The two limits of 2 minutes (age of the session state and of a known lock state): different rules that have the same value today.
- HTTP and data access classes that resemble the server's: the client shares no project with the server ([ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md), Windows client).

### E06-F01-S03 Publishing spike: Native AOT or self-contained single-file
Milestone: M2 | Status: Todo | Depends on: E06-F05-S01

The PC must run the service and the agent without an installed .NET runtime. Decide between Native AOT and self-contained single-file publishing for each of the two executables.

Acceptance criteria:
- Service (with EF Core and SQLite from E06-F05-S01) and agent (Avalonia) are published both ways; the outcome per executable (works or the blocking error, size, startup time) is recorded.
- The chosen mode per executable is recorded in an ADR and applied to the publish settings used by the install scripts.

Notes: no installed runtime is the goal; startup time is secondary. EF Core under Native AOT is documented as experimental (precompiled queries); confirm the state for the EF Core version in use.

### E06-F02-S01 Session tracking
Milestone: M1 | Status: Done | Depends on: E06-F01-S01

Acceptance criteria:
- The service handles `SERVICE_CONTROL_SESSIONCHANGE` (logon, logoff, lock, unlock, console connect and disconnect, remote connect and disconnect) and enumerates existing sessions at startup.
- A session model exposes for each session: SID, active console or not, locked or not.
- Logic is behind an interface with a fake implementation; unit tests cover fast user switching between two children and lock and unlock sequences.
- Manual checklist created and run on a Windows 11 VM with two standard accounts.

Notes:
- The service keeps sessions in memory behind `ISessionTracker`; every notification and a timer read the full state from Windows ([ADR-0005](../../architecture/decisions/0005-windows-client-service-agent.md)).
- The [Windows sessions checklist](../../operations/test-scenarios/windows-sessions.md) passed on the test VM except case 10 (sleep and wake): the VM has no sleep states. The owner accepted running it later on a real PC.

### E06-F08-S01 Agent launch and supervision
Milestone: M1 | Status: In progress | Depends on: E06-F02-S01

Acceptance criteria:
- For every interactive session the service starts the agent with the session user's token (`WTSQueryUserToken`, `CreateProcessAsUser`) from the install folder.
- If the agent exits, it is restarted with backoff (1, 2, 5, 10 seconds, then every 10 seconds).

Notes:
- Behavior and rejected approaches are in [ADR-0005](../../architecture/decisions/0005-windows-client-service-agent.md). The heartbeat is part of E07-F01-S01.
- The agent cases of the [Windows sessions checklist](../../operations/test-scenarios/windows-sessions.md) passed on the test VM, and Windows restarts the service when the supervision throws ([service host checklist](../../operations/test-scenarios/windows-service-host.md), case 6).

### E06-F03-S01 Time accounting
Milestone: M1 | Status: Done | Depends on: E06-F02-S01, E06-F05-S01

Acceptance criteria:
- For each mapped SID, time accrues only while its session is the active console session and unlocked.
- Accounting uses `QueryUnbiasedInterruptTime` deltas, so sleep, hibernate, and wall clock changes do not add or remove time (tests with a fake clock).
- Usage is persisted at least every 30 seconds and as closed intervals with client-generated IDs; a crash loses at most 30 seconds.
- A lasting failure to read the Windows sessions does not silently give free time: accounting tells a stale or never read session state from "nobody is signed in" (test).

Notes: idle detection is M2. The counting rules, the limits for a stale or unknown state, and the rejected approaches are in [ADR-0005](../../architecture/decisions/0005-windows-client-service-agent.md); failures of the local database are in [ADR-0030](../../architecture/decisions/0030-windows-client-local-storage.md). Manual cases 21 to 26 are in the [Windows sessions checklist](../../operations/test-scenarios/windows-sessions.md).

### E06-F03-S02 Day boundary from server time
Milestone: M1 | Status: Done | Depends on: E06-F03-S01, E05-F01-S01

Acceptance criteria:
- The service keeps an offset between server time (from the last sync) and the monotonic clock, and computes "now" and the local date from it and the family time zone.
- Before the first successful sync the device clock is used and the state is flagged as unverified.
- Usage is attributed to the correct local date across midnight (test).

Notes: the time source, the unverified state, the moved records, and the accepted limits are in [ADR-0010](../../architecture/decisions/0010-offline-first-sync.md). Manual cases 27 to 29 are in the [Windows sessions checklist](../../operations/test-scenarios/windows-sessions.md).

### E06-F06-S01 Sync endpoint (server)
Milestone: M1 | Status: Todo | Depends on: E04-F02-S01, E05-F02-S01, E01-F01-S09

Acceptance criteria:
- `POST /api/v1/devices/me/sync` accepts usage intervals (idempotent by interval ID) and returns: server time, family time zone, account mapping, policies of mapped children, today's grants, and a sync cursor.
- Duplicate uploads do not double-count (test); intervals for unmapped or foreign SIDs are rejected.
- The Usage module stores intervals and maintains daily totals per device account.
- On `ChildProfileRemoved`, delete the usage intervals and daily totals of the child's accounts without deleting other children's usage (test). The event is delivered through the transactional outbox (E01-F01-S09).

Notes: usage must store the child it belongs to, because an account can be remapped, unmapped, or deleted before its usage expires. Daily totals divide intervals by day with `FamilyDay.Overlap` of the policy library, as the PC does.

### E06-F06-S02 Sync client and offline queue
Milestone: M1 | Status: Todo | Depends on: E06-F06-S01, E04-F01-S03, E06-F03-S01

Acceptance criteria:
- The service syncs at startup, every 5 minutes, and after pairing; refreshes the access token when needed.
- Unsent intervals stay in the local database and are retried with exponential backoff; nothing is lost during a 24-hour offline period (test with a fake server).
- The last successful sync payload is stored and used for enforcement while offline.

Notes: choose the retry policy in this story; `Microsoft.Extensions.Http.Resilience` is allowed since E01-F01-S08 ([ADR-0029](../../architecture/decisions/0029-windows-client-server-connection.md)). Design retries inside the HTTP client together with the backoff of the offline queue, so they do not multiply. Sync fills the local table `controlled_accounts` with the SIDs mapped to children (time accounting counts only these) and adjusts it when needed. It hands server time and the family time zone of each sync to `ITimeKeeping.Synchronize` and saves. It uploads closed usage intervals only, and none whose `ProvisionalRun` is the current run: the server recognizes intervals by ID and would treat the moved version as a duplicate. It deletes an uploaded interval only after its family day has ended, because today's usage is summed from the local intervals; nothing deletes them before this story.

### E06-F04-S01 Basic enforcement
Milestone: M1 | Status: Todo | Depends on: E06-F03-S02, E06-F06-S02, E06-F08-S01, E07-F04-S01

Acceptance criteria:
- The policy engine is evaluated for the active mapped SID every 5 seconds and on every session or sync change.
- When time is up the service tells the agent to show the overlay; when the agent does not confirm the overlay within 30 seconds, the session is logged off (`WTSLogoffSession`).
- A child who signs in without time left gets the overlay immediately, then the same backstop.
- Unmapped accounts are never affected (test).
- A block is never sudden: when time runs out unexpectedly during use (moved records, a sync, a limit changed by a parent), the child is warned first and gets time to leave the game. The design of this story sets the length.
- Nothing is blocked while the family's day is unknown (test).

Notes: the warnings at 15, 5, and 1 minutes, allowed windows, and grants on the PC are M2.

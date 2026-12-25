# ADR-0005: Windows client as service plus per-session agent

Status: Proposed

## Context

Several children may share one PC with separate Windows accounts, possibly logged in at the same time (fast user switching). The child must not be able to stop enforcement. Idle detection (`GetLastInputInfo`) works only inside the user's own session. A Windows service runs in session 0 and cannot show UI.

## Decision

- A .NET Windows service running as LocalSystem is the single authority: session tracking via `SERVICE_CONTROL_SESSIONCHANGE` and WTS APIs, accounting per Windows SID, policy evaluation, enforcement (logoff via `WTSLogoffSession`), local state, sync, tamper detection.
- An agent process runs in every interactive session, launched by the service with the session user's token. It renders UI and reports idle time. It has no authority.
- They talk over a named pipe with an ACL; the service validates the client binary.

## Alternatives

- Agent only (per-user startup app): trivially killed by the child.
- Kernel driver: needs Microsoft-signed driver ([policy](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/kernel-mode-code-signing-policy--windows-vista-and-later-)), high stability risk. Not for MVP.
- C++ or Rust: harder to reverse engineer, much slower to build with one developer.

## Consequences

- Enforcement survives agent termination.
- Requires careful testing of session edge cases: fast user switching, lock and unlock, sleep and hibernate, remote desktop, updates and reboots.
- Children must be standard users for the protection to hold.

## Update 2026-12-22: session tracking

- A session change notification is only a signal. Each one, and a periodic timer, makes the service read the full state from WTS. .NET queues notifications to the thread pool, so their order is not guaranteed ([source](https://github.com/dotnet/runtime/blob/main/src/libraries/System.ServiceProcess.ServiceController/src/System/ServiceProcess/ServiceBase.cs)), and a lost one is repaired by the timer.
- Rejected: building the state from the events (a reordered or lost event leaves a wrong state, and `--console` gets no events), and a timer alone (late reaction).
- The SID comes from the session's user token (`WTSQueryUserToken`). Only when Windows refuses it for lack of the privilege (error 1314, `--console`), the session's account name is translated instead. `WTSUserSid` failed on the test VM with error 87 for an unknown reason.
- A remote desktop session is never the active console session, so its time is not counted. Accepted: a parent must have allowed remote sign-in, and the device the child connects from is the one to control.
- An unknown lock state counts as unlocked and logs a warning, so that failure never gives the child free time. Replaced on 2026-12-24, see below.
- A failed read keeps the last known state, logs one warning, and is tried again at the next notification or timer tick. Consumers read the age of the state from `ISessionTracker.StateAge` (added on 2026-12-24, see below).
- When only the user of one session cannot be read, the others are still followed. That session keeps its last known user, takes the console and lock state from the current read, and logs one warning. A session never read before is not tracked.
- Accepted gap: a session that is not tracked for this reason looks to consumers like no session. After a service restart, a signed-in child whose user cannot be read is missing from the state, so nothing would be counted while the error lasts. Only the warning in the log shows it.

Measured under LocalSystem on Windows 11 Enterprise 26300.9457:

| Session | `WTSQueryUserToken` | Lock flag |
|---|---|---|
| Signed in, active | succeeds | current at the sign-in, lock, unlock, and switch-back notifications |
| Signed in, disconnected (user switch, remote disconnect) | succeeds | unlocked at the disconnect notification, locked at the lock notification about 100 ms later |
| Remote desktop | succeeds; not the console session | unlocked |
| Sign-in screen, or ending after sign-out | error 1008 | not read |
| Services (session 0) | error 1008 | not read |
| Listener, or not existing | error 2 | not read |

The flag does not lag, so one read per notification is enough.

## Update 2026-12-23: agent launch

- The service starts one agent for every sign-in it tracks: child or parent, mapped or not, remote desktop, locked, and disconnected after a user switch. A sign-in is a session number plus a SID, because Windows reuses session numbers. The sign-in screen has no agent.
- The agent runs as the session user (`WTSQueryUserToken`, `CreateProcessAsUser`) on `winsta0\default`, with the user's own environment, no inherited handles, and the full path of the executable as the application name, so no command line is parsed. The path is built from `%ProgramFiles%` and is not configurable.
- After any exit, whatever the exit code, the agent is started again after 1, 2, 5, 10, and then always 10 seconds. A run of 60 seconds or longer starts the delays from 1 second again. A failed start uses the same delays and logs one warning per series of equal errors. Errors 1008, 2, and 7022 (the session has no user any more, or is gone) are not logged.
- When the sign-in ends, its agent is ended and a pending restart is cancelled. When the service stops, it ends all agents by force and waits up to 5 seconds for them, so that an installer can replace the files.
- Before the first start, the service ends every process that runs exactly the installed agent executable, in all sessions. This covers a service that crashed. A leftover that cannot be ended gives a warning and does not stop the service.
- With `--console` no agent is started or ended.
- An unexpected exception in the supervision of any session ends the host.
- Accepted gap: an agent that hangs without exiting counts as running until the agent sends a heartbeat (E07-F01-S01).
- Accepted: the user's environment is passed unfiltered, so a child can influence their own agent, for example with `DOTNET_` variables. The agent has no authority, and a valid path and signature do not prove that it behaves as built (E08-F01).

| Approach | Reason | Outcome |
|---|---|---|
| End agents when the service stops, end leftovers when it starts, start new ones | The service follows only processes it started. The agent disappears for some seconds when the service restarts | Chosen |
| Adopt an agent that still runs | No gap, but the service must tell its own agent from one the child started, and installers must end agents themselves | Rejected |
| Job object that ends agents with the service | [All processes in a job must run in the session of the job](https://learn.microsoft.com/en-us/windows/win32/api/jobapi2/nf-jobapi2-assignprocesstojobobject), and the service runs in session 0. Not tried | Rejected |

## Update 2026-12-24: time accounting

Owner decisions. Principle: the child must not lose time because of a fault of Game Over, and a fault stays visible in the logs.

- Only accounts mapped to a child are counted. Their SIDs are in the local table `controlled_accounts`, which sync fills. Other accounts, adults included, are neither counted nor stored, and time before the mapping is never counted.
- One accounting step runs every 5 seconds and after every session change; steps never overlap. An account counts when its session is the active console session and not locked. The time since the previous step is added only when the same account counted at both steps and at most 30 seconds passed. Otherwise it is dropped, so a switch, lock, or unlock loses at most one step, in the child's favour.
- Time is measured only with `QueryUnbiasedInterruptTime`. The start of an interval is the UTC clock of the device minus the first gap, so a clock change can make intervals overlap or shift, but never changes a duration (the start is replaced on 2026-12-25, see below).
- One open interval per account is extended in place and saved at every step. It is closed when the account stops counting, when time is dropped, after 5 minutes, and when the service stops. An interval left open by a crash is closed at the next start with the saved duration. Sync uploads closed intervals only, so the parent sees time at most 5 minutes late.
- Stale state: while the sessions cannot be read, the last known state counts for 2 minutes, then counting stops with the status "sessions unknown" and one warning. A state that was never read has the same status, not "nobody is signed in". `Sessions:RefreshInterval` is at most 1 minute, so a healthy service is never stale.
- Unknown lock state (replaces the rule of 2026-12-22): the session keeps its last known lock state for 2 minutes. After that, or when it was never known for this sign-in, it counts as locked. The change takes effect at a read, so up to one refresh interval later. When whole reads start to fail while the lock state is already unknown, both limits add up: the last known state can count for about 4 minutes.
- The gap of 2026-12-22 stays: a session whose user cannot be read and was never read is not tracked and not counted. The warning in the log shows it.

Alternatives:

| Approach | Trade-off | Outcome |
|---|---|---|
| Timer step, woken early by session changes, one open interval closed after 5 minutes | Repairs a missed notification, one mechanism for counting and staleness, about 12 rows per hour | Chosen |
| The same step, a new closed row every 30 seconds | Rows never change, but about 120 rows per hour on the PC and the server | Rejected |
| Events only, a timer only for saving | Less idle work, but `Watch` may skip states and staleness needs its own timer anyway | Rejected |

## Update 2026-12-25: interval start and sleep

- The start of a new interval is the service's current time ([ADR-0010](0010-offline-first-sync.md)) minus the first counted gap, not the clock of the device. An interval recorded while the time is unverified carries the ID of the run and is moved once, in the save of an accounting step, when server time has arrived.
- A step is also dropped when more than 30 seconds of uptime passed, which includes sleep, even when the unbiased gap is small. The open interval is then closed, so its start plus its duration stays its real end. The cost is at most one uncounted step, in the child's favour.

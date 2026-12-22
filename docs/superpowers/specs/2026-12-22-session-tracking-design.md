# Session tracking design

Story: E06-F02-S01
Communication: comm/e06-f02-s01

## Intent

The Windows service must know at any moment which Windows sessions have a signed-in user, whose they are (SID), which one is on the physical screen, and which are locked. This story counts and enforces nothing. Agent launch (E06-F08-S01), time accounting (E06-F03-S01), and enforcement (E06-F04-S01) build on this state, so a wrong state later means free or lost time for a child.

Goals: a correct state after any order of session notifications, at service start, and after a lost notification; the same code in service and `--console` mode; logic testable on Linux.

Non-goals: starting agents, counting time, logoff, idle detection, mapping SIDs to children, sending sessions to the server, storing them, detecting the family's accounts, power events.

Anti-goals: a state that stays wrong until the next notification; personal data in logs; any network call caused by session tracking.

## Verified facts

- `ServiceBase` queues every session change to the thread pool as a separate work item ([source](https://github.com/dotnet/runtime/blob/main/src/libraries/System.ServiceProcess.ServiceController/src/System/ServiceProcess/ServiceBase.cs), `ServiceCommandCallbackEx`), so handlers can run in another order than the notifications arrived. An exception from `OnSessionChange` is rethrown there and ends the process.
- `WindowsServiceLifetime` is a public class derived from `ServiceBase` and does not set `CanHandleSessionChangeEvent` ([source](https://github.com/dotnet/runtime/blob/main/src/libraries/Microsoft.Extensions.Hosting.WindowsServices/src/WindowsServiceLifetime.cs)).
- `WTSGetActiveConsoleSessionId` returns `0xFFFFFFFF` while the console is being attached or detached ([docs](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-wtsgetactiveconsolesessionid)).
- `WTSINFOEX_LEVEL1.SessionFlags`: `0` locked, `1` unlocked, `0xFFFFFFFF` unknown ([docs](https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/ns-wtsapi32-wtsinfoex_level1_w)).
- Measured on the owner's PC (Windows 11 build 26300, x64, not elevated): `WTSQuerySessionInformationW` with class 32 (`WTSUserSid`) returns the raw SID bytes of the session's user, equal to the current user's SID; class 25 (`WTSSessionInfoEx`) has `SessionId` at offset 8, `SessionState` at 12, `SessionFlags` at 16, and reported `1` for the unlocked session. For class 32 the errors were: session 0 `1008`, the listener session `1337`, a session that does not exist `2`. One full read took about 0.8 ms.
- Measured by the developer on the test VM (Windows 11 Enterprise evaluation, build 26300): class 32 fails with error `87` for every session under LocalSystem, a SYSTEM task, and an elevated administrator; the cause of the difference is not known. `WTSQueryUserToken` works under LocalSystem and fails with `1314` for an elevated administrator. `WTSUserName` and `WTSDomainName` translated to a SID work in all three contexts, and a session without a user has an empty name. So far the lock flag was current at the lock and sign-in notifications.
- Not verified, checked on the VM: both queries under LocalSystem for other users' sessions, the flag of a locked session, and whether the flag is already current when the lock notification arrives. `WTSUserSid` is listed in the [documentation](https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/ne-wtsapi32-wts_info_class) without a description.

### Probe before implementation

The unverified points decide the error mapping, the SID source, and whether one read per notification is enough, so they are checked with a throwaway probe under LocalSystem before the adapter is written, not only in the final checklist. No VM exists yet (owner, 2026-12-22): agents create it before any other work, see Test VM. The probe runs on that VM with two standard accounts and logs, for every session, the raw result and error of both queries at each session notification and again 250 ms, 1 s, and 3 s later. It is not committed.

Outcomes:

- The lock flag is current at the notification: build the design as written.
- The flag lags: after a notification the service reads at once and once more 1 second later (or the smallest measured delay that is enough). The notification reason is still not used, because the order is not guaranteed.
- An ordinary session returns an error code not listed under Infrastructure: add it to the mapping with its meaning.
- `WTSUserSid` fails under LocalSystem: this happened, see decision 10.

### Test VM

- Hyper-V VM `gameover-win11` on the owner's PC (checked: Windows 11 Pro, Hyper-V running, 32 GB RAM, 126 GB free on `E:`, about 45 GB on the other drives). VM files and the ISO go to `E:\HyperV\gameover-win11\`, outside the repository.
- Windows 11 Enterprise evaluation, English (United States), 90 days, from the [Evaluation Center](https://www.microsoft.com/en-us/evalcenter/download-windows-11-enterprise). Generation 2, Secure Boot, virtual TPM, 4 virtual processors, 6 GB RAM, 64 GB dynamic disk.
- Local accounts: administrator `parent`, standard users `child-a` and `child-b`. Passwords are random, kept only next to the VM files, never in the repository or a message.
- Checkpoint `clean` after setup, so every later Windows story starts from the same state.
- The host's session is not elevated and the owner's account is not in Hyper-V Administrators, so the owner approves one elevation. The agent asks for it with the exact commands.
- The VM window must use a basic session. Enhanced session mode uses Remote Desktop Services in the guest ([docs](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/use-local-resources-virtual-machine-connection)), so its session is expected to be a remote one, not the console (hypothesis, the probe confirms it). It is turned off for the console cases and useful for the remote desktop cases.
- Agents drive the VM with PowerShell Direct and with keyboard input through [`Msvm_Keyboard`](https://learn.microsoft.com/en-us/windows/win32/hyperv_v2/msvm-keyboard) (`TypeText`, `TypeScancodes`, `TypeCtrlAltDel`), so the owner is needed only for what cannot be driven this way.

## Approaches

| Approach | Trade-off | Verdict |
|---|---|---|
| A. A notification is only a signal: every notification and a timer read the full state from Windows | Order does not matter, a lost notification repairs itself, startup and console mode use the same path. Costs a small periodic read; a very fast lock and unlock pair can be missed, which does not matter for accounting | **Chosen by the owner** |
| B. Build the state from the events | Sees every event, no polling. A reordered or lost event leaves a wrong state until the next one; console mode needs another source | Rejected |
| C. Timer only | Simplest. Late reaction, and the story requires handling `SERVICE_CONTROL_SESSIONCHANGE` | Rejected |

## Decisions taken with the owner

1. Approach A.
2. A remote desktop session is tracked but is never the active console session, so its time is not counted. Reason: rare case, the parent must have allowed remote sign-in, and the device the child connects from is the one to control. This is an accepted limitation and goes into the architecture docs.
3. The refresh interval is configurable. Default 30 seconds in service mode (notifications are the primary source, the timer only repairs) and 5 seconds with `--console` (no notifications there).
4. The model holds only sessions with a signed-in user. The sign-in screen and session 0 are not in it. During a console switch there may be no active console session; this is a normal state.
5. Consumers can read the current state and subscribe to changes. A subscriber always gets the latest state; intermediate states may be skipped.
6. An unknown lock state counts as unlocked, with a warning. Otherwise a failure would give the child free time.
7. When a read fails, the last known state stays, a warning is logged, and the next notification or timer tick tries again.
8. The state lives in memory only and is never sent to the server. Logs carry the session number and what changed, never a SID or a name.
9. Agents install the test VM before the implementation starts. The specification was approved with this addition.
10. The SID comes from the session's user token (`WTSQueryUserToken`). Only when Windows refuses the token because the process lacks the privilege (error `1314`, that is `--console`), the adapter translates the session's account name to a SID. Reason: on a child's PC the service always runs as LocalSystem, so the SID is exact and never depends on a name, which project rules forbid as identity; debugging in console mode keeps working. Rejected: `WTSUserSid` (fails on the test VM), the account name in every mode (one name that cannot be translated would freeze the state of all sessions), the token alone (no console mode).

## Design

### Application, folder `Sessions/` (`GameOver.Windows.Application`)

```csharp
public sealed record UserSession(int SessionId, string UserSid, bool IsActiveConsole, bool IsLocked);

public interface ISessionTracker
{
    IReadOnlyList<UserSession> Current { get; }
    IAsyncEnumerable<IReadOnlyList<UserSession>> Watch(CancellationToken cancellationToken);
    void Refresh();
}

public enum SessionLockState { Unknown, Locked, Unlocked }

public sealed record SessionReading(int SessionId, string? UserSid, bool IsActiveConsole, SessionLockState LockState);
public sealed record SessionReadings(IReadOnlyList<SessionReading> Sessions);
public sealed record SessionsUnavailableError(int Win32Error);
public union ReadSessionsResult(SessionReadings, SessionsUnavailableError);

public interface IWindowsSessions
{
    ReadSessionsResult Read();
}
```

`IWindowsSessions` is the port; `SessionTracker` (internal, singleton) holds the logic behind `ISessionTracker`:

- `Refresh` reads the port and publishes under one lock, so an older read never replaces a newer one. It is synchronous, because the native calls are.
- It drops readings with session ID 0 or without a SID, turns `Unknown` into not locked, and orders by session ID.
- A state equal to the previous one is not published and not logged.
- `Current` is an empty list before the first successful read. It is an immutable snapshot and never null.
- `Watch` yields the current state at once, then every later change. Each subscriber has its own buffer of one state, where a new state replaces an unread one, so a slow subscriber never blocks `Refresh` or other subscribers. Cancellation ends the subscription and removes it. Registering a subscriber and taking the first state happen under the same lock, so no change is lost between them.

Logging in `SessionTracker`, only on transitions:

- Information per session: started, ended, or changed (session ID, active console, locked). A session ID whose SID changed counts as ended and started.
- Warning when reading starts to fail (Win32 error), once until it works again; Information when it works again.
- Warning when the lock state of the active console session becomes unknown, once until it is known or the session is no longer the active console session. Unknown states of other sessions are not logged, because they do not affect accounting.

### Options

`SessionOptions` with section `Sessions` and `TimeSpan RefreshInterval` (key `Sessions:RefreshInterval`). Default 30 seconds; in console mode the service host sets 5 seconds before configuration is bound, so a configured value wins in both modes. Valid range: 1 second to 5 minutes, checked at startup by a validator like `ServerOptionsValidator`; the message names the key. (The range is the designer's call: below 1 second is waste, above 5 minutes the timer no longer repairs anything useful. It also rejects `"30"`, which .NET reads as 30 days.) Changing the value needs a service restart and administrator rights, like every setting.

### Infrastructure, folder `Sessions/`

`WindowsSessions : IWindowsSessions`, `internal sealed partial`, private `LibraryImport` functions: `WTSEnumerateSessionsW`, `WTSQuerySessionInformationW`, `WTSFreeMemory`, `WTSGetActiveConsoleSessionId`. It only translates; every buffer is freed.

- Enumeration fails: `SessionsUnavailableError`.
- Per session, call `WTSQueryUserToken` first, read the user SID from the token, and close the token at once; it never leaves the adapter and is never logged. Error `1008` (no token): no user, reading with a null SID and lock state `Unknown`, no further query. Error `2` or `7022` (session not found): the session ended during the read, leave it out. Error `1314` (privilege not held): use the account name, next item. Any other error: `SessionsUnavailableError`, because dropping one session silently would stop control of that user. The developer adds codes measured under LocalSystem for sessions without a user or already closed sessions.
- Account name, only after `1314`: query `WTSUserName` and `WTSDomainName` and translate `domain\name` to a SID. An empty name means no user. A session not found is left out as above. A name that cannot be translated gives `SessionsUnavailableError(1332)` (`ERROR_NONE_MAPPED`).
- Then `WTSSessionInfoEx`. Any failure, or a level other than 1, gives `SessionLockState.Unknown`.
- The SID is a string in the `S-1-...` form.

The service path never uses the account name: under LocalSystem error `1314` is not expected. The checklist runs the installed service, so it covers the token path; the automated tests run without LocalSystem and cover the name path.

### Service host

- `SessionAwareServiceLifetime : WindowsServiceLifetime` (`Hosting/`): sets `CanHandleSessionChangeEvent = true` in the constructor and calls `ISessionTracker.Refresh()` in `OnSessionChange` for every reason. The reason and the session ID of the notification are not used. It is registered as `IHostLifetime` after `AddWindowsService`, only in service mode and only when `WindowsServiceHelpers.IsWindowsService()` is true, the same condition the framework uses.
- `SessionMonitor` (`Hosting/`, hosted service): reads once in `StartAsync`, before later hosted services start, then calls `Refresh` every `RefreshInterval` using `TimeProvider`, until stopped. It is registered after the infrastructure services (database migration first) and before `ServerReachabilityCheck`.
- Notifications and the timer may call `Refresh` at the same time; the tracker's lock covers it.

No new package in production code. `Microsoft.Extensions.TimeProvider.Testing` is already pinned and gets referenced by the Windows integration tests. No new kind of child data leaves the PC, no hosting cost, no API change.

## Acceptance criteria and tests

| Criterion | Proof | Level |
|---|---|---|
| Handles `SERVICE_CONTROL_SESSIONCHANGE` | `CanHandleSessionChangeEvent` is true on the lifetime; notifications under the real SCM on the VM | integration, manual |
| Enumerates existing sessions at startup | `SessionMonitor` has read before `StartAsync` returns; the host starts with it registered | integration |
| Model exposes SID, active console, locked | `SessionTracker` mapping tests; adapter returns the current user's SID in an interactive session | unit, integration |
| Logic behind an interface with a fake | `FakeWindowsSessions` implements the port in the unit tests | unit |
| Fast user switching between two children | sequence A active, no console session, B active and A still present, back to A | unit |
| Lock and unlock sequences | lock, unlock, repeated lock publishes once, unknown state is unlocked | unit |
| A lost notification repairs itself | the timer refreshes after the interval (fake clock) | integration |
| Failures keep the last state | failed read keeps `Current`, warns once, recovers | unit |
| Subscriptions | current state first, latest state wins, cancellation ends it, two subscribers are independent | unit |
| No personal data in logs | no SID in any log record of the tracker | unit |
| Interval configurable with both defaults | validator range; 30 s, 5 s with `--console`, override in both modes | unit, integration |
| Manual checklist created and run | `docs/operations/test-scenarios/windows-sessions.md` on a Windows 11 VM with two standard accounts | manual |

Tests of Infrastructure and Service classes are in `GameOver.Windows.IntegrationTests` by the exception in the test rules. No family-scoped endpoint exists here, so cross-family tests do not apply.

Manual checklist cases: service start with a signed-in user; sign-in and sign-out; lock and unlock (the log line follows within 2 seconds); fast user switching between two children and back, also through the lock screen; sign-in screen without a user; remote desktop connect and disconnect; restart; sleep and wake; logs contain no SID or account name. The checklist has a results table (date, Windows build, commit, result). The developer runs it on the test VM and asks the owner only for cases that agents cannot drive; the story is not `Done` before the results are recorded.

## Documentation

- `ADR-0005`: dated update with approach A, its reason, the rejected approaches, the SID source, and decisions 2 and 6. This is an update of an existing ADR, approved by the owner through the decisions above.
- `overview.md`: section 6.5 (how sessions are tracked, the setting), section 8.3 (remote desktop time is not counted).
- `security-and-privacy.md`: section 2, remote desktop use as an accepted limitation; section 7, session state is in memory only and logs carry only the session number and state.
- `.agents/rules/windows-client.md`: read sessions only through `ISessionTracker`, never store a copy.
- `.agents/rules/tests.md`: `FakeWindowsSessions`.
- `docs/operations/local-development.md`: the setting and its defaults; section "Windows test VM" with the setup steps.
- `docs/operations/test-scenarios/windows-sessions.md`: new.
- `E06-windows-service.md`: story status and notes; a note in E06-F01-S04 that the lifetime which connects to the service control manager is now `SessionAwareServiceLifetime`.

Nothing outside `docs/superpowers/` may link to this document.

## Left to the builder

Private helpers and file split inside the named classes, exact log wording within the rules above, and the internal shape of the subscriber buffer.

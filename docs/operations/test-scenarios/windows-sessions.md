# Windows sessions manual checklist

Manual checks of the installed Windows service on the [Windows test VM](../local-development.md#windows-test-vm). Every story that touches sessions or enforcement adds its cases here and records a run in the results table.

## Preconditions

- The test VM restored to its `clean` checkpoint, enhanced session mode off (basic session) unless a case says otherwise.
- The service installed in `%ProgramFiles%\GameOver\service\` as the LocalSystem service `GameOver` with automatic start. An unreachable server only logs a warning.
- Client Windows allows one active session. For case 8 without a second PC: in the guest, run `tsdiscon` and then connect from the disconnected session with `mstsc /v:127.0.0.2` as the other child.
- Cases 21 to 29: only accounts in the local table `controlled_accounts` are counted. As administrator, insert the SID of `child-a` (`(Get-LocalUser child-a).SID.Value`) with the SQLite command line tool into `%ProgramFiles%\GameOver\data\gameover.db`. The ID is any new GUID in uppercase: `INSERT INTO controlled_accounts (id, sid) VALUES ('<GUID>', '<SID>');`. Read the result with `SELECT started_at, duration, is_closed FROM usage_intervals ORDER BY started_at;`.
- Cases 27 and 28 only: turn off the Time Synchronization integration service before the VM starts (`Disable-VMIntegrationService -VMName gameover-win11 -Name 'Time Synchronization'`), so that Hyper-V does not [synchronize the clock with the host](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/integration-services). Restoring `clean` turns it on again.
- Case 8 only: enable remote desktop in the guest (`Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Terminal Server' fDenyTSConnections 0`, `Enable-NetFirewallRule -DisplayGroup 'Remote Desktop'`) and add the connecting child to `Remote Desktop Users`.
- Cases 12 to 20 only: the agent installed in `%ProgramFiles%\GameOver\agent\`. List the agents as the administrator with `Get-Process GameOver.Windows.Agent -IncludeUserName | Format-Table Id, SessionId, UserName, StartTime`; the `Elevated` column of Task Manager (Details) shows whether one is elevated.
- Read the log as the administrator. The file holds one JSON object per line, so render the session lines:

```
Get-Content "$env:ProgramFiles\GameOver\data\logs\service-*.log" | ConvertFrom-Json | Where-Object '@mt' -match 'ession' | ForEach-Object { "$($_.'@t') $($_.'@mt') $($_.SessionId) $($_.Change) $($_.IsActiveConsole) $($_.IsLocked)" }
```

A session line, with its values filled in, says `Session <number> started|changed: active console <True|False>, locked <True|False>.` or `Session <number> ended.`

## Cases

| # | Action | Expected |
|---|---|---|
| 1 | Sign in `child-a`, then restart the service | The restarted service logs `started`, console True, locked False |
| 2 | Sign in `child-a` with nobody signed in, then sign out | `started` (console True, locked False), then `ended` |
| 3 | Lock, then unlock | `changed` to locked True within 2 seconds, then to locked False within 2 seconds |
| 4 | With `child-a` signed in, switch user and sign in `child-b` | `child-a` changes to console False; `child-b` is `started` with console True |
| 5 | Switch back to `child-a` | Console moves back: `child-b` False, `child-a` True |
| 6 | Lock, then switch to the other child from the lock screen | As cases 4 and 5; the session left behind stays in the model |
| 7 | Sign out every user and wait at the sign-in screen | Only `ended` lines; no session is reported for the sign-in screen |
| 8 | Connect with remote desktop, then disconnect | The remote session has console False, then stays signed in after disconnect |
| 9 | Restart the PC and sign in | The service starts automatically and logs `started` |
| 10 | Put the PC to sleep and wake it | The state after wake matches the PC within one refresh interval |
| 11 | Search all log files and the `GameOver` entries of the Application event log for `S-1-` and for the account names | No match |
| 12 | Sign in `child-a` | One agent in the session, owned by `child-a`, not elevated |
| 13 | Sign in `parent` (administrator) | One agent in the session, owned by `parent`, not elevated |
| 14 | With `child-a` signed in, switch user to `child-b`, then switch back | One agent in each session, before and after switching back |
| 15 | End the agent as `child-a` in Task Manager, five times in a row | It returns after about 1, 2, 5, 10, and 10 seconds |
| 16 | Sign out | No agent of that session remains, and no later log line reports a start in it |
| 17 | Stop the service, then start it | No agent after the stop; one agent per session after the start |
| 18 | End the service process by force | Windows restarts the service; one agent per session again, with new process IDs |
| 19 | Run `dev-install.cs install` over a running installation | It succeeds without a locked file |
| 20 | Connect with remote desktop | One agent in the remote session |
| 21 | As the controlled `child-a`, stay signed in for over 5 minutes | One open interval grows about every 5 seconds. After 5 minutes it is closed and a second one starts |
| 22 | Lock for a minute, then unlock | The interval is closed and nothing grows while locked. A new interval starts after the unlock |
| 23 | Switch to `child-b`, who is not controlled, for a minute, then back to `child-a` | The interval of `child-a` is closed. No row grows and none is stored for `child-b`. A new interval starts after the switch back |
| 24 | Stop the service for 40 seconds, then start it | The interval is closed at the stop. The new one starts after the service does, so the pause is not counted |
| 25 | End the service process with `Stop-Process -Force` | The recovery action restarts the service. The interval left open is closed with its saved duration, and a new one starts |
| 26 | Fill the system disk for a minute, then free the space | The service keeps running with the same process ID. If saves fail, a warning with the SQLite error code is logged and counting continues after the space is freed |
| 27 | As the controlled `child-a`, stay signed in for 2 minutes. As administrator, stop the service, turn the clock back a day, and start it | New intervals continue from the last known moment (at most a minute before the end of the earlier ones), not a day before them; the log says that the PC clock is behind the last known time |
| 28 | While `child-a` is counted, as administrator turn the clock back a day | The open interval keeps growing; the next interval starts after it, not a day before |
| 29 | While `child-a` is counted, put the PC to sleep for over 30 seconds without a lock, then wake it | The interval ends at the sleep and a new one starts after it |

Run case 11 last, so that it covers the logs of all other cases.

## Results

The enhanced session mode was not measured: it uses Remote Desktop Services, and the console cases run in a basic session.

| Date | Windows build | Commit | Case | Result |
|---|---|---|---|---|
| 2026-12-22 | 26300.9457 | 12726f5 | 1 | Pass |
| 2026-12-22 | 26300.9457 | 12726f5 | 2 | Pass |
| 2026-12-22 | 26300.9457 | 12726f5 | 3 | Pass. The log line followed the Windows lock event (4800) by 13 ms and the unlock event (4801) by 38 ms |
| 2026-12-22 | 26300.9457 | 12726f5 | 4 | Pass |
| 2026-12-22 | 26300.9457 | 12726f5 | 5 | Pass |
| 2026-12-22 | 26300.9457 | 12726f5 | 6 | Pass |
| 2026-12-22 | 26300.9457 | 12726f5 | 7 | Pass |
| 2026-12-22 | 26300.9457 | 12726f5 | 8 | Pass, connected from inside the VM |
| 2026-12-22 | 26300.9457 | 12726f5 | 9 | Pass |
| 2026-12-22 | 26300.9457 | 12726f5 | 10 | Not run: the VM has no sleep states |
| 2026-12-22 | 26300.9457 | 12726f5 | 11 | Pass, log files and Application event log |
| 2026-12-23 | 26300.9457 | 6c34f79 | 1 | Pass |
| 2026-12-23 | 26300.9457 | 6c34f79 | 2 | Pass |
| 2026-12-23 | 26300.9457 | 6c34f79 | 3 | Pass. The log line followed the Windows lock event (4800) by 13 ms and the unlock event (4801) by 37 ms |
| 2026-12-23 | 26300.9457 | 6c34f79 | 4 | Pass |
| 2026-12-23 | 26300.9457 | 6c34f79 | 5 | Pass |
| 2026-12-23 | 26300.9457 | 6c34f79 | 6 | Pass |
| 2026-12-23 | 26300.9457 | 6c34f79 | 7 | Pass |
| 2026-12-23 | 26300.9457 | 6c34f79 | 8 | Pass, connected from inside the VM |
| 2026-12-23 | 26300.9457 | 6c34f79 | 9 | Pass |
| 2026-12-23 | 26300.9457 | 6c34f79 | 10 | Not run: the VM has no sleep states |
| 2026-12-23 | 26300.9457 | 6c34f79 | 11 | Pass, log files and Application event log |
| 2026-12-23 | 26300.9457 | fa8667f | 11 | Pass, log files and Application event log, after the agent cases |
| 2026-12-23 | 26300.9457 | fa8667f | 12 | Pass, checked in two sign-ins |
| 2026-12-23 | 26300.9457 | fa8667f | 13 | Pass |
| 2026-12-23 | 26300.9457 | fa8667f | 14 | Pass |
| 2026-12-23 | 26300.9457 | fa8667f | 15 | Pass: back after 1.0, 2.0, 5.0, 10.0, and 10.0 seconds. The agent was ended with `Stop-Process` as `child-a` instead of Task Manager |
| 2026-12-23 | 26300.9457 | fa8667f | 16 | Pass. While a signed-out session was still closing (10 seconds in one run), its agent was started again and exited at once a few times; nothing was started after `ended` |
| 2026-12-23 | 26300.9457 | fa8667f | 17 | Pass, also with three sessions: the service process exited within 0.2 seconds |
| 2026-12-23 | 26300.9457 | fa8667f | 18 | Pass. The leftover agent was ended before the new one started |
| 2026-12-23 | 26300.9457 | fa8667f | 19 | Not run: the VM has no .NET SDK. After a service stop, both program folders were deleted and replaced without a locked file |
| 2026-12-23 | 26300.9457 | fa8667f | 20 | Pass, connected from inside the VM |
| 2026-12-23 | 26300.9457 | 044f3b8 | 1 | Pass |
| 2026-12-23 | 26300.9457 | 044f3b8 | 2 | Pass |
| 2026-12-23 | 26300.9457 | 044f3b8 | 3 | Pass. The log line preceded the Windows lock event (4800) by 57 ms and followed the unlock event (4801) by 56 ms |
| 2026-12-23 | 26300.9457 | 044f3b8 | 4 | Pass |
| 2026-12-23 | 26300.9457 | 044f3b8 | 5 | Pass |
| 2026-12-23 | 26300.9457 | 044f3b8 | 7 | Pass |
| 2026-12-23 | 26300.9457 | 044f3b8 | 11 | Pass, log files and Application event log |
| 2026-12-24 | 26300.9457 | 38aa89e | 11 | Pass, log files and Application event log, after the agent cases |
| 2026-12-24 | 26300.9457 | 38aa89e | 12 | Pass |
| 2026-12-24 | 26300.9457 | 38aa89e | 13 | Pass |
| 2026-12-24 | 26300.9457 | 38aa89e | 14 | Pass |
| 2026-12-24 | 26300.9457 | 38aa89e | 15 | Pass: back after 1.0, 2.0, 5.0, 10.0, and 10.0 seconds. The agent was ended with `Stop-Process` as `child-a` instead of Task Manager |
| 2026-12-24 | 26300.9457 | 38aa89e | 16 | Pass, signed out with `logoff`. While the session was closing, its agent was started again and exited at once a few times; nothing was started after `ended` |
| 2026-12-24 | 26300.9457 | 38aa89e | 17 | Pass with three sessions: the service process exited within 0.2 seconds |
| 2026-12-24 | 26300.9457 | 38aa89e | 18 | Pass with three sessions. The leftover agents were ended before the new ones started |
| 2026-12-24 | 26300.9457 | 38aa89e | 19 | Pass, with the .NET SDK and the packages copied into the VM |
| 2026-12-24 | 26300.9457 | 413de3e | 21 | Pass. The first interval was closed at 5:03 |
| 2026-12-24 | 26300.9457 | 413de3e | 22 | Pass |
| 2026-12-24 | 26300.9457 | 413de3e | 23 | Pass |
| 2026-12-24 | 26300.9457 | 413de3e | 24 | Pass |
| 2026-12-24 | 26300.9457 | 413de3e | 25 | Pass. The saved duration of the open interval was kept |
| 2026-12-24 | 26300.9457 | 413de3e | 26 | Pass. SQLite error 13 (database or disk full), same process ID. With 0 bytes reported free some saves still succeeded, so the warning and the recovery were logged three times |
| 2026-12-24 | 26300.9457 | 413de3e | 11 | Pass, log files and Application event log |
| 2026-12-25 | 26300.9457 | f473464 | 27 | Pass. With the clock a day back, the first new interval started about 50 seconds before the end of the earlier one |
| 2026-12-25 | 26300.9457 | f473464 | 28 | Pass. The open interval grew to 5:04 with the clock two days back, and the next one started where it ended |
| 2026-12-25 | 26300.9457 | f473464 | 29 | Not run: the VM has no sleep states |
| 2026-12-25 | 26300.9457 | f473464 | 25 | Pass. The open interval was closed with its saved duration; the new one continued from the last known moment, 20 seconds before that end |
| 2026-12-25 | 26300.9457 | f473464 | 11 | Pass, log files and Application event log, after cases 27, 28, and 25 |

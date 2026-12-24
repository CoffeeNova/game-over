# Windows service host manual checklist

Manual checks of how the installed Windows service starts, stops, and is restarted after a failure, on the [Windows test VM](../local-development.md#windows-test-vm). The rule behind them is [ADR-0030](../../architecture/decisions/0030-windows-client-local-storage.md), decision 3: only a stop request or a shutdown ends the service normally; Windows restarts it after every other end.

## Preconditions

- The test VM restored to its `clean` checkpoint.
- A self-contained Release publish of the service in the guest, made on the host from `src/` and copied to `%ProgramFiles%\GameOver\service\`:

```
dotnet publish windows/GameOver.Windows.Service/GameOver.Windows.Service.csproj -c Release -r win-x64 --self-contained -o <folder>
```

- The service registered in the guest with the options of `deploy/windows/dev-install.cs`, from an elevated PowerShell. The restart options come later:

```
sc.exe create GameOver binPath= "$env:ProgramFiles\GameOver\service\GameOver.Windows.Service.exe" start= auto obj= LocalSystem DisplayName= "Game Over"
```

- The service creates the data root at its first start. That start fails, because `Server:BaseUrl` is missing, and Windows does not restart it without the restart options. Wait until the service is stopped, then create the machine settings:

```
sc.exe start GameOver
(Get-Service GameOver).WaitForStatus('Stopped', '00:01:00')
Set-Content "$env:ProgramFiles\GameOver\data\appsettings.machine.json" '{ "Server": { "BaseUrl": "https://127.0.0.1:1" } }'
```

- The restart options of `deploy/windows/dev-install.cs`, set after the machine settings exist:

```
sc.exe failure GameOver reset= 86400 actions= restart/5000/restart/5000/restart/30000
sc.exe failureflag GameOver 1
```

- Cases 2 to 6 run without a restart of the PC after the installation, because the failure flag takes effect only at the next system start ([SERVICE_FAILURE_ACTIONS_FLAG](https://learn.microsoft.com/en-us/windows/win32/api/winsvc/ns-winsvc-service_failure_actions_flag)). Each of them starts with the service stopped and ends with the cause removed.
- Read the state and process ID, the reason of a failure, and the restarts:

```
sc.exe queryex GameOver
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'GameOver.Windows.Service' } | ForEach-Object { "$($_.TimeCreated) level $($_.Level)"; $_.Properties.Value }
Get-WinEvent -FilterHashtable @{ LogName = 'System'; ProviderName = 'Service Control Manager' } | Where-Object Message -match 'Game ?Over' | Format-List TimeCreated, Id, Message
```

Read the text from `Properties`, not `Message`: `Message` is empty when the event ID has no template in Windows, and a search in it finds nothing. The Event Log stores a `Critical` log record as level 2 (Error).

## Cases

"Restarted" means: an error entry of category `ServiceRunner` from source `GameOver.Windows.Service` with the reason, and at least 4 restarts with new process IDs, after about 5, 5, 30, and 30 seconds.

| # | Action | Expected |
|---|---|---|
| 1 | `sc.exe start GameOver`, then `sc.exe stop GameOver`, then wait 60 seconds | Running, then `STOPPED` with exit code 0; no restart and no error entry |
| 2 | Hold the lock in a second PowerShell: `$lock = [IO.File]::Open("$env:ProgramFiles\GameOver\data\service.lock", 'OpenOrCreate', 'ReadWrite', 'None')`, start the service, later `$lock.Dispose()` | Restarted, reason "Another GameOver service instance is running."; after the release the service runs without help |
| 3 | `icacls "$env:ProgramFiles\GameOver\data" /grant 'child-a:(OI)(CI)R'`, start the service, later `icacls "$env:ProgramFiles\GameOver\data" /remove:g child-a /T` | Restarted, reason "permissions changed"; after the removal the service runs without help |
| 4 | `Set-Content "$env:ProgramFiles\GameOver\data\appsettings.machine.json" '{'`, start the service, later write the valid file again | Restarted, reason names `appsettings.machine.json`; with the valid file the service runs without help |
| 5 | Move `gameover.db` and its `-wal` and `-shm` files away, `Set-Content "$env:ProgramFiles\GameOver\data\gameover.db" 'not a database'`, start the service, later delete the file | Restarted, the reason is the SQLite error; without the file the service runs without help |
| 6 | Install a throwaway build with a background task that throws one minute after the start, start the service | The service runs for a minute, then it is restarted with the exception of the task as the reason, every time |
| 7 | With the normal build running, restart the PC | The service runs after the start; the shutdown wrote no error entry |
| 8 | Search the text (`Properties`) of all `GameOver` entries of the Application event log for `S-1-` and for the account names | No match |

## Results

| Date | Windows build | Commit | Case | Result |
|---|---|---|---|---|
| 2026-12-23 | 26300.9457 | 044f3b8 | 1 | Pass |
| 2026-12-23 | 26300.9457 | 044f3b8 | 2 | Pass. Service Control Manager id 7031 after each failure; restarts about 5, 10, 40, and 70 seconds after the start |
| 2026-12-23 | 26300.9457 | 044f3b8 | 3 | Pass, same times as case 2 |
| 2026-12-23 | 26300.9457 | 044f3b8 | 4 | Pass, same times as case 2 |
| 2026-12-23 | 26300.9457 | 044f3b8 | 5 | Pass. Reason: SQLite error 26, file is not a database |
| 2026-12-23 | 26300.9457 | 044f3b8 | 6 | Pass. Five failures, each about a minute after a start |
| 2026-12-23 | 26300.9457 | 044f3b8 | 7 | Pass |
| 2026-12-23 | 26300.9457 | 044f3b8 | 8 | Pass, searched in `Properties` |
| 2026-12-24 | 26300.9457 | 38aa89e | 6 | Pass with a variant: the agent supervision threw after an agent exit. Four failures, exit code 1, all agents ended, each followed by a restart after 30 seconds (the failure count was already above 2) |

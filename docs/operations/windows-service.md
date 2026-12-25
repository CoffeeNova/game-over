# Windows service

How to run the Windows service on a development machine, Windows only. Shared prerequisites: [local development](local-development.md#prerequisites). Checks with several Windows accounts run on the [Windows test VM](windows-test-vm.md).

## Run in console mode

Console mode against the local API, from an elevated terminal: the data root `%ProgramFiles%\GameOver\data\` is accessible only to SYSTEM and administrators, and the service creates it when it is missing ([ADR-0030](../architecture/decisions/0030-windows-client-local-storage.md)). In console mode the device credential is bound to the developer account, so the installed service cannot read a credential written in console mode and treats the device as not paired. Start the [dev compose stack](server-development.md#dev-environment) and the [API](server-development.md#run-the-api) first (profile `GameOver.Host`, `http://localhost:5080`), then run from `src/`:

```
dotnet run --project windows/GameOver.Windows.Service --launch-profile GameOver.Windows.Service
```

The launch profile (also used by Rider and Visual Studio) passes `--console --environment Development`, so the service reads `appsettings.Development.json`, which points `Server:BaseUrl` to `http://localhost:5080`. At startup the service calls `GET /health/live` once and logs one of:

```
GameOver server reachable: status 200 in 106.2821 ms.
GameOver server unreachable: ConnectionFailed, status (null).
```

An unreachable server never stops the service. The check runs once, so restart the service after starting the API.

`Server:BaseUrl` is required and has no default: without a value the service does not start in `Production`, and the error names the key. Outside `Development` it must be `https`. Override it in `%ProgramFiles%\GameOver\data\appsettings.machine.json` (`{ "Server": { "BaseUrl": "https://..." } }`) or with `--Server:BaseUrl=...`.

Arguments after `--` replace the `commandLineArgs` of the profile, so `dotnet run ... --launch-profile GameOver.Windows.Service -- --console` runs in `Production` and fails with the `Server:BaseUrl` message. Repeat all arguments you need (`--console --environment Development`).

`Sessions:RefreshInterval` sets how often the service reads the Windows sessions besides reading them on each session notification: 30 seconds as a service, 5 seconds in console mode, which gets no notifications. A configured value wins in both modes; it must be from `00:00:01` to `00:01:00`.

Console mode starts no agent: run `GameOver.Windows.Agent` from the IDE.

Logs go to the console and to `%ProgramFiles%\GameOver\data\logs\`. Environment variables are not read.

## Install as a service

Runs the service under the Service Control Manager the way it runs on a child's PC. Needs an elevated terminal (Run as administrator) and the .NET 11 runtime. Run from `src/`:

```
dotnet run ../deploy/windows/dev-install.cs -- install
dotnet run ../deploy/windows/dev-install.cs -- uninstall [--purge]
```

`install` builds both projects first (a compile error leaves the installed service running), creates or checks the data root `%ProgramFiles%\GameOver\data\` (a failure here leaves the installed service running too), disables an installed service so that no recovery restart happens during the publish, stops it if it runs, publishes the service to `%ProgramFiles%\GameOver\service\` and the agent to `%ProgramFiles%\GameOver\agent\`, registers the service `GameOver` as LocalSystem with automatic start, sets restart-on-failure recovery (restart after 5 s, 5 s, and 30 s, count reset after a day), and starts it. When the data root is a link, has another owner, or has changed permissions, `install` stops with the reason: check the folder and restore its permissions, or run `uninstall --purge` and install again. The service starts the agent in every signed-in session. Running `install` again updates the installation in place. If it fails after the service was disabled, the service stays disabled until an `install` succeeds.

`install` can print that the service is running although it fails right after: Windows shows it as running before it is ready, and restarts it after a failure. The reason is in the Application event log: `Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'GameOver.Windows.Service' } -MaxEvents 5 | ForEach-Object { $_.TimeCreated; $_.Properties.Value }` (`Message` can be empty).

`uninstall` stops and deletes the service, deletes the `service\` and `agent\` folders, and removes the Event Log source. It keeps `%ProgramFiles%\GameOver\data\` (logs, `appsettings.machine.json`, the local database `gameover.db`, `service.lock`, and the device credential) and prints that; `--purge` deletes the whole `%ProgramFiles%\GameOver\`. Without an installation, `uninstall` succeeds and says so.

Working with files in `%ProgramFiles%\GameOver\data\`:

- Read the logs from an elevated terminal, for example `Get-Content "$env:ProgramFiles\GameOver\data\logs\service-*.log" -Tail 50`. Do not open the folder in File Explorer: its Continue button [adds your account to the folder permissions permanently](https://learn.microsoft.com/en-us/troubleshoot/windows-server/windows-security/dont-have-permission-access-folder), and the service then refuses to start ("permissions changed").
- To undo that, run `icacls "$env:ProgramFiles\GameOver\data" /remove:g "<account>" /T` in an elevated terminal, then check with `icacls "$env:ProgramFiles\GameOver\data" /T` that only SYSTEM and Administrators are listed for the folder and everything in it. Keep `/T`: the button can change the files and subfolders too, and the service checks only the folder itself.
- Create `appsettings.machine.json` in the folder or copy it there, never move it: a file moved within the same volume keeps its old permissions instead of taking those of the folder.

The script is temporary: the MSI replaces it.

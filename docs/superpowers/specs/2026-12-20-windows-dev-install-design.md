# Windows client developer install script: design

Story: E06-F01-S02
Communication: comm/e06-f01-s02 (file `communication.md`, script `.agents/scripts/story-comm.sh`)

## Intent

Developers need to run the Windows service under the Service Control Manager the way it runs on a child's PC (LocalSystem, automatic start, restart on failure) long before the MSI exists (E12). One command installs the service and the agent from the working tree; one command removes them. The script is temporary and is deleted once the MSI replaces it, so it stays small and dependency-free.

## Goals

- `install` publishes the service and the agent to Program Files, registers and starts the service with automatic start and restart-on-failure recovery.
- `uninstall` removes the service, the binaries, and the Event Log source; `uninstall --purge` also removes the data folder.
- Both refuse to run without elevation and say so.
- Running `install` again over an existing installation works (idempotent).

## Non-goals

- Choosing the publish mode (Native AOT or self-contained single-file): E06-F01-S03.
- Launching the agent: nothing starts it until E06-F08. The script only copies it.
- Taking ownership or fixing the ACL of `%ProgramData%\GameOver\`: E06-F05-S01.
- CI coverage of the script.
- Any change to production code under `src/`.

## Constraints

- `.agents/rules/deploy.md`: committed scripts are Bash or C# file-based apps, never PowerShell. Each script folder has its own `Directory.Build.props` and `Directory.Packages.props`; `RestoreConfigFile` points to `src/nuget.config`; scripts build without warnings, follow `csharp.md` where it applies, and pass `dotnet csharpier check --config-path .csharpierrc <script-directory>` from `src/`. Documented commands run scripts from `src/`.
- Service name `GameOver`, hardcoded in `src/windows/GameOver.Windows.Service/Bootstrap/WindowsServiceBootstrap.cs`. The script must register exactly that name.
- The service reads `appsettings.json` from `AppContext.BaseDirectory` and its data root is always `%ProgramData%\GameOver\` (overview section 6.5).
- .NET 11 runtime is installed on every development machine (owner), so framework-dependent publishing is enough.

## Approaches

| Approach | Trade-off |
|---|---|
| A. C# file-based app that calls `dotnet` and the Windows CLI tools (`sc.exe`, `reg.exe`) | Least code, no NuGet packages, commands map one to one onto the acceptance criteria. Results are judged by exit codes and, for state, by the numeric state in `sc.exe query` output. |
| B. C# with Win32 service APIs (P/Invoke `CreateService`, `ChangeServiceConfig2`, or `ServiceController` package) | Typed errors, but several times more code for a throwaway script, and the full P/Invoke rules of `windows-client.md` apply. |
| C. Bash with `sc.exe` | Allowed for glue only; the branching here exceeds "short glue", and it needs an elevated Git Bash. |

Owner chose A.

## Decisions (all taken with the owner)

1. **Language: C# file-based app**, following `deploy.md`, not PowerShell as the story text said. Reason: the rule forbids PowerShell for committed scripts.
2. **One file with subcommands**, `build/windows/dev-install.cs`, instead of two scripts. Reason: install and uninstall share the service name, paths, elevation check, and stop-and-wait; two file-based apps cannot share code without a separate project. Same pattern as `deploy/compose/scripts/zitadel-bootstrap.cs` (`init | apply`).
   ```
   dotnet run ../build/windows/dev-install.cs -- install
   dotnet run ../build/windows/dev-install.cs -- uninstall [--purge]
   ```
3. **Folder `build/windows/`** with its own `Directory.Build.props` and `Directory.Packages.props`, copied from `deploy/compose/scripts/` with `RestoreConfigFile` adjusted to the folder depth. `deploy.md` placement line gains "local Windows client install scripts in `build/windows/`" (rules change approved by the owner), and so does the matching Consequences line of ADR-0021.
4. **Install layout: subfolders** `%ProgramFiles%\GameOver\service\` and `%ProgramFiles%\GameOver\agent\`. Reason: both apps are framework-dependent with their own `.deps.json`; in one folder the second publish silently overwrites shared DLLs of a different version and one process fails at load time. Overview section 6.5 gets one sentence stating this layout, so E06-F08 (agent launch and IPC path check) and E12 (MSI) use the same paths.
5. **Uninstall keeps `%ProgramData%\GameOver\` by default; `--purge` deletes the whole folder.** Reason: logs from the previous run are often why a developer reinstalls; later the folder holds the local database and the DPAPI device credential (E06-F05), and deleting them would force re-pairing on every reinstall; `appsettings.machine.json` is written by hand. `--purge` deletes everything, never "all but logs". The script prints whether the data was kept or deleted, with the path. Program Files, the service registration, and the Event Log source are always removed.
6. **Install steps**, in order:
   1. Elevation check (below).
   2. Build both projects with `dotnet build -c Release` before touching the installation, so a compile error leaves the installed service running.
   3. If the service exists and is not stopped, stop it (`sc.exe stop GameOver`) and wait up to 30 seconds for `STOPPED` (the service must stop within 10 seconds; 30 is margin). Timeout is a failure.
   4. Delete the contents of `service\` and `agent\`, then `dotnet publish -c Release --no-build -o <folder>` each project. Framework-dependent, no runtime identifier.
   5. Register: `sc.exe create` when the service does not exist, `sc.exe config` when it does, with `binPath=` the full path of `GameOver.Windows.Service.exe`, `start= auto` (not delayed: the service must run before a child signs in), `obj= LocalSystem`, `DisplayName= "Game Over"`. Then `sc.exe description`.
   6. Recovery: `sc.exe failure GameOver reset= 86400 actions= restart/5000/restart/5000/restart/30000` and `sc.exe failureflag GameOver 1` (recovery also runs when the service stops itself with an error exit code).
   7. Start (`sc.exe start GameOver`), wait up to 30 seconds for `RUNNING`, print the install paths and the service state.
7. **Uninstall steps**: elevation check; if the service exists, stop it (same wait) and `sc.exe delete GameOver`; delete `%ProgramFiles%\GameOver\`; delete the Event Log source registry key with `reg.exe delete HKLM\SYSTEM\CurrentControlSet\Services\EventLog\Application\<source> /f`, tolerating a missing key; with `--purge` delete `%ProgramData%\GameOver\`. When nothing is installed, uninstall succeeds and says so.
8. **Elevation check**: `WindowsPrincipal.IsInRole(WindowsBuiltInRole.Administrator)` on the current identity (false for a non-elevated token under UAC). Without elevation the script prints `Run from an elevated terminal (Run as administrator).`, changes nothing, and exits non-zero.
9. **Exit codes**: 0 success, 1 failure, 2 usage error (same convention as `zitadel-bootstrap.cs`). Every failing external command prints the command and its output and stops the script.
10. **No NuGet packages.** Service state comes from `sc.exe query GameOver`: exit code 1060 means not installed; the state is the numeric code in the `STATE` line (1 stopped, 4 running), which does not depend on the display language.
11. **Verification**: the script is not covered by automated tests (it needs elevation and changes the machine). Automated part: `dotnet build ../build/windows/dev-install.cs` without warnings and the CSharpier check, both from `src/`. Manual checklist below, run by the developer and reported in the PR. The checklist stays in this spec and the PR, not in `docs/operations/test-scenarios/`, because the script is temporary.
12. **Docs**: `docs/operations/local-development.md`, section "Run the Windows service", gains the install and uninstall commands, the layout, and the `--purge` behavior. Overview section 6.5 gains the layout sentence (decision 4). The story's acceptance criteria in `docs/backlog/epics/E06-windows-service.md` are rewritten to the one-script form (decisions 1 and 2); status set to Done at the end.

## Acceptance criteria and how they are proven

| Criterion | Proof |
|---|---|
| Script builds without warnings and is formatted | `dotnet build ../build/windows/dev-install.cs` and `dotnet csharpier check --config-path .csharpierrc ../build/windows` from `src/` |
| Refuses without elevation | Manual 1 |
| Publishes service and agent to `service\` and `agent\` under Program Files, registers LocalSystem with automatic start, starts it | Manual 2 |
| Repeated install works | Manual 3 |
| Restart-on-failure recovery is configured and works | Manual 2 (`sc qfailure`, `sc qfailureflag`), Manual 4 |
| Uninstall removes everything except data; `--purge` removes data | Manual 5, 6 |
| Uninstall with nothing installed succeeds | Manual 7 |

Manual checklist (run on a development machine, elevated unless stated):

1. From a non-elevated terminal, `install` and `uninstall` each print the elevation message, exit non-zero, and change nothing.
2. `install` on a machine without the service: files exist in `%ProgramFiles%\GameOver\service\` and `\agent\`; `sc qc GameOver` shows `AUTO_START` and `LocalSystem`; `sc qfailure GameOver` shows the three restart actions and reset 86400; `sc qfailureflag GameOver` shows the flag set; `sc query GameOver` shows `RUNNING`; a log file appears in `%ProgramData%\GameOver\logs\`.
3. `install` again: no error, service `RUNNING`.
4. `taskkill /f /im GameOver.Windows.Service.exe`: the service is `RUNNING` again after about 5 seconds.
5. `uninstall`: `sc query GameOver` reports the service does not exist; `%ProgramFiles%\GameOver\` is gone; `%ProgramData%\GameOver\` still exists; output says data was kept.
6. `install`, then `uninstall --purge`: `%ProgramData%\GameOver\` is gone too; output says data was deleted.
7. `uninstall` again: exits 0 and says nothing is installed.

## Left to the builder

- **Event Log source name.** Hypothesis: `AddWindowsService` sets the Event Log source to the host's `ApplicationName`, `GameOver.Windows.Service`, and LocalSystem creates the source on the first Warning or higher entry. Confirm from the hosting code or on the machine (`HKLM\SYSTEM\CurrentControlSet\Services\EventLog\Application\`) and use the confirmed name.
- Windows-only API guard for the analyzers (`OperatingSystem.IsWindows()` check at start or a Windows target framework property in the script).
- Internal structure of the script, within `csharp.md` and `csharp-style.md` where they apply (method size, constants, no Boolean behavior parameters).
- Working directory for `dotnet` calls: `src/` under the repository root, found from `AppContext.GetData("EntryPointFileDirectoryPath")` as in `zitadel-bootstrap.cs`, so `src/global.json` applies.

## Approvals

- Rules change in `deploy.md` (decision 3): approved by the owner.
- ADR-0021, Consequences: the script placement line gains the same `build/windows/` entry as `deploy.md`, updated in place (approved by the owner). No new ADR.
- No new dependency, no new kind of child data, no hosting cost.

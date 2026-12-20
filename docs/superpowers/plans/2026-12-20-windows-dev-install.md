# Windows client developer install script Implementation Plan

Story: E06-F01-S02
Communication: branch `comm/e06-f01-s02`, file `communication.md`, script `.agents/scripts/story-comm.sh`

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** One C# file-based app, `build/windows/dev-install.cs`, installs the Windows service and agent from the working tree into Program Files as an auto-start LocalSystem service with restart-on-failure recovery, and uninstalls them.

**Architecture:** A single file-based app with `install` and `uninstall [--purge]` subcommands. It shells out to `dotnet` (build and publish), `sc.exe` (register, configure, query, start, stop, delete), and `reg.exe` (Event Log source key). No NuGet packages, no production code changes.

**Tech Stack:** .NET 11 SDK file-based apps (`dotnet run <file>.cs`), Windows `sc.exe` and `reg.exe`.

**Spec:** `docs/superpowers/specs/2026-12-20-windows-dev-install-design.md`

## Global Constraints

- Committed scripts: C# file-based app only, never PowerShell (`.agents/rules/deploy.md`).
- Script folder `build/windows/` has its own `Directory.Build.props` and `Directory.Packages.props`; `RestoreConfigFile` points to `src/nuget.config`.
- Builds without warnings (`TreatWarningsAsErrors`); passes `dotnet csharpier check --config-path .csharpierrc ../build/windows` from `src/`; follows `csharp.md` and `csharp-style.md` where they apply. Their `globs` cover only `src/`, so they do not load automatically for `build/windows/dev-install.cs`: read both files before writing the script.
- No NuGet packages (no `#:package`).
- Service name `GameOver` (must equal `ServiceName` in `src/windows/GameOver.Windows.Service/Bootstrap/WindowsServiceBootstrap.cs`), display name `Game Over`.
- Install root `%ProgramFiles%\GameOver\`, subfolders `service\` and `agent\`. Data root `%ProgramData%\GameOver\`. Use `Environment.SpecialFolder.ProgramFiles` and `CommonApplicationData`.
- Recovery: `reset= 86400 actions= restart/5000/restart/5000/restart/30000`, `failureflag 1`.
- Stop and start waits: 30 seconds each.
- Exit codes: 0 success, 1 failure, 2 usage.
- Elevation message, exact: `Run from an elevated terminal (Run as administrator).`
- Documented commands run from `src/`: `dotnet run ../build/windows/dev-install.cs -- install` and `dotnet run ../build/windows/dev-install.cs -- uninstall [--purge]`.
- No changes under `src/`. Nothing outside `docs/superpowers/` may mention the spec or this plan.

## Review Focus

- Install while the service is running and a file in `service\` is locked: the stop wait must complete before deleting; a timeout fails with a clear message instead of a half-deleted folder. Covered by manual check 3.
- Compile error in the working tree: build runs before stop, so the installed service keeps running. Covered by manual check 8 (Task 2).
- Service exists but is already stopped (for example after a crash beyond recovery): install and uninstall must skip the stop, not wait for a state change. Covered by manual check 9 (Task 2).
- Uninstall when `%ProgramFiles%\GameOver\` or the Event Log key is already missing: no error. Covered by manual check 7.
- Non-English Windows: state detection uses the numeric code in the `STATE` line and exit code 1060, never text. Reviewed in Task 1 code review; no localized machine required.

---

### Task 1: Script folder, shared helpers, and `uninstall`

**Files:**
- Create: `build/windows/Directory.Build.props` (copy of `deploy/compose/scripts/Directory.Build.props`, `RestoreConfigFile` = `$(MSBuildThisFileDirectory)../../src/nuget.config`, comment wording adjusted)
- Create: `build/windows/Directory.Packages.props` (copy of `deploy/compose/scripts/Directory.Packages.props`)
- Create: `build/windows/dev-install.cs`

**Interfaces:**
- Produces (used by Task 2), all `internal static` in `dev-install.cs`:
  - `Installation`: constants `ServiceName = "GameOver"`, `DisplayName = "Game Over"`, `Description = "Game Over screen time service (development install)."`, `EventLogSource` (confirmed name, see Step 1); properties `Root`, `ServiceFolder`, `AgentFolder`, `ServiceExecutable` (`ServiceFolder\GameOver.Windows.Service.exe`), `DataRoot`, `SourceRoot` (`<repository root>\src`, from `AppContext.GetData("EntryPointFileDirectoryPath")` as in `zitadel-bootstrap.cs`).
  - `enum ServiceState { NotInstalled, Stopped, Running, Other }`.
  - `ServiceControl.Query(CancellationToken) -> Task<ServiceState>`: `sc.exe query GameOver`; exit code 1060 is `NotInstalled`; otherwise the number after `STATE` and `:` (1 `Stopped`, 4 `Running`, else `Other`).
  - `ServiceControl.StopIfRunning(CancellationToken) -> Task`: no-op for `NotInstalled` and `Stopped`; otherwise `sc.exe stop` and poll `Query` until `Stopped`, failing after 30 seconds.
  - `ServiceControl.WaitFor(ServiceState, CancellationToken) -> Task`: polls every 500 ms up to 30 seconds.
  - `Commands.Run(string fileName, IReadOnlyList<string> arguments, CancellationToken) -> Task<CommandResult>` with `record CommandResult(int ExitCode, string Output)`, and `Commands.RunChecked(...)` that throws `ScriptFailure` (a `sealed class : Exception`) with the command line and output on a non-zero exit code. `dotnet` calls use `Installation.SourceRoot` as working directory.
  - `Elevation.IsElevated() -> bool`: `new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)`.
- Top level: `args switch { ["install"] => ..., ["uninstall"] => Uninstall(DataHandling.Keep), ["uninstall", "--purge"] => Uninstall(DataHandling.Purge), _ => Usage() }` with `enum DataHandling { Keep, Purge }` (no Boolean parameter). Elevation is checked before any subcommand runs; without it print the exact message and return 1. `ScriptFailure` is caught once at top level: print its message to stderr, return 1. `Usage()` prints both command lines to stderr and returns 2.

- [ ] **Step 1: Confirm the Event Log source name**

Read the `AddWindowsService` source for the .NET version pinned in `src/global.json` (`Microsoft.Extensions.Hosting.WindowsServices`, `EventLogSettings.SourceName` default). Spec hypothesis: `GameOver.Windows.Service` (the host `ApplicationName`). If the source code does not settle it, ask the designer through the channel. Use the confirmed value for `Installation.EventLogSource`.

- [ ] **Step 2: Create the two props files**

- [ ] **Step 3: Write `dev-install.cs` with the helpers above and `Uninstall(DataHandling, CancellationToken) -> Task<int>`**

Uninstall steps: `ServiceControl.Query`; if not `NotInstalled`, `StopIfRunning` then `sc.exe delete GameOver`; delete `Installation.Root` if it exists; `reg.exe delete HKLM\SYSTEM\CurrentControlSet\Services\EventLog\Application\<EventLogSource> /f`, ignoring the "not found" exit code (check `reg.exe query` first, or accept exit code 1 only when the key is absent); for `Purge` delete `Installation.DataRoot` if it exists. Output lines, each printed when it applies: `Service GameOver removed.` or `Service GameOver is not installed.`; `Data kept: <DataRoot>` or `Data deleted: <DataRoot>`. First line of the file: a one-line comment naming the purpose and pointing to `docs/operations/local-development.md#run-the-windows-service`, like `zitadel-bootstrap.cs`.

Windows-only analyzer warnings (CA1416): satisfy them with an `OperatingSystem.IsWindows()` guard at the top (print `Windows only.` and return 1) or a Windows target framework property; your choice.

- [ ] **Step 4: Build and format check**

Run from `src/`:
```
dotnet build ../build/windows/dev-install.cs
dotnet csharpier check --config-path .csharpierrc ../build/windows
```
Expected: build succeeded with 0 warnings; CSharpier reports no unformatted files (run `dotnet csharpier format --config-path .csharpierrc ../build/windows` first if needed).

- [ ] **Step 5: Manual checks 1 (uninstall part) and 7**

From a non-elevated terminal in `src/`: `dotnet run ../build/windows/dev-install.cs -- uninstall` prints the elevation message, exit code 1. From an elevated terminal with nothing installed: `uninstall` exits 0 and prints `Service GameOver is not installed.` and `Data kept: ...`. `dotnet run ../build/windows/dev-install.cs -- foo` exits 2 with usage.

### Task 2: `install`

**Files:**
- Modify: `build/windows/dev-install.cs`

**Interfaces:**
- Consumes: everything Task 1 produces.
- Produces: `Install(CancellationToken) -> Task<int>`.

- [ ] **Step 1: Implement `Install`**

Steps, in this order (spec decision 6):
1. `dotnet build windows/GameOver.Windows.Service/GameOver.Windows.Service.csproj -c Release` and the same for `windows/GameOver.Windows.Agent/GameOver.Windows.Agent.csproj`, before touching the installation.
2. `ServiceControl.StopIfRunning`.
3. Delete `ServiceFolder` and `AgentFolder` if present; `dotnet publish <csproj> -c Release --no-build -o <folder>` for each. No runtime identifier, no self-contained flag.
4. If `Query` returns `NotInstalled`: `sc.exe create GameOver binPath= "<ServiceExecutable>" start= auto obj= LocalSystem DisplayName= "Game Over"`; otherwise `sc.exe config` with the same options. Pass each `option=` and its value as separate arguments (sc.exe requires the space after `=`).
5. `sc.exe description GameOver "<Description>"`.
6. `sc.exe failure GameOver reset= 86400 actions= restart/5000/restart/5000/restart/30000`, then `sc.exe failureflag GameOver 1`.
7. `sc.exe start GameOver`, `ServiceControl.WaitFor(ServiceState.Running)`.
8. Print `Service: <ServiceFolder>`, `Agent: <AgentFolder>`, `Data: <DataRoot>`, `Service GameOver is running.`

- [ ] **Step 2: Build and format check**

Same commands and expected output as Task 1 Step 4.

- [ ] **Step 3: Run the full manual checklist**

Run every check from the spec (1 to 7) plus these two, elevated unless stated, and record each result for the PR description:

8. With the service installed and running, add a deliberate compile error to `src/windows/GameOver.Windows.Service/Program.cs`, run `install`: it fails at the build step with exit code 1, `sc query GameOver` still shows `RUNNING`. Revert the change.
9. `sc stop GameOver`, then `install`: succeeds without waiting 30 seconds at the stop step; then `sc stop GameOver` and `uninstall`: succeeds the same way.

Expected: all nine pass. Any failure goes back to Task 1 or Task 2.

### Task 3: Documentation, rules, and backlog

**Files:**
- Modify: `.agents/rules/deploy.md` (Scripts placement line)
- Modify: `docs/architecture/decisions/0021-repository-layout.md` (Consequences, line starting `- C# file-based scripts live with their purpose:`)
- Modify: `docs/architecture/overview.md` (section 6.5, Paths paragraph)
- Modify: `docs/operations/local-development.md` (section "Run the Windows service")
- Modify: `docs/backlog/epics/E06-windows-service.md` (story E06-F01-S02)

- [ ] **Step 1: `deploy.md`**

In the line starting `- Place C# scripts by purpose:` add `local Windows client install scripts in build/windows/` (code-formatted path) to the list. Change nothing else in the file. Add the same list entry, in the same words, to the ADR-0021 Consequences line `- C# file-based scripts live with their purpose: ...`; change nothing else in the ADR (owner approved updating it in place, no new ADR).

- [ ] **Step 2: Overview 6.5**

After the first sentence of the Paths paragraph, add one sentence: the service and the agent are installed in separate subfolders, `%ProgramFiles%\GameOver\service\` and `%ProgramFiles%\GameOver\agent\`, because each is published with its own dependencies.

- [ ] **Step 3: `local-development.md`**

Extend "Run the Windows service" with a subsection "Install as a service" containing: prerequisite (elevated terminal, .NET 11 runtime), the two commands from Global Constraints, what install does (build, stop, publish to the two subfolders, register LocalSystem auto start, recovery values, start), that rerunning install updates in place, that uninstall keeps `%ProgramData%\GameOver\` (logs, `appsettings.machine.json`, later the local database and device credential) and `--purge` deletes it, and that the script is replaced by the MSI later. Keep the existing console-mode text.

- [ ] **Step 4: Backlog story**

Rewrite the E06-F01-S02 acceptance criteria to: `build/windows/dev-install.cs` (C# file-based app) with `install`, which publishes service and agent to `%ProgramFiles%\GameOver\service\` and `agent\` and registers the service with automatic start and restart-on-failure recovery, and `uninstall`, which removes service, binaries, and Event Log source, keeping `%ProgramData%\GameOver\` unless `--purge` is given. Both require elevation and say so. Add to Notes: one C# script instead of PowerShell per `deploy.md`; data kept by default because later it holds the local database and device credential. Set Status to `Done` when the PR is ready.

- [ ] **Step 5: Check docs**

Search the changed docs for em-dashes and hard-wrapped paragraphs (none allowed), and confirm no file outside `docs/superpowers/` mentions the spec or plan.

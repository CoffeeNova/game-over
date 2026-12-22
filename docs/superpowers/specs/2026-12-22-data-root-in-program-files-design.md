# Data root in Program Files: design

Story: E06-F05-S01, same PR (54). Replaces D1 and D2 of `2026-12-21-protected-local-storage-design.md` and the parts of D3, D4, and D7 named below. D5 (database) and D6 (device credential) stay as they are.

## Intent

A child with a standard Windows account must not be able to read or change the service's data, or stop the service from starting. The security audit of 2026-12-22 found that this cannot be reached reliably in `%ProgramData%`, where standard users may create entries: the service and the installer had to take over and clean up things a child controls. The data moves to a place where a child cannot create anything, and the clean-up code goes away.

## Goals

- Data root `%ProgramFiles%\GameOver\data`, full access for SYSTEM and Administrators only, no access for anybody else.
- Neither the service nor the installer ever adopts, cleans, or deletes something a standard user could have created.
- Work at service start does not grow with anything a standard user controls.
- `uninstall` keeps the data, `uninstall --purge` deletes it.

## Non-goals

- Connecting to the service control manager before initialization. Separate story (see Backlog).
- Moving data from `%ProgramData%\GameOver`. Nothing is released; developers copy `appsettings.machine.json` by hand and delete the old folder.
- The MSI (E12) and the updater. Only their backlog notes and ADR texts change.
- Protection against an administrator, as before.

## Approaches

| Approach | Trade-off | Outcome |
|---|---|---|
| `%ProgramFiles%\GameOver\data` | Standard users cannot create entries there, so nothing can be planted. Unusual place for data; uninstall and update must keep the folder | Chosen by the owner |
| `%ProgramData%\GameOver`, created by the installer only, install refused on a foreign folder | Usual place, but a child can block the installation, and the refusal needs its own code and tests | Rejected |
| `%ProgramData%\GameOver`, foreign folder taken over and cleaned (current PR) | Failed the security audit | Rejected |
| LocalSystem profile | Logs are hard to find; behavior during a Windows feature update is not confirmed | Rejected |

Precedents: [Elastic Agent](https://www.elastic.co/docs/reference/fleet/installation-layout) keeps configuration and logs under its Program Files folder; osquery fixed [CVE-2019-3567](https://nvd.nist.gov/vuln/detail/CVE-2019-3567) by moving installations to Program Files.

## Design

### 1. Data root rule

One operation, `Ensure(dataRoot)`, used by the service at every start and by `dev-install.cs install`:

- Missing: create the folder with the protected ACL (owner Administrators; inheritable full control for SYSTEM and Administrators; inheritance from the parent disabled).
- Present: verify that it is a directory, not a reparse point, owned by SYSTEM or Administrators, and has exactly the protected ACL. If so, continue.
- Anything else: fail with an error that names the reason (not a directory, reparse point, foreign owner, permissions changed). No repair, no deletion, no look at the contents.

Creating a missing folder at service start is safe here because only administrators and SYSTEM can write to the parent. It also keeps console mode working without a prior install.

Failing instead of repairing: only an administrator can cause a mismatch, and once the permissions were open, the contents can no longer be trusted. The administrator checks the folder and restores its permissions, or runs `uninstall --purge` and installs again.

The decision stays a pure function in `GameOver.Windows.Application`. Reading the facts and creating the folder uses the managed .NET file system and ACL types; handle-based access is no longer needed because no standard user can change the path between two steps.

### 2. Startup

RedirectionGuard, `Ensure`, `service.lock`, build the host, log, start the host. Same order as today. An information entry is logged when the folder was created, nothing when it was verified.

### 3. Mitigations that lose their reason

- RedirectionGuard stays in the service (warning when unavailable) as general hardening for a SYSTEM process. The refusal in `dev-install.cs`, and the planned one in the MSI, are removed: the installer no longer works in a folder a standard user can write to.
- The Developer Mode check and its warning are removed: symbolic links cannot be planted in the data root.

### 4. Install and uninstall

- `install` calls `Ensure` and stops with the reason when it fails.
- `uninstall` deletes `service\` and `agent\`, keeps `data\`, and prints its path.
- `uninstall --purge` deletes the whole `%ProgramFiles%\GameOver`.

### 5. Code removed and kept

- Removed: `DataRootSanitizer`, `LinkSafeDeletion`, `EntryHandle`, `Native/FileHandles`, `TokenPrivileges`, `DeveloperMode`, the recreate and aside logic, the outcome types that only described it, and their tests.
- Reduced: `DataRootProtection`, `DataRootPolicy`, `ProtectedAcl`, `StartupReport`.
- Changed: `ServiceHostPaths` (new root), `dev-install.cs`.
- Unchanged: database, migrations, device credential, `SingleInstanceLock`, the `DataProtectionScope` fitness rule.

## Tests

| # | Criterion | Level |
|---|---|---|
| 1 | Missing root is created with exactly the protected ACL | Integration, Elevated |
| 2 | Correct root passes, and its contents are not changed | Integration, Elevated |
| 3 | Root with an extra Users entry, or with inheritance enabled, fails with "permissions changed"; ACL and contents stay as they were | Integration, Elevated |
| 4 | Root that is a junction fails; the target is untouched | Integration |
| 5 | Root that is a file fails; the file is untouched | Integration |
| 6 | Root owned by an account other than SYSTEM or Administrators fails | Integration, Elevated |
| 7 | Decision table, one test per row | Unit |
| 8 | A failing rule stops the start before the lock is taken and the host is built | Integration |
| 9 | The machine data root is `%ProgramFiles%\GameOver\data` | Integration |
| 10 | As a standard user on an installed PC: creating an entry in `%ProgramFiles%\GameOver`, and listing, reading, or writing in `data`, are all denied | Manual |
| 11 | `install`, `uninstall`, `install` keeps `data`; `uninstall --purge` removes everything | Manual |

## Documentation

- ADR-0030: context, decisions 1 to 3, alternatives, and consequences rewritten. Residual risks about aside folders, deletion windows, and starts after `--purge` are removed with the code they describe. The list headed "accepted by the owner" keeps only risks the owner has accepted.
- ADR-0026: the updater keeps the previous MSI and the database copy in a folder under the data root.
- `overview.md` section 6.5 and the update section, `security-and-privacy.md`, `windows-client.md`, `tests.md`, `local-development.md`: new path and rule.
- Backlog E06 and E12: story criterion and notes. E12: the MSI must keep `data` on uninstall and upgrade.

## Backlog

New story in E06-F01: the service connects to the service control manager before it initializes, so that a failed start is restarted by the recovery actions. Today a process that dies before connecting is not restarted (manual check recorded in ADR-0030).

## Review

1. One review of the changes since `37c8637` only.
2. A repeated security audit with the same role, which also checks that both critical findings are closed.

## Not verified

- That a Windows feature update keeps `%ProgramFiles%\GameOver\data`. To check with the MSI (E12).
- The rights of a standard user on an installed PC, until manual check 10. On the development PC, `C:\Program Files` gives `BUILTIN\Users` read and execute only.

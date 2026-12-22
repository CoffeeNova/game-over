# Protected local storage: design

Story: E06-F05-S01
Communication: branch `comm/e06-f05-s01`, file `communication.md`, script `.agents/scripts/story-comm.sh`

## Intent

The Windows service needs a place for its local state that a child (a standard Windows user with physical access) cannot read or change: a SQLite database in `%ProgramData%\GameOver\`, and the device credential (the RSA private key created by pairing in E04-F01-S03) stored there so that only the service can decrypt it. This story builds the storage and its protection. It does not create a key: pairing does.

## Goals

- The data root `%ProgramData%\GameOver\` is protected before the service reads anything from it, also when a child created the folder before installation.
- A local SQLite database with EF Core migrations that run at service start.
- A device credential store whose encryption only processes running as LocalSystem can undo, behind a port so a TPM key can replace it later.
- The developer install script prepares the data root the same way.

## Non-goals

- Generating the RSA key, pairing, token requests (E04-F01-S03).
- HMAC over state (M2). Its key will be protected the same way as the device credential (owner decision).
- Tamper events to the server (E08).
- Package rules for the Windows layers in the architecture tests (E01-F01-S07).
- The MSI (E12). It must apply the same data root rule; this is noted in the backlog.

## Anti-goals

- A service that refuses to enforce because its folder looked suspicious. The service repairs or recreates the folder and keeps running.
- A service crash loop caused by an undecryptable credential.
- Following a junction or symbolic link while deleting, resetting permissions, or writing as SYSTEM.

## Constraints

- `GameOver.Windows.Application` targets `net11.0` and must not call Windows APIs (ADR-0014, Windows client). Windows calls live in `.Infrastructure` and `.Service`.
- The data root is never configurable (`windows-client.md`).
- The host reads `appsettings.machine.json` from the data root and opens log files there while it is built (`WindowsServiceBootstrap`), so the data root must be protected before `ServiceHostFactory.CreateBuilder` runs.
- Local schema changes stay backward compatible with the previous release ([ADR-0026](../../architecture/decisions/0026-client-update-rollback.md)).
- The service is long-lived: one `DbContext` per operation, never one for the process lifetime (story notes).
- Every new package must be on the ADR-0011 allowlist (CI `Licenses` job).

## Approaches considered

### Pre-created or tampered data root

1. **Installer and service recreate a foreign folder (chosen by the owner).** The installer, run by an administrator, deletes an existing data root that SYSTEM or Administrators do not own and creates it again with the right ACL. The service applies the same rule at every start, because the installer may not have run (for example after `uninstall --purge` and a manual service start). Vendors fixed this class of bug the same way: installer creates the folder with an explicit ACL, and an existing folder with weak permissions is reset (examples: [CVE-2025-64669](https://cymulate.com/blog/cve-2025-64669-windows-admin-center/), [VU#208577](https://kb.cert.org/vuls/id/208577), [CVE-2024-10526](https://docs.velociraptor.app/announcements/advisories/cve-2024-10526/)).
2. Service refuses to start on a foreign folder. Rejected: a child who pre-creates the folder disables enforcement.
3. Service deletes only reserved file names owned by others. Rejected: our own construction with no external precedent.

### Device credential encryption

1. **DPAPI user scope (`DataProtectionScope.CurrentUser`) under LocalSystem, no additional entropy (chosen by the owner).** The blob is bound to the LocalSystem account's DPAPI master key, so a non-administrator process cannot decrypt it even with a copy of the blob.
2. DPAPI machine scope plus entropy, as the story first said. Rejected: [CryptProtectData](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata) documents that with `CRYPTPROTECT_LOCAL_MACHINE` any user of the computer can decrypt the data, and a constant entropy in public code is not a secret.
3. DPAPI-NG with a `SID=S-1-5-18` descriptor. Rejected: same effect as option 1 with more P/Invoke.
4. Non-exportable TPM key. Deferred: changes pairing and token signing; the port keeps it possible.

### Where the credential lives

1. **A table in the SQLite database (chosen by the owner).** One store; the credential is written in the same transaction as later pairing state; the first migration has a real table. The updater's database copy (ADR-0026) carries the blob under the same ACL.
2. A separate file. Rejected: a second protected artifact without a benefit.

## Decisions

Decisions are the owner's unless marked "architect's call".

### D1. Data root rule

The rule, applied by the service at every start and by `dev-install.cs install`. Revised after the security review of 2026-12-21 (owner decision to accept the full package).

Facts and decision:

- Facts: `Exists` (any entry with that name, also a dangling link), `IsDirectory`, `IsReparsePoint`, `OwnerIsTrusted` (owner `S-1-5-18` or `S-1-5-32-544`). They are read through one handle on the root (below), never by repeated path lookups.
- Decision, a pure function in `GameOver.Windows.Application`, unit-tested on Linux: missing → create; reparse point, not a directory, or foreign owner → recreate (with reason); otherwise → sanitize.

Handle-based work (`.Infrastructure`, P/Invoke with `LibraryImport`):

- The root is opened once with `CreateFileW` and `FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_BACKUP_SEMANTICS`, without `FILE_SHARE_DELETE`, so it cannot be renamed or replaced while the rule runs. Attributes and reparse tag come from `GetFileInformationByHandleEx`, the owner from `GetSecurityInfo` on that handle.
- Create: `FileSystemAclExtensions.Create(DirectoryInfo, DirectorySecurity)` with the protected ACL, then open the new root by handle and verify the facts (trusted owner, directory, no reparse point); otherwise throw. A bounded retry (3 attempts) covers a child recreating the name between delete and create.
- Recreate: rename the root aside to a random name in the same parent (`GameOver.removed-<random>`), create the new root, then delete the aside folder with the link-safe deletion. A failure to delete the aside folder is a `Warning` and is retried at the next start, never an exception. If the rename fails, the root is sanitized instead (it is then owned by Administrators after the take-ownership step).
- Sanitize (trusted root that may be unprotected, for example inheriting `BUILTIN\Users` create rights from `%ProgramData%`): walk the tree depth first before any ACL change that propagates. Ancestors stay open without `FILE_SHARE_DELETE` (pinned), each entry is opened with `FILE_FLAG_OPEN_REPARSE_POINT`, decided and acted on through its own handle:
  - every reparse point is deleted as a link, regardless of owner;
  - an entry whose owner is not trusted is deleted with its whole subtree (trusted entries below it are not kept);
  - a file with a link count above 1 is deleted instead of reset;
  - every kept entry keeps its trusted owner and gets a DACL with inherited entries only, no explicit entries.
- Final step: set owner Administrators and the protected ACL on the root through its handle, last, on a clean tree, so propagation walks nothing a child controls.
- Link-safe deletion (used by recreate, sanitize, and `dev-install.cs uninstall --purge`): per entry, take ownership and grant Administrators full control through the handle with `SeTakeOwnershipPrivilege` enabled, then delete with `SetFileInformationByHandle(FileDispositionInfoEx)` using POSIX semantics and ignore-read-only. A link is deleted, never followed.
- Privileges are enabled only around the operation and restored to their previous state afterwards (`AdjustTokenPrivileges` previous state); the service does not keep them enabled.
- Protected ACL: owner `S-1-5-32-544`; two allow entries, full control, `ContainerInherit | ObjectInherit`, for `S-1-5-18` and `S-1-5-32-544`; inheritance from `%ProgramData%` disabled. Owner Administrators rather than SYSTEM (architect's call): an elevated administrator can set it without extra privileges.

Outcome and failure:

- Outcomes: created; recreated (reason: reparse point, not a directory, foreign owner); repaired (protected ACL applied, nothing removed); repaired with foreign entries removed; unchanged. Logged once after the host is built: `Information` for created, repaired, unchanged; `Warning` for recreated (with reason) and for "Data root repaired: foreign entries removed." No names, counts, paths beyond the fixed data root, or SIDs (a SID identifies a Windows user).
- If the rule fails, the service throws and exits with an error. This can still happen under LocalSystem (a child process active during a start after `uninstall --purge`, accepted as residual risk, see ADR-0030). The exception reaches the Event Log through the .NET runtime's unhandled exception entry (hypothesis, checked manually), and SCM recovery restarts the service (also checked manually: events 7031 or 7034, explicit non-zero exit).

### D2. One implementation for service and installer (architect's call)

`dev-install.cs` references `GameOver.Windows.Infrastructure` with the file-based app directive `#:project` and calls the same data root code, instead of a copy. If `#:project` does not work from `deploy/windows/` (props, target framework), the builder stops and reports instead of copying the code. The MSI (E12) reuses the same code with RedirectionGuard (backlog note).

### D3. RedirectionGuard

- Enforce mode of `ProcessRedirectionTrustPolicy` through `SetProcessMitigationPolicy` (`LibraryImport`). Microsoft documents it for junctions created by non-administrators (error 448, `ERROR_UNTRUSTED_MOUNT_POINT`): [PROCESS_MITIGATION_REDIRECTION_TRUST_POLICY](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-process-mitigation-redirection-trust-policy), [MSRC blog](https://www.microsoft.com/en-us/msrc/blog/2025/06/redirectionguard-mitigating-unsafe-junction-traversal-in-windows). Inno Setup also claims symbolic links ([Inno Setup](https://jrsoftware.org/ishelp/topic_setup_redirectionguard.htm)); not relied on.
- Service: the first statement of `Main`. Any failure is a `Warning` logged after the host is built, and the service continues (owner decision: enforcement matters more than the mitigation).
- `dev-install.cs`: enabled first; on failure the installer refuses to run with a message, because install time is when a child may be logged in and the root may be foreign. The MSI applies the same rule.
- Developer Mode (standard users may create symbolic links) is out of the threat model, like a child with administrator rights, and documented. The service logs a `Warning` at start when Developer Mode is on. The registry value is a hypothesis (`HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock`, `AllowDevelopmentWithoutDevLicense` = 1); the builder verifies it against a primary source before relying on it, or reports.
- Residual risks recorded in ADR-0030: junctions without creator metadata (made before the feature existed on that machine) are trusted; an administrator-made junction moved into the root; PCs without the feature.

### D4. Startup order

1. Enable RedirectionGuard (result kept for logging).
2. Apply the data root rule to `ServiceHostPaths.DataRoot`.
3. Acquire the single-instance lock: file `service.lock` in the data root, opened with no sharing (`FileShare.None`) and held for the process lifetime. A second instance fails to start. A global named mutex is rejected: any user can create one while the service is stopped and block every later start.
4. Build the host (configuration, logging), then log the outcomes of steps 1 and 2 and the Developer Mode warning once, before the host starts.
5. Host start: the local database migration runs as the first hosted service.

`ServiceHostFactory.CreateBuilder` itself does not apply the rule, so the existing host tests keep running without elevation (architect's call).

### D5. Local database

- `Microsoft.EntityFrameworkCore.Sqlite`. One `DbContext` (`LocalDbContext`, internal, in `.Infrastructure/Data/`), registered with `AddDbContextFactory`; every operation creates and disposes its own context. Database file `%ProgramData%\GameOver\gameover.db` (architect's call on the name). The connection string is built from the data root in code, never from configuration.
- The Windows client does not reference server building blocks (ADR-0014), so `LocalDbContext` derives from `DbContext`. The server architecture rules (`ModuleDbContext`, `AddDbContextFactory` only in building blocks) do not apply: `ServerArchitecture.cs` loads only host, building block, module layer, and shared contracts assemblies (checked during design).
- Table and column names in snake case, like the server ([ADR-0020](../../architecture/decisions/0020-snake-case-database-naming.md); architect's call for consistency).
- Migrations are EF Core tool output in `.Infrastructure/Data/Migrations`, marked generated code in `.editorconfig` like the server's.
- Migration at start, in this order: delete any row of `__EFMigrationsLock` (a missing table is fine), because EF Core inserts that row on every `MigrateAsync` and a power cut can leave it, after which every start would wait forever ([SQLite provider limitations](https://learn.microsoft.com/en-us/ef/core/providers/sqlite/limitations#concurrent-migrations-protection)); the single-instance lock (D4) makes the delete safe. Then call `MigrateAsync` only when `GetPendingMigrationsAsync` is not empty, so a normal start writes nothing (a full disk does not block it). The whole step has a 5-minute timeout (architect's call: generous for a slow disk or a table rebuild); a timeout fails the start.
- A failed migration throws, the host fails to start, and the service exits with an error; SCM recovery restarts it (owner decision). A migration that fails after an update fails the ADR-0026 health check, so the updater rolls back. Residual risks recorded in ADR-0030: a database damaged by the disk, and a disk filled by a child exactly when an update brings a pending migration, keep the service in a restart loop until someone intervenes; whether opening a database with a hot journal after a crash needs new space is unverified. Rejected: running without local storage, and moving the damaged file aside and starting empty.
- ADR-0026 backward compatibility: starting against a database that already has a migration this build does not know (applied by a newer release) succeeds and changes nothing. Covered by a test.

### D6. Device credential

- Application ports (`GameOver.Windows.Application/Credentials/`, names are the architect's call):
  - `ICredentialProtection`: `Protect(byte[] secret) -> byte[]`, `Unprotect(byte[] blob) -> UnprotectResult`, where `union UnprotectResult(byte[], CredentialUnreadableError)`.
  - `IDeviceCredentialRecords`: read and write the single stored blob (`Read -> byte[]?`, `Write(byte[])`).
  - `IDeviceCredentials` with internal `DeviceCredentials`: `Save(DeviceCredential)` protects and writes; `Load -> union LoadDeviceCredentialResult(DeviceCredential, DeviceNotPaired)`.
  - `DeviceCredential` is a record holding the private key as PKCS#8 bytes. Pairing may add non-secret fields (key ID, subject) in its own table.
- `.Infrastructure`: `DpapiCredentialProtection` uses `ProtectedData` (package `System.Security.Cryptography.ProtectedData`) with `DataProtectionScope.CurrentUser` and no entropy. It turns `CryptographicException` from `Unprotect` into `CredentialUnreadableError`. It refuses to run while the thread impersonates another user (throws `InvalidOperationException`), because DPAPI user scope would bind the blob to that user. `DeviceCredentialRecords` stores the blob in table `device_credentials` (one row: fixed key, blob, write time) through `IDbContextFactory<LocalDbContext>`.
- A fitness test fails when code under `src/windows/` uses `DataProtectionScope.LocalMachine`, so a regression to machine scope cannot pass the other tests (they also pass with machine scope). Recorded in ADR-0030 and the ADR-0014 Enforcement list.
- No row: `DeviceNotPaired`, no log. Unreadable blob: `DeviceNotPaired` plus one `Warning` ("Device credential cannot be decrypted; the device is treated as not paired.") with no blob, key, or exception message. The service does not crash and does not restart. The unreadable row stays until pairing overwrites it (architect's call).
- No code logs, sends, or exposes secret bytes (`windows-client.md`).
- In `--console` mode the blob is bound to the developer's account, so the installed service cannot read a credential written in console mode and treats the device as not paired. Documented in local development.

### D7. Tests that need elevation

- Tests that set the owner to Administrators or apply the protected ACL need an elevated process. They carry `[Category("Elevated")]` and call a shared guard: without elevation they are `Inconclusive` (`Assume.That`) locally, and they fail when `GITHUB_ACTIONS` is `true`, so CI never skips them silently.
- GitHub-hosted Windows runners run as administrators with UAC disabled ([GitHub docs](https://docs.github.com/en/actions/reference/runners/github-hosted-runners#administrative-privileges)); the first CI run confirms it.
- Tests that enable a privilege (for example `SeRestorePrivilege` to set a foreign owner) restore the previous state, so later tests run with the production privilege state. A test that must prove take-ownership works runs without `SeRestorePrivilege` enabled.
- Junctions "made by a child" are created under a basic-user token (`runas /trustlevel:0x20000 "cmd /c mklink /J ..."`, hypothesis: RedirectionGuard treats them as untrusted; the test asserts error 448 on traversal, which confirms it), next to admin-made junctions.
- Logic without system calls (the D1 decision, the D6 Application service) has unit tests that need no elevation.

## Acceptance criteria and tests

Levels follow `.agents/rules/tests.md`. Infrastructure and Service classes are tested in `GameOver.Windows.IntegrationTests` (rule exception: those projects target `net11.0-windows`). "RG" means RedirectionGuard enabled in the test process (it cannot be turned off, so those tests share one non-parallel fixture that runs after the others or in its own test run, builder's choice).

| # | Criterion | Test | Level |
|---|---|---|---|
| 1 | Missing root is created with exactly the protected ACL, owner Administrators, inheritance disabled | Temp folder; read back owner, protection flag, and the two entries with their rights and inheritance flags | Integration, Elevated |
| 2 | Loosened root (extra Users entry, inheritance enabled) is repaired; trusted contents kept with inherited-only DACL | Temp folder with a trusted file that has an explicit Users entry; after the rule, root ACL is protected, the file exists and has no explicit entries | Integration, Elevated |
| 2a | Trusted unprotected root: child-owned file and child-owned folder are removed, trusted file kept; outcome "foreign entries removed" | Owners set to `S-1-5-32-545` on `appsettings.machine.json` and `logs\` | Integration, Elevated |
| 2b | Trusted unprotected root containing a junction (made under a basic-user token, and one made by an admin) to a target with a file: rule succeeds, the junction is gone, target file and target ACL unchanged | With RG | Integration, Elevated |
| 2c | File with two hard links in a trusted root is deleted, the other link's file keeps its ACL | Hard link to a file outside the root | Integration, Elevated |
| 3 | Root owned by a non-trusted owner is recreated empty with the protected ACL | Owner set to `S-1-5-32-545`, containing `appsettings.machine.json`; outcome "recreated, foreign owner"; no `GameOver.removed-*` folder remains | Integration, Elevated |
| 3a | A regular file named like the root is replaced by a protected folder | Outcome "recreated, not a directory" | Integration, Elevated |
| 4 | Root that is a junction is replaced by a real folder; the junction target is untouched | Junction to a temp target with a file | Integration, Elevated |
| 5 | Deletion does not follow a junction inside a foreign root | Foreign root containing a junction to a target with a file; target file still exists | Integration, Elevated |
| 5a | A foreign root whose entries deny everyone access is still deleted and recreated | File with a deny-everyone entry and the read-only attribute; test runs with `SeRestorePrivilege` restored to disabled | Integration, Elevated |
| 5b | Aside folder that cannot be deleted gives a `Warning`, not an exception, and is deleted at the next start | Hold an open handle on a file inside the aside folder during the first run | Integration, Elevated |
| 6 | Decision table: missing, reparse point, not a directory, foreign owner, trusted owner | One test per row of the pure decision function | Unit |
| 7 | Rule failure stops startup before the host is built | Startup step with a protection substitute that throws | Integration |
| 8 | Outcomes logged once with the right level, no SID or names; RG failure and Developer Mode logged as `Warning` | Fake logger, one record per case | Integration |
| 9 | RedirectionGuard is enabled in enforce mode | Enable, read back with `GetProcessMitigationPolicy` | Integration |
| 9a | With RG, traversing a junction made under a basic-user token fails with error 448 | With RG | Integration, Elevated |
| 9b | Installer refuses to run when RedirectionGuard cannot be enabled | The script's guard step with a failing enable | Manual (the script has no test project) |
| 10 | Migrations run at start on a fresh database; a second start writes nothing | Second start: history row count and database file write time unchanged | Integration |
| 11 | Database with an unknown later migration opens | Insert a history row for a migration this build does not have; start succeeds, data untouched | Integration |
| 11a | A leftover `__EFMigrationsLock` row does not block the start | Pre-insert the lock row; start completes within the test timeout | Integration |
| 12 | Migration hosted service is registered before every other hosted service | First `IHostedService` of the built host | Integration |
| 12a | A second instance fails while the first holds the lock file | Open `service.lock` with no sharing; startup step fails | Integration |
| 13 | Save then Load returns the same credential | `DeviceCredentials` with substitutes | Unit |
| 14 | No row gives `DeviceNotPaired` without a log | Substitute record store returns null | Unit |
| 15 | Unreadable blob gives `DeviceNotPaired` and one warning without secret bytes | Protection substitute returns `CredentialUnreadableError` | Unit |
| 16 | DPAPI round trip; blob differs from the secret; tampered, random, or empty blob gives `CredentialUnreadableError`, not an exception | `DpapiCredentialProtection` in the test process | Integration |
| 16a | Code under `src/windows/` does not use `DataProtectionScope.LocalMachine` | Fitness rule with a fixture that breaks it | Fitness (architecture tests) |
| 17 | Records persist across contexts and overwrite the single row | `DeviceCredentialRecords` against a temp SQLite file | Integration |
| 18 | `dev-install.cs install` prepares the data root before the service starts | Manual: pre-create `%ProgramData%\GameOver\` as a standard user with a file, run install, folder recreated with the protected ACL | Manual |
| 19 | Service mode: data root protected, database migrated; a failing start is visible in the Event Log and SCM restarts the service (7031 or 7034), exit code non-zero | Manual check, service installed with `dev-install.cs` | Manual |

Security-sensitive parts (ACL, DPAPI) have negative tests: 2a, 2b, 2c, 3, 3a, 4, 5, 5a, 9a, 15, 16, 16a. Cross-family tests do not apply: the store is local to one PC and has no family scope.

## Documentation changes (owner decision)

- New `docs/architecture/decisions/0030-windows-client-local-storage.md` (status Proposed, like the other Windows client ADRs) with D1, D3, D4, D5, D6, their rejected alternatives from Approaches considered, and the residual risks named in D1, D3, and D5; index entry in `docs/architecture/decisions/README.md`. The documents below link to it instead of repeating it.
- `docs/architecture/overview.md` section 6.5: device credential protected with DPAPI under the LocalSystem account (user scope), data root rule summary, RedirectionGuard.
- `docs/architecture/security-and-privacy.md`: the anti-tamper row for pre-created folders (installer and service recreate a foreign or linked root; RedirectionGuard); line 70 (DPAPI scope); line 73 residual risk: an administrator, or any process running as SYSTEM, can extract the key.
- [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md): DPAPI scope wording.
- `.agents/rules/windows-client.md`: "Credentials protected with DPAPI under LocalSystem (user scope), behind the `ICredentialProtection` port"; data root rule and RedirectionGuard before the host is built; file system work in the data root goes through handles, never by repeated path lookups.
- `docs/architecture/decisions/0014-clean-architecture-modules.md` Enforcement: the new fitness rule against `DataProtectionScope.LocalMachine` in `src/windows/`.
- `docs/backlog/epics/E06-windows-service.md`: story criterion "DPAPI machine scope plus additional entropy" becomes "DPAPI user scope under LocalSystem, no additional entropy"; notes record the decisions; note that the HMAC key (M2) uses the same protection and that the MSI (E12) reuses the data root code with RedirectionGuard and refuses to run without it; status. `docs/backlog/epics/E12-*.md`: the same MSI note.
- `docs/architecture/decisions/0011-license-agpl.md`: verified licenses of the new packages.
- `docs/operations/local-development.md`: console mode needs an elevated terminal; credential bound to the developer's account in console mode; `dev-install.cs install` resets a foreign data root and refuses to run without RedirectionGuard; Developer Mode is outside the threat model.
- `.agents/rules/tests.md`: the elevation guard and any reusable test helper.
- `.editorconfig`: generated code entry for the Windows migrations folder.

## Approvals

| Item | Status |
|---|---|
| DPAPI user scope under LocalSystem, no entropy (changes ADR-0024, overview, security doc, rules, story criterion) | Approved by the owner |
| Data root recreate rule in installer and service, RedirectionGuard | Approved by the owner |
| Security review package of 2026-12-21: handle-based sanitize before propagation, rename aside, lock file, migration lock cleanup, migrate only when pending, RedirectionGuard warn-and-continue in the service and required in the installer, Developer Mode out of scope with a warning, LocalMachine fitness rule | Approved by the owner |
| Credential in SQLite | Approved by the owner |
| Elevated test category, required in CI | Approved by the owner |
| New packages `Microsoft.EntityFrameworkCore.Sqlite` (and its SQLitePCLRaw dependencies), `System.Security.Cryptography.ProtectedData` | Open: licenses must pass the CI check; SQLite itself is public domain, which is not an SPDX allowlist entry, so the bundled native package's license metadata must be checked |
| New ADR-0030 "Windows client local storage protection" (D1, D3, D5, D6 with rejected alternatives); ADR-0024 keeps one line on the DPAPI scope with a link to it | Approved by the owner |
| Migration failure exits and relies on SCM restart | Approved by the owner |
| No new kind of child data: the database holds only the device credential in this story | No approval needed |
| No hosting cost | No approval needed |

## Left to the builder

- Exact type names inside the D6 shape, folder names inside the slices.
- How the RG tests are isolated from the rest of the run.
- How the elevated test sets a foreign owner (enabling `SeRestorePrivilege` in the test).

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

The rule, applied by the service at every start and by `dev-install.cs install`:

- Root missing: create it atomically with its ACL (`FileSystemAclExtensions.Create(DirectoryInfo, DirectorySecurity)`), then verify owner and that it is not a reparse point. `Directory.CreateDirectory` does not fail when the folder already exists, so the verification after creation is required.
- Root is a reparse point (junction or symbolic link), or its owner is neither SYSTEM nor BUILTIN\Administrators: delete it without following any reparse point (a link is removed as a link; its target is never touched), then create it as above.
- Otherwise: set the owner to BUILTIN\Administrators and replace the DACL with exactly the protected ACL below. The contents are kept.
- Protected ACL: two allow entries, full control, inherited by subfolders and files (`ContainerInherit | ObjectInherit`), for `S-1-5-18` (SYSTEM) and `S-1-5-32-544` (Administrators); inheritance from `%ProgramData%` disabled (`SetAccessRuleProtection(true, false)`). Children inherit from the root; their explicit entries are not reset (a child cannot have created entries inside a protected root).
- Owner is BUILTIN\Administrators (architect's call): an elevated administrator process can set it without enabling extra privileges, while setting SYSTEM needs `SeRestorePrivilege`.
- The decision (create, recreate with reason, repair, unchanged) is a pure function of three facts (exists, is reparse point, owner trusted) in `GameOver.Windows.Application`, unit-tested on Linux. The file system work is in `.Infrastructure`.
- A child may have set a deny entry on the foreign root or on entries inside it. Deleting takes ownership and resets the DACL of each entry first, with `SeTakeOwnershipPrivilege` enabled in the process token, and clears the read-only attribute (designer's call: otherwise a deny entry blocks the recreate). `dev-install.cs uninstall --purge` uses the same deletion.
- If the service cannot apply the rule (for example `--console` from a non-elevated terminal), it throws and the process exits with an error. Under LocalSystem this does not happen. The exception reaches the Event Log through the .NET runtime's unhandled exception entry; file logging does not exist yet at that point (architect's call: no custom pre-host logging). Verify the Event Log entry in the manual check (hypothesis: the runtime writes an Application log entry for an unhandled exception in a service process).
- The outcome is logged once after the host is built: `Information` for created, repaired, or unchanged; `Warning` for recreated, with the reason (reparse point or foreign owner). No path or user name beyond the fixed data root, no SID of the foreign owner (architect's call: the SID identifies a Windows user, which is personal data).

### D2. One implementation for service and installer (architect's call)

`dev-install.cs` references `GameOver.Windows.Infrastructure` with the file-based app directive `#:project` and calls the same data root code, instead of a copy. Reason: the owner asked for a test that recursive deletion does not follow a junction; with one implementation the test covers both callers. If `#:project` does not work from `deploy/windows/` (props, target framework), the builder stops and reports instead of copying the code.

### D3. RedirectionGuard

The first statement of the service's `Main`, before any file access, enables `ProcessRedirectionTrustPolicy` in enforce mode through `SetProcessMitigationPolicy` (`LibraryImport`, return value checked). It blocks following junctions and symbolic links created by non-administrators (error 448, `ERROR_UNTRUSTED_MOUNT_POINT`). Verified by the owner for Windows 11 and Windows 10 22H2. Sources: [PROCESS_MITIGATION_REDIRECTION_TRUST_POLICY](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-process-mitigation-redirection-trust-policy), [MSRC blog](https://www.microsoft.com/en-us/msrc/blog/2025/06/redirectionguard-mitigating-unsafe-junction-traversal-in-windows), [Inno Setup RedirectionGuard](https://jrsoftware.org/ishelp/topic_setup_redirectionguard.htm). It is defense in depth, not a replacement for D1. A failed call throws (the supported Windows versions all have it; architect's call). The installer script does not enable it (architect's call: it runs once, interactively, and D1 already removes links without following them).

### D4. Startup order

1. Enable RedirectionGuard.
2. Apply the data root rule to `ServiceHostPaths.DataRoot`.
3. Build the host (configuration, logging), then log the outcome of step 2 once through the host's logger, before the host starts.
4. Host start: the local database migration runs as the first hosted service, before every other hosted service. `IHost.StartAsync` starts hosted services one after another in registration order, so later services see a migrated database.

`ServiceHostFactory.CreateBuilder` itself does not apply the rule, so the existing host tests keep running without elevation (architect's call).

### D5. Local database

- `Microsoft.EntityFrameworkCore.Sqlite`. One `DbContext` (`LocalDbContext`, internal, in `.Infrastructure/Data/`), registered with `AddDbContextFactory`; every operation creates and disposes its own context. Database file `%ProgramData%\GameOver\gameover.db` (architect's call on the name). The connection string is built from the data root in code, never from configuration.
- The Windows client does not reference server building blocks (ADR-0014), so `LocalDbContext` derives from `DbContext`. The server architecture rules (`ModuleDbContext`, `AddDbContextFactory` only in building blocks) do not apply: `ServerArchitecture.cs` loads only host, building block, module layer, and shared contracts assemblies (checked during design).
- Table and column names in snake case, like the server ([ADR-0020](../../architecture/decisions/0020-snake-case-database-naming.md); architect's call for consistency).
- Migrations are EF Core tool output in `.Infrastructure/Data/Migrations`, marked generated code in `.editorconfig` like the server's.
- Migration at start: `Database.MigrateAsync` with the stopping token. A failed migration throws, the host fails to start, and the service exits with an error; SCM recovery restarts it (owner decision). A migration that fails after an update fails the ADR-0026 health check, so the updater rolls back. Known risk, recorded in the story notes: a database damaged by the disk keeps the service in a restart loop without enforcement until someone intervenes. Rejected: running without local storage (needs a degraded mode for every later feature), and moving the damaged file aside and starting empty (loses the credential and gives a child a way to reset local state).
- ADR-0026 backward compatibility: starting against a database that already has a migration this build does not know (applied by a newer release) succeeds and changes nothing. Covered by a test.

### D6. Device credential

- Application ports (`GameOver.Windows.Application/Credentials/`, names are the architect's call):
  - `ICredentialProtection`: `Protect(byte[] secret) -> byte[]`, `Unprotect(byte[] blob) -> UnprotectResult`, where `union UnprotectResult(byte[], CredentialUnreadableError)`.
  - `IDeviceCredentialRecords`: read and write the single stored blob (`Read -> byte[]?`, `Write(byte[])`).
  - `IDeviceCredentials` with internal `DeviceCredentials`: `Save(DeviceCredential)` protects and writes; `Load -> union LoadDeviceCredentialResult(DeviceCredential, DeviceNotPaired)`.
  - `DeviceCredential` is a record holding the private key as PKCS#8 bytes. Pairing may add non-secret fields (key ID, subject) in its own table.
- `.Infrastructure`: `DpapiCredentialProtection` uses `ProtectedData` (package `System.Security.Cryptography.ProtectedData`) with `DataProtectionScope.CurrentUser` and no entropy. It turns `CryptographicException` from `Unprotect` into `CredentialUnreadableError`. `DeviceCredentialRecords` stores the blob in table `device_credentials` (one row: fixed key, blob, write time) through `IDbContextFactory<LocalDbContext>`.
- No row: `DeviceNotPaired`, no log. Unreadable blob: `DeviceNotPaired` plus one `Warning` ("Device credential cannot be decrypted; the device is treated as not paired.") with no blob, key, or exception message. The service does not crash and does not restart. The unreadable row stays until pairing overwrites it (architect's call: deleting it is pairing's decision).
- No code logs, sends, or exposes secret bytes (`windows-client.md`).
- In `--console` mode the blob is bound to the developer's account, so the installed service cannot read a credential written in console mode and treats the device as not paired. Documented in local development.

### D7. Tests that need elevation

- Tests that set the owner to Administrators or apply the protected ACL need an elevated process. They carry `[Category("Elevated")]` and call a shared guard: without elevation they are `Inconclusive` (`Assume.That`) locally, and they fail when `GITHUB_ACTIONS` is `true`, so CI never skips them silently.
- Hypothesis to verify first in the plan: GitHub `windows-latest` runners run tests elevated. If they do not, the builder stops and reports.
- Logic without system calls (the D1 decision, the D6 Application service) has unit tests that need no elevation.

## Acceptance criteria and tests

Levels follow `.agents/rules/tests.md`. Infrastructure and Service classes are tested in `GameOver.Windows.IntegrationTests` (rule exception: those projects target `net11.0-windows`).

| # | Criterion | Test | Level |
|---|---|---|---|
| 1 | Missing root is created with exactly the protected ACL, owner Administrators, inheritance disabled | Temp folder; read back owner, protection flag, and the two entries with their rights and inheritance flags | Integration, Elevated |
| 2 | Loosened root (extra Users entry, inheritance enabled, other owner among SYSTEM/Administrators) is repaired; contents kept | Temp folder with a file; after the rule, ACL equals the protected ACL and the file still exists | Integration, Elevated |
| 3 | Root owned by a non-trusted owner is recreated empty with the protected ACL | Temp folder whose owner is set to a non-admin SID (test enables `SeRestorePrivilege`), containing `appsettings.machine.json`; after the rule the file is gone, the ACL is protected, outcome is "recreated, foreign owner" | Integration, Elevated |
| 4 | Root that is a junction is replaced by a real folder; the junction target is untouched | Junction to a temp target folder with a file; after the rule the root is a real empty folder and the target file still exists | Integration, Elevated |
| 5 | Recursive deletion does not follow a junction inside the root | Foreign-owned root containing a junction to a temp target with a file; after the rule the target file still exists | Integration, Elevated |
| 5a | A foreign root whose entries deny everyone access is still deleted and recreated | Foreign-owned root containing a file with a deny-everyone entry and the read-only attribute; after the rule the root is recreated empty | Integration, Elevated |
| 6 | Decision table: missing, reparse point, foreign owner, trusted owner | One test per row of the pure decision function | Unit |
| 7 | Rule failure stops startup before the host is built | Startup step with a protection substitute that throws: host is not built, exception propagates | Integration |
| 8 | Outcome logged once, recreate as `Warning` with reason, no SID | Host built with a given outcome and a fake logger; one record per case | Integration |
| 9 | RedirectionGuard is enabled in enforce mode | Wrapper enables the policy in the test process and the test reads it back with `GetProcessMitigationPolicy`; own non-parallel fixture. The policy cannot be turned off and stays for the rest of the run; acceptable because no test relies on following a link created by a non-administrator (designer's call: our wrapper can only act on the current process, so a child process would need a separate executable) | Integration |
| 10 | Migrations run at start on a fresh database; a second start is a no-op | Temp data root; start the migration hosted service twice; table `device_credentials` exists, migration history has one row per migration | Integration |
| 11 | Database with an unknown later migration opens | Insert a history row for a migration this build does not have; migration step succeeds and data is untouched | Integration |
| 12 | Migration hosted service is registered before every other hosted service | Resolve `IEnumerable<IHostedService>` from the built host; first entry is the migration service | Integration |
| 13 | Save then Load returns the same credential | `DeviceCredentials` with substitutes: protected bytes written, unprotected bytes returned | Unit |
| 14 | No row gives `DeviceNotPaired` without a log | Substitute record store returns null | Unit |
| 15 | Unreadable blob gives `DeviceNotPaired` and one warning without secret bytes | Protection substitute returns `CredentialUnreadableError`; one `Warning`, text contains no blob bytes | Unit |
| 16 | DPAPI round trip; blob differs from the secret; tampered blob gives `CredentialUnreadableError`, not an exception | `DpapiCredentialProtection` in the test process | Integration |
| 17 | Records persist across contexts and overwrite the single row | `DeviceCredentialRecords` against a temp SQLite file: write, write again, read returns the second value from a new context | Integration |
| 18 | `dev-install.cs install` prepares the data root before the service starts | Manual: pre-create `%ProgramData%\GameOver\` as a standard user with a file, run install, folder recreated with the protected ACL | Manual |
| 19 | Service mode: data root protected, database migrated, unhandled rule failure visible in the Event Log | Manual check in local development, service installed with `dev-install.cs` | Manual |

Security-sensitive parts (ACL, DPAPI) have negative tests: 3, 4, 5, 15, 16. Cross-family tests do not apply: the store is local to one PC and has no family scope.

## Documentation changes (owner decision)

- New `docs/architecture/decisions/0030-windows-client-local-storage.md` (status Proposed, like the other Windows client ADRs) with D1, D3, D5, D6, their rejected alternatives from Approaches considered, and the known migration risk; index entry in `docs/architecture/decisions/README.md`. The documents below link to it instead of repeating it.
- `docs/architecture/overview.md` section 6.5: device credential protected with DPAPI under the LocalSystem account (user scope), data root rule summary, RedirectionGuard.
- `docs/architecture/security-and-privacy.md`: the anti-tamper row for pre-created folders (installer and service recreate a foreign or linked root; RedirectionGuard); line 70 (DPAPI scope); line 73 residual risk: an administrator, or any process running as SYSTEM, can extract the key.
- [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md): DPAPI scope wording.
- `.agents/rules/windows-client.md`: "Credentials protected with DPAPI under LocalSystem (user scope), behind the `ICredentialProtection` port."
- `docs/backlog/epics/E06-windows-service.md`: story criterion "DPAPI machine scope plus additional entropy" becomes "DPAPI user scope under LocalSystem, no additional entropy"; notes record the decisions; note that the HMAC key (M2) uses the same protection and that the MSI (E12) applies the same data root rule; status.
- `docs/architecture/decisions/0011-license-agpl.md`: verified licenses of the new packages.
- `docs/operations/local-development.md`: console mode needs an elevated terminal; credential bound to the developer's account in console mode; `dev-install.cs install` resets a foreign data root.
- `.agents/rules/tests.md`: the elevation guard and any reusable test helper.
- `.editorconfig`: generated code entry for the Windows migrations folder.

## Approvals

| Item | Status |
|---|---|
| DPAPI user scope under LocalSystem, no entropy (changes ADR-0024, overview, security doc, rules, story criterion) | Approved by the owner |
| Data root recreate rule in installer and service, RedirectionGuard | Approved by the owner |
| Credential in SQLite | Approved by the owner |
| Elevated test category, required in CI | Approved by the owner |
| New packages `Microsoft.EntityFrameworkCore.Sqlite` (and its SQLitePCLRaw dependencies), `System.Security.Cryptography.ProtectedData` | Open: licenses must pass the CI check; SQLite itself is public domain, which is not an SPDX allowlist entry, so the bundled native package's license metadata must be checked |
| New ADR-0030 "Windows client local storage protection" (D1, D3, D5, D6 with rejected alternatives); ADR-0024 keeps one line on the DPAPI scope with a link to it | Approved by the owner |
| Migration failure exits and relies on SCM restart | Approved by the owner |
| No new kind of child data: the database holds only the device credential in this story | No approval needed |
| No hosting cost | No approval needed |

## Left to the builder

- Exact type names inside the D6 shape, folder names inside the slices.
- How test 9 runs the policy in a child process.
- How the elevated test sets a foreign owner (enabling `SeRestorePrivilege` in the test).

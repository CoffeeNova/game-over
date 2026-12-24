# ADR-0030: Windows client local storage

Status: Proposed

Owner decisions of 2026-12-21 and 2026-12-22 (data root location and rule, repository and unit of work). Written during E06-F05-S01.

## Context

- The Windows service keeps machine-level configuration, logs, the local database, and the device credential on the PC. A child with a standard account must not read or change them, or stop the service from starting. In `%ProgramData%` standard users may create files and folders, so a child can put entries at or next to the path the service uses.
- The device credential (private key) must not be readable by a non-administrator process, even with a copy of the stored bytes.
- The service restarts after a failed start, and an update may bring a database migration ([ADR-0026](0026-client-update-rollback.md)).

## Decision

1. Data root. The data lives in `%ProgramFiles%\GameOver\data`, where only administrators and SYSTEM can create entries in the parent folder. The service at every start and `dev-install.cs install` use one implementation (the script references the client projects through `#:project`): a missing root is created with a protected ACL (owner Administrators, full control for SYSTEM and Administrators only, inheritance disabled); an existing root must be a real directory, owned by SYSTEM or Administrators, with exactly that ACL. Anything else is rejected with the reason (not a directory, reparse point, foreign owner, permissions changed, access denied): the service does not start and the installation stops. Nothing is repaired, deleted, or searched. Only an administrator can cause a rejection, and once the permissions were open the contents can no longer be trusted. The rule is in `GameOver.Windows.Application` and reaches Windows through the port `IFileSystem` ([ADR-0014](0014-clean-architecture-modules.md), Infrastructure calls); the adapter compares the owner and the ACL. `uninstall` keeps the data, `uninstall --purge` deletes it.
2. RedirectionGuard. The service enables enforce mode of `ProcessRedirectionTrustPolicy` as the first statement of `Main`, as general hardening of a SYSTEM process: it then does not follow junctions made by non-administrators. A failure is a `Warning` and the service continues. The installer does not need it, because it does not work in folders a standard user can write to.
3. Startup order. RedirectionGuard, data root rule, single-instance lock (`service.lock`, opened with `FileShare.None`, held for the process lifetime), build the host, log the outcomes, host start with the database migration as the first hosted service. `ServiceHostFactory.CreateBuilder` does not apply the rule, so host tests run without elevation. A global named mutex is rejected: any user can create one while the service is stopped and block every later start.
4. Local database. SQLite through `Microsoft.EntityFrameworkCore.Sqlite`, file `gameover.db` in the data root, one internal `LocalDbContext`, snake case names ([ADR-0020](0020-snake-case-database-naming.md)), migrations as generated code. At start the stale `__EFMigrationsLock` row is deleted (the single-instance lock makes this safe), then `MigrateAsync` runs only when migrations are pending, with a 5-minute timeout. A failed migration stops the host and the service manager restarts the service; the [ADR-0026](0026-client-update-rollback.md) health check then rolls the update back. Starting against a database with a migration from a newer release succeeds and changes nothing. Data access follows the server's pattern with the client's own types ([ADR-0014](0014-clean-architecture-modules.md), Windows client): `Application` changes aggregates through `IRepository<T>` and commits them with `IUnitOfWork`. The context, repositories, and unit of work are scoped, and one operation is one scope, so all its changes are committed together or not at all. A hosted service creates a scope per operation, and the host validates scopes in every environment, so a scoped service resolved outside a scope fails; a scope whose commit failed is discarded.
5. Device credential. The private key (PKCS#8) is protected with DPAPI user scope (`DataProtectionScope.CurrentUser`) under the LocalSystem account, with no additional entropy, through the port `IUserDataProtection`, and stored as the aggregate `StoredDeviceCredential`, one row with a fixed ID in table `device_credentials`. Saving the credential does not commit; the caller commits it together with its other changes, for example the pairing state. An unreadable blob gives "not paired" and one `Warning` without secret data; the row stays until pairing overwrites it. `ICredentialProtection` in `Application` refuses to run while the thread impersonates another user. In `--console` mode the blob is bound to the developer's account.
6. Fitness rule. A test in `GameOver.ArchitectureTests` fails when source under `src/windows/` uses `DataProtectionScope.LocalMachine`, casts to `DataProtectionScope`, or imports it with `using static` or an alias, because the other tests also pass with machine scope.

## Alternatives

| Approach | Trade-off | Outcome |
|---|---|---|
| Data in `%ProgramFiles%\GameOver\data` | Standard users cannot put anything there. Unusual place for data; uninstall and update must keep the folder. Precedents: [Elastic Agent](https://www.elastic.co/docs/reference/fleet/installation-layout) keeps configuration and logs under its Program Files folder, osquery fixed [CVE-2019-3567](https://nvd.nist.gov/vuln/detail/CVE-2019-3567) by moving installations to Program Files | Chosen |
| Data in `%ProgramData%\GameOver`, foreign entries taken over and cleaned | The usual place, but privileged clean-up of entries a child controls cannot be made reliable: its duration depends on the child, and handles opened earlier keep their access after an ACL change | Rejected |
| Data in `%ProgramData%\GameOver`, created only by the installer, installation refused on a foreign folder | A child can block the installation | Rejected |
| Data in the LocalSystem profile | Logs are hard to find; behavior during a Windows feature update is not confirmed | Rejected |
| Repair a root whose permissions were changed | Hides that the contents may have been changed while the root was open | Rejected |
| DPAPI user scope under LocalSystem | Not readable by non-administrators | Chosen |
| DPAPI machine scope plus entropy | [CryptProtectData](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata) documents that any user of the computer can decrypt; a constant entropy in public code is not a secret | Rejected |
| DPAPI-NG with `SID=S-1-5-18` | Same effect as user scope with more P/Invoke | Rejected |
| Non-exportable TPM key | Changes pairing and token signing; the port keeps it possible | Deferred |
| Credential in the SQLite database | One store, same transaction as later pairing state | Chosen |
| Credential in a separate file | A second protected artifact without a benefit | Rejected |
| Client's own `IRepository<T>` and `IUnitOfWork`, only the members in use | Several changes in one transaction, same reading as the server. Specifications, read repositories, domain events, and automatic commit are added by the first story that needs them | Chosen |
| Full copy of the server's data access set | A new dependency and code that only tests call | Rejected |
| Narrow ports over `IDbContextFactory` | Each port commits alone, so the credential and the pairing state cannot share a transaction | Rejected |
| Global named mutex for one instance | Any user can block the service | Rejected |
| Run without local storage, or move a damaged database aside and start empty, after a failed migration | Hides the failure from the update rollback | Rejected |

## Consequences

- Residual risks, accepted by the owner:
  - An administrator, or any process running as SYSTEM, can extract the credential key. A child with administrator rights is outside the threat model.
  - A database damaged by the disk, or a disk filled by a child exactly when an update brings a pending migration, keeps the service in a restart loop until someone intervenes. Whether opening a database with a hot journal after a crash needs new space is unverified.
- Tests that apply the protected ACL need an elevated process (`[Category("Elevated")]`): without elevation they are inconclusive locally and fail when `GITHUB_ACTIONS` is `true`. [GitHub-hosted Windows runners run as administrators](https://docs.github.com/en/actions/reference/runners/github-hosted-runners#administrative-privileges); the first CI run on the story branch confirms that.
- Manual check of a failing start (2026-12-21, development PC, service installed with `dev-install.cs`, `service.lock` held by another process): the .NET runtime entry (Application log, id 1026, with the exception and stack) and an Application Error entry (id 1000) are written; the System log has id 7009 (timeout of 30000 ms waiting for the service to connect); ids 7031 and 7034 were not seen; the service ended `STOPPED` with exit codes 0 and SCM did not restart it within 42 seconds. The process dies before it connects to the service control manager, so the recovery actions of `sc failure` did not apply in this case. The same applies to a rejected data root. E06-F01-S04 changes the order. A failure after the host started (for example a failed migration) was not checked.
- An administrator can cause a rejection by accident: opening the data folder in File Explorer and choosing Continue [adds that user to its permissions permanently](https://learn.microsoft.com/en-us/troubleshoot/windows-server/windows-security/dont-have-permission-access-folder). [Local development](../../operations/local-development.md) describes how to read the logs and undo this.
- A second instance fails with "Another GameOver service instance is running."
- The MSI (E12) uses the same data root code and must keep `data` on upgrade and uninstall. That a Windows feature update keeps the folder is not verified yet; E12 checks it.
- Windows client packages added: `Microsoft.EntityFrameworkCore.Sqlite`, `EFCore.NamingConventions`, `Microsoft.EntityFrameworkCore.Design`, `System.Security.Cryptography.ProtectedData` ([ADR-0011](0011-license-agpl.md)).

## Update 2026-12-24: time accounting

- Specifications were added to the client: `IRepository<T>.List(specification)` with `Ardalis.Specification` in `Application` and `Ardalis.Specification.EntityFrameworkCore` in `Infrastructure` (MIT, the versions of the server). `IUnitOfWork.SaveChanges` returns the number of written rows.
- Time accounting writes every 5 seconds, so a disk filled by a child could end the service at any time and keep it in a restart loop. The owner decided that a failure of the local database does not end the service. Accounting runs its reads and writes through `ILocalDatabaseGuard`, which turns `SqliteException` and `DbUpdateException` into an error value ([ADR-0013](0013-expected-errors-as-unions.md)). The time of a failed step is lost, in the child's favour; the next step closes the open intervals before it counts again. One warning per SQLite error code is logged, repeated when the same code occurs an hour or more later, and one information entry when a write succeeds again. The repeat is needed because a step without rows does not show that saving works, so a later outage with a code already reported would otherwise be silent. Any other exception still ends the host, and a failed migration at start does too (Consequences).
- Rejected: keeping the unsaved time in memory and saving it later (state for a rare case that a crash loses anyway), and ending the host (the restart loop above).
- EF Core's own failure events are turned off for `LocalDbContext`: they log the exception, whose message can contain a SID, at every retry.

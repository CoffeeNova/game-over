# ADR-0030: Windows client local storage

Status: Proposed

Owner decisions of 2026-12-21. Written during E06-F05-S01.

## Context

- The Windows service keeps its configuration, logs, local database, and device credential under `%ProgramData%\GameOver\`. A child with a standard account can pre-create that folder, plant junctions or hard links in it, or loosen its permissions before the service or installer first touches it.
- The device credential (private key) must not be readable by a non-administrator process, even with a copy of the stored bytes.
- The service restarts after a failed start, and an update may bring a database migration ([ADR-0026](0026-client-update-rollback.md)).

## Decision

1. Data root rule (D1). At every service start and in `dev-install.cs install`, one implementation (`GameOver.Windows.Infrastructure`, used by the service and the script through `#:project`, no copy) reads the facts of the root through one handle opened without sharing delete (exists, directory, reparse point, owner is `S-1-5-18` or `S-1-5-32-544`) and decides with a pure function in `GameOver.Windows.Application`: missing, create; reparse point, not a directory, or foreign owner, recreate (rename aside, create, link-safe delete of the aside folder); otherwise sanitize. Sanitize walks the tree depth first by handle before any ACL change: reparse points are deleted as links, entries with a foreign owner are deleted with their subtree, files with more than one hard link are deleted, kept entries get an inherited-only DACL. Last, the root gets owner Administrators and a protected ACL: full control for SYSTEM and Administrators only. Deletion never follows a link, takes ownership through the handle with the needed privileges enabled only around the operation, and uses POSIX delete semantics. Outcomes are logged once without names, counts, or SIDs.
2. RedirectionGuard (D3). The service enables enforce mode of `ProcessRedirectionTrustPolicy` as the first statement of `Main`; a failure is a `Warning` and the service continues. `dev-install.cs` enables it first and refuses to run when it cannot. The service logs a `Warning` when Developer Mode is on.
3. Startup order (D4). RedirectionGuard, data root rule, single-instance lock (`service.lock`, opened with `FileShare.None`, held for the process lifetime), build the host, log the outcomes, host start with the database migration as the first hosted service. `ServiceHostFactory.CreateBuilder` does not apply the rule, so host tests run without elevation. A global named mutex is rejected: any user can create one while the service is stopped and block every later start.
4. Local database (D5). SQLite through `Microsoft.EntityFrameworkCore.Sqlite`, file `gameover.db` in the data root, one internal `LocalDbContext` created per operation through `AddDbContextFactory`, snake case names ([ADR-0020](0020-snake-case-database-naming.md)), migrations as generated code. At start the stale `__EFMigrationsLock` row is deleted (the single-instance lock makes this safe), then `MigrateAsync` runs only when migrations are pending, with a 5-minute timeout. A failed migration stops the host and the service manager restarts the service; the [ADR-0026](0026-client-update-rollback.md) health check then rolls the update back. Starting against a database with a migration from a newer release succeeds and changes nothing.
5. Device credential (D6). The private key (PKCS#8) is protected with DPAPI user scope (`DataProtectionScope.CurrentUser`) under the LocalSystem account, with no additional entropy, behind the `ICredentialProtection` port, and stored as one row in table `device_credentials`. An unreadable blob gives "not paired" and one `Warning` without secret data; the row stays until pairing overwrites it. Protection refuses to run while the thread impersonates another user. In `--console` mode the blob is bound to the developer's account.
6. Fitness rule. A test in `GameOver.ArchitectureTests` fails when source under `src/windows/` uses `DataProtectionScope.LocalMachine`, casts to `DataProtectionScope`, or imports it with `using static` or an alias, because the other tests also pass with machine scope.

## Alternatives

| Approach | Trade-off | Outcome |
|---|---|---|
| Installer and service recreate a foreign root | A foreign or linked root is replaced at every start | Chosen |
| Service refuses to start on a foreign root | A child who pre-creates the folder disables enforcement | Rejected |
| Delete only reserved names owned by others | Own construction with no external precedent | Rejected |
| DPAPI user scope under LocalSystem | Not readable by non-administrators | Chosen |
| DPAPI machine scope plus entropy | [CryptProtectData](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata) documents that any user of the computer can decrypt; a constant entropy in public code is not a secret | Rejected |
| DPAPI-NG with `SID=S-1-5-18` | Same effect as user scope with more P/Invoke | Rejected |
| Non-exportable TPM key | Changes pairing and token signing; the port keeps it possible | Deferred |
| Credential in the SQLite database | One store, same transaction as later pairing state | Chosen |
| Credential in a separate file | A second protected artifact without a benefit | Rejected |
| Global named mutex for one instance | Any user can block the service | Rejected |
| Run without local storage, or move a damaged database aside and start empty, after a failed migration | Hides the failure from the update rollback | Rejected |

## Consequences

- Residual risks, accepted by the owner:
  - An administrator, or any process running as SYSTEM, can extract the credential key. A child with administrator rights is outside the threat model, as is Developer Mode (standard users may create symbolic links; the service only warns).
  - RedirectionGuard distrusts junctions made by non-administrators ([Microsoft Learn](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-process-mitigation-redirection-trust-policy), [MSRC](https://www.microsoft.com/en-us/msrc/blog/2025/06/redirectionguard-mitigating-unsafe-junction-traversal-in-windows)). Junctions without creator metadata (made before the feature existed on that machine), an administrator-made junction moved into the root, and PCs without the feature remain trusted. The sanitize step removes every reparse point anyway.
  - A child process active in the root during a start after `uninstall --purge` can make the rule fail; the service exits and restarts.
  - A database damaged by the disk, or a disk filled by a child exactly when an update brings a pending migration, keeps the service in a restart loop until someone intervenes. Whether opening a database with a hot journal after a crash needs new space is unverified.
  - Deleting an entry, taking ownership of it, and reopening a root that denies access to the opening account each open the same path again instead of acting on the handle already held. Every reopen uses the reparse-point flag and reads the facts again before acting, so a swapped-in link is deleted as a link and not followed; a window between the two opens remains. The reopen of a root that denies access has no test.
  - A second instance, or any process that holds `service.lock` without sharing, makes the data root rule fail with a sharing violation before the lock check can report "another instance is running". The start fails closed with an unhandled exception instead of that message.
  - A standard user can plant a deeply nested `GameOver.removed-*` folder under `%ProgramData%` before the aside it names exists. The extended-length prefix lets the walk in `LinkSafeDeletion.DeleteEntry` go far past the old `MAX_PATH` limit, and it keeps a handle and the full path string of every level until it reaches the bottom, so memory grows with the square of the depth. A separate probe measured 31 MB for a 4,000-level tree; the depth an attacker can actually reach, and whether the service survives it, is unmeasured.
- Tests that change owner or apply the protected ACL need an elevated process (`[Category("Elevated")]`): without elevation they are inconclusive locally and fail when `GITHUB_ACTIONS` is `true`. [GitHub-hosted Windows runners run as administrators](https://docs.github.com/en/actions/reference/runners/github-hosted-runners#administrative-privileges); the first CI run on the story branch confirms that.
- Manual check of a failing start (2026-12-21, development PC, service installed with `dev-install.cs`, `service.lock` held by another process): the .NET runtime entry (Application log, id 1026, with the exception and stack) and an Application Error entry (id 1000) are written; the System log has id 7009 (timeout of 30000 ms waiting for the service to connect); ids 7031 and 7034 were not seen; the service ended `STOPPED` with exit codes 0 and SCM did not restart it within 42 seconds. The process dies before it connects to the service control manager, so the recovery actions of `sc failure` did not apply in this case. A failure after the host started (for example a failed migration) was not checked.
- The MSI (E12) reuses the data root code with RedirectionGuard and refuses to run without it.
- Windows client packages added: `Microsoft.EntityFrameworkCore.Sqlite`, `EFCore.NamingConventions`, `Microsoft.EntityFrameworkCore.Design`, `System.Security.Cryptography.ProtectedData` ([ADR-0011](0011-license-agpl.md)).
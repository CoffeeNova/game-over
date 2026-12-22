# ADR-0026: Client update with health check and automatic rollback

Status: Proposed

## Context

The Windows client updates itself through a signed manifest and a silent MSI install run by the updater ([overview](../overview.md) section 8.6). A bad release must not leave a child's PC without enforcement or leave a parent without a working client. The client has no other way to recover: the PC may be offline, and the parent should not have to reinstall by hand. The service also keeps a local SQLite database that a newer client version may change.

## Decision

- Before installing a new MSI, the updater keeps the MSI of the currently installed version (already verified at its own install) and copies the local SQLite database. One previous version is kept, in a folder under the data root `%ProgramFiles%\GameOver\data\` ([ADR-0030](0030-windows-client-local-storage.md)) with the same ACL as the database (SYSTEM and Administrators only). The kept MSI stays until the next update replaces it, so a rollback stays possible after the health check window. The database copy is deleted once the health check passes: it goes stale quickly, and restoring it later would discard newer usage data.
- After the install, the updater waits for a health check: the new service starts and completes one successful sync with the server within 10 minutes. If the server is unreachable, a started service that enforces the last known policy and reports itself healthy through its local status counts as healthy, so an outage never causes a rollback.
- If the health check fails, the updater reinstalls the kept MSI. Before it does, it verifies the hash and the signer again against the trusted signer list of the version being restored. The rollback is local and never driven by a manifest, so the rule that a manifest with a lower version is refused stays unchanged.
- After a rollback the client remembers the failed version and does not retry it. It tries again only when the manifest offers a newer version, and reports a `ClientUpdateRolledBack` event with both versions to the server.
- Local database schema changes are backward compatible with the previous release (expand/contract, as [ADR-0002](0002-postgresql.md) does for PostgreSQL). After a rollback the previous version opens the same database and no data is lost. The copy made before the install is a fallback, restored only when the previous version cannot open the database.
- A rollback target below the manifest's minimum supported version is not used. The client then stays on the failed version and reports the event; the parent sees the device as needing attention.

## Alternatives

- Versioned side-by-side folders with a launcher, as Edge does: switches versions instantly and avoids locked files, but needs our own installation scheme beside the MSI, a protected pointer to the active version, and a different IPC path check. Too much for the MVP; it can be revisited if the short window without enforcement during an update turns out to matter.
- No rollback, fix forward with a new release: leaves the client broken until the next release is built, signed, and downloaded, and fails entirely when the broken release cannot start the updater poll.
- Rollback on manifest command from the server: lets a compromised server push old code, which the rollback protection exists to prevent.

## Consequences

- The previous MSI and a database copy use extra disk space on every PC; one version only.
- During an update and a rollback the service is stopped for a few minutes, so enforcement and the backstop in [overview](../overview.md) section 8.4 do not run then. The window is accepted for the MVP.
- Every local schema migration needs a backward-compatibility review, which adds work to each story that changes the local database.
- The 10-minute health check window is an unmeasured starting value (a sync runs at startup and every 5 minutes, [ADR-0010](0010-offline-first-sync.md)); the update test from N-1 to N sets it from measured time to first sync. The number of kept versions and the handling of the minimum supported version are starting values too; change them with a new or updated ADR if production data shows a problem.

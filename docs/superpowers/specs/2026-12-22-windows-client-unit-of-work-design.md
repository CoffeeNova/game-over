# Repository and unit of work in the Windows client: design

Story: E06-F05-S01, PR 54. Replaces the parts of `2026-12-21-protected-local-storage-design.md` about `IDbContextFactory` and `IDeviceCredentialRecords`.

## Intent

`DeviceCredentialRecords` creates its own `DbContext` and saves by itself, so the credential cannot be stored in one transaction with the pairing state, although ADR-0030 gives that as a reason to keep it in SQLite. The owner wants the server's data access pattern in the client now, because changing it later costs more.

## Goals

- One operation (one DI scope) has one `LocalDbContext` and one commit.
- `Application` works with aggregates through `IRepository<T>` and commits through `IUnitOfWork`. It does not see EF Core.
- Names and roles match the server, so both sides read the same way (ADR-0014).

## Non-goals

- No project shared with the server and no reference to server building blocks (ADR-0014, owner decision of 2026-12-18).
- No Ardalis specifications, `IReadRepository<T>`, domain events, or pipeline behaviors. The first story that needs one adds it.
- No change to DPAPI, the data root, or the public behavior of `Load`.

## Approaches

| Approach | Trade-off | Outcome |
|---|---|---|
| 1. Base only: aggregate, minimal `IRepository<T>`, `IUnitOfWork`, scoped context | No unused code. Queries and automatic commit are added later; explicit `SaveChanges` calls in commands go away if automatic commit comes | Chosen by the owner |
| 2. Full copy of the server's set | Same interfaces from the first day, but a new dependency and code that only tests call | Rejected |
| 3. Narrow ports over `IDbContextFactory` (current code) | Least code, but each port commits alone | Rejected |

## Design

### Domain (`GameOver.Windows.Domain`)

- `Entity`: `Guid Id`, created in code with `Guid.CreateVersion7()`.
- `AggregateRoot : Entity`: marker for types a repository accepts, without domain events.
- `Credentials/StoredDeviceCredential : AggregateRoot`: `ProtectedKey`, `WrittenAt`, a fixed `SingleId`, and `Replace(protectedKey, writtenAt)`. The fixed ID plus the primary key keep the table at one row. It holds only the encrypted key, never the plain one.

### Application (`GameOver.Windows.Application`)

- `Data/IRepository<T> where T : AggregateRoot`: `GetById` and `Add`. Repositories never save.
- `Data/IUnitOfWork`: `SaveChanges`. Not keyed: the client is one area with one database.
- `DeviceCredentials.Save` encrypts the key, then adds the aggregate or replaces its key. It does not commit: the caller calls `IUnitOfWork.SaveChanges` once, after all changes of the operation. The comment on `IDeviceCredentials.Save` says so.
- `IDeviceCredentials` becomes scoped. `IDeviceCredentialRecords` is removed.

### Infrastructure (`GameOver.Windows.Infrastructure`)

- `AddDbContext<LocalDbContext>` (scoped) replaces `AddDbContextFactory`.
- `EfRepository<T>` and `UnitOfWork` are internal and scoped. `GetById` uses `FindAsync`, so a second `Save` in the same operation finds the aggregate that is added but not committed yet.
- `StoredDeviceCredential` maps to table `device_credentials` in an entity configuration.
- `LocalDatabaseMigration` is a singleton hosted service, so it creates a scope for its context.
- `DeviceCredentialRecords` and `DeviceCredentialRecord` are removed.
- The `Initial` migration is generated again (the key becomes a GUID). Nothing was released. A development PC with the old database needs `uninstall --purge`.

### Usage rule

A singleton or hosted service creates one scope per operation and never keeps a repository, unit of work, or context. After a failed `SaveChanges` the scope is thrown away, never reused.

## Tests

Unit:

- `Save` adds the aggregate when none is stored, replaces the key when one is stored, and stores only protected bytes.
- `Load` keeps its existing cases.

Integration (real SQLite file):

- Without `SaveChanges` nothing is stored.
- `Save` twice in one scope, and in two scopes, leaves one row with the last key.
- A commit that fails on one change stores none of the changes of that operation. A second table does not exist yet, so the test uses a test-only context with two aggregates and the real `EfRepository` and `UnitOfWork` logic, or a trigger in the test database that rejects the write.
- A new provider on the same file reads the stored key.
- The host builds with scope validation on and resolves `IDeviceCredentials` in a scope.

## Documentation

- ADR-0030: decision 4 (scoped context, repository, unit of work), decision 5 (aggregate, caller commits), and the alternatives above.
- ADR-0014, Windows client: the client has its own `Entity`, `AggregateRoot`, `IRepository<T>`, and `IUnitOfWork`, and what is left out until needed.
- `.agents/rules/windows-client.md`: data access and the usage rule.

## Left to the builder

- Exact member names, test helper changes, and which of the two failed-commit tests is simpler.

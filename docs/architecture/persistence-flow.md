# How a command saves to the database

This guide follows one request, `PUT /api/v1/devices/me/client`, from the endpoint to the SQL `UPDATE`. Most commands take the same path.

**In short:** handlers usually do not save. They change tracked entities, and `TransactionBehavior` calls `SaveChanges` after the handler returns a successful result.

## Flow

```
PUT /api/v1/devices/me/client
|
v
DeviceEndpoints.Report
|  mediator.Send(ReportClientCommand)
v
LoggingBehavior                                  (outer pipeline layer)
v
TransactionBehavior
|
|  (1) await next()  ---------->  ReportClientHandler.Handle
|                                 |
|                                 |- _devices.GetById(deviceId)
|                                 |     ==> SELECT ... WHERE id = @id
|                                 |         AND family_id IN (caller's families)
|                                 |     the entity is now tracked by EF
|                                 |
|                                 |- device.ReportClient(osVersion, clientVersion)
|                                 |     validates and changes the object in memory
|                                 |
|                                 |- _versionWrites.MarkPairWritten(device)
|                                 |     OsVersion, ClientVersion: IsModified = true
|                                 |
|                                 '- return DeviceModel    <-- nothing is written yet
|
|  (2) is the result an IError? (ValidationError, NotFoundError)
|        yes --> return, SaveChanges is NOT called
|        no  --v
|
|  (3) unitOfWork.SaveChanges()
|        the unit of work is keyed by the command's assembly name
v
UnitOfWork<DevicesDbContext>.SaveChanges
|
|- a. collect domain events from tracked aggregates     (none here)
|- b. _outbox.Add(events)                               (nothing here)
|
|- c. context.SaveChangesAsync()
|      |
|      v  ModuleDbContext.SaveChangesAsync (override)
|      |- ValidateWrites(): DetectChanges + FamilyWriteGuard.Validate
|      '- base.SaveChangesAsync()
|           |- interceptor FamilyWriteGuard    foreign family -> exception
|           |- interceptor AuditInterceptor    UpdatedAt = now
|           '- ==> UPDATE devices.devices
|                  SET os_version, client_version, updated_at
|                  WHERE id = @id AND family_id = @original_family_id
|                  <-- the data reaches the database here
|
|- d. ClearDomainEvents()
|- e. CommitTransaction()          (no-op here: no explicit transaction)
'- f. publish domain events, then deliver outbox messages   (nothing here)
|
v
204 No Content
```

## Code map

| Step | File |
|---|---|
| Endpoint | [DeviceEndpoints.cs](../../src/server/modules/devices/GameOver.Devices.Api/Devices/DeviceEndpoints.cs) |
| Pipeline registration | [HostBootstrap.cs](../../src/server/host/GameOver.Host/Bootstrap/HostBootstrap.cs) |
| Where `SaveChanges` is called | [TransactionBehavior.cs](../../src/server/building-blocks/GameOver.BuildingBlocks.Application/Behaviors/TransactionBehavior.cs) |
| Handler | [ReportClientHandler.cs](../../src/server/modules/devices/GameOver.Devices.Application/Devices/ReportClient/ReportClientHandler.cs) |
| Repository | [EfRepository.cs](../../src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Data/EfRepository.cs) |
| Forced column writes | [ClientVersionWrites.cs](../../src/server/modules/devices/GameOver.Devices.Infrastructure/Devices/ReportClient/ClientVersionWrites.cs) |
| Unit of work | [UnitOfWork.cs](../../src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Data/UnitOfWork.cs) |
| Family checks around the save | [ModuleDbContext.cs](../../src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Data/ModuleDbContext.cs), [FamilyWriteGuard.cs](../../src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Data/FamilyWriteGuard.cs) |
| Timestamps | [AuditInterceptor.cs](../../src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Data/AuditInterceptor.cs) |

## Things that are easy to miss

- **Repositories never save.** They read, `Add`, and `Remove`.
- **Only commands are saved.** `TransactionBehavior` applies to commands, not to queries.
- **`TransactionBehavior` does not open a transaction.** In this flow the single `UPDATE` is atomic on its own. `ModuleDbContext` opens a transaction only when it has to verify the stored family of an aggregate root in the database (changes to owned entities).
- **Why `MarkPairWritten`.** Without it, EF writes only the columns that changed. Forcing both versions keeps them a pair when two reports run at the same time. The `UPDATE` also runs, and moves `updated_at`, when the values did not change.
- **Concurrency.** `family_id` is a concurrency token. If no row matches `id` and `family_id`, EF throws `DbUpdateConcurrencyException`.

## Other ways to save

Not used by this endpoint:

- `IUnitOfWork.SaveChanges` called directly, for example by an integration event handler.
- [`IModuleCommits.Commit`](../../src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Data/ModuleCommits.cs) for code that handles a lost race itself. It calls the same unit of work, returns `ConflictError` for a concurrency conflict or a listed unique index, and clears the change tracker after any failure.

The rules behind this design are in [ADR-0014](decisions/0014-clean-architecture-modules.md) (layers and family isolation) and [ADR-0031](decisions/0031-transactional-outbox.md) (outbox and domain events).

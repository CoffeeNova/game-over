# Transactional outbox Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

Story: E01-F01-S09
Communication: comm/e01-f01-s09, file `communication.md`. The channel is local to this PC: run `.scratch/story-comm.sh` (git-ignored, in the story worktree) with the same arguments instead of `.agents/scripts/story-comm.sh`.

**Goal:** Integration events are stored with the change that caused them and delivered until every handler succeeds; `ChildProfileRemoved` uses it first.

**Architecture:** A module declares how a domain event maps to an integration event. `UnitOfWork` stores the mapped event in the module's `outbox_messages` table in the same transaction, delivers it after the commit, and an hourly cleanup job retries what is left. Each handler runs in its own DI scope as `SystemCaller` with only the event's family.

**Tech Stack:** .NET 11, EF Core with Npgsql, `System.Text.Json`, NUnit, Shouldly, Testcontainers. No new dependency.

**Spec:** `docs/superpowers/specs/2026-12-23-transactional-outbox-design.md`

## Global Constraints

- Run every `dotnet` command from `src/`. Before writing C#, read `.agents/rules/csharp.md`, `csharp-style.md`, `backend.md`, `tests.md`.
- Every class resolved from DI is registered and injected through an interface; building-block types are `internal` unless a module or a public constructor needs them.
- Logs carry handler type, event name, message ID, exception type, and stack frames without source files. Never the payload, an exception message, an inner exception, or the exception object.
- Retry only rows whose `occurred_at` is at least 5 minutes old. No attempt limit, no dropping of events.
- Do not change the architecture tests. No reflection, no database-generated keys, no hosted service.
- Migrations are additive.

## Review Focus

- A save fails and the caller saves the same context again: the change and its event are both stored and delivered (Task 3, `SaveChanges_StoresEvent_WhenSecondSaveSucceeds`).
- Two runs overlap and the row is already gone: the delivery is a success, not a failure (Task 3, `Deliver_ReturnsDelivered_WhenMessageIsGone`).
- One handler of a module fails after changing tracked entities: another handler of the same module does not save them (Task 2, `Dispatch_GivesEveryHandlerItsOwnScope_WhenSeveralAreRegistered`).
- `cleanup` is cancelled during a delivery: the attempt is not counted as a failure (Task 2, `Dispatch_Throws_WhenCancelled`).
- A parent of two families removes a child: the handler sees only the family of the event (Task 3, `SaveChanges_LimitsHandlerToFamilyOfEvent_WhenCallerHasTwoFamilies`).

---

### Task 1: Caller kind `SystemCaller`

**Files:**
- Modify: `src/server/building-blocks/GameOver.BuildingBlocks.Application/Callers/Caller.cs`
- Test: `src/tests/unit/GameOver.BuildingBlocks.UnitTests/Callers/CallerContextExtensionsTests.cs`, `src/tests/integration/GameOver.BuildingBlocks.IntegrationTests/FamilyWriteGuardTests.cs`

**Interfaces:**
- Produces: `public sealed record SystemCaller : Caller;` (namespace `GameOver.BuildingBlocks.Application.Callers`)

- [ ] **Step 1: Write failing tests**, each with a `SystemCaller` that has the family in its scope: `RequiredParentId_Throws_WhenCallerIsSystem` and `RequiredDeviceId_Throws_WhenCallerIsSystem` (`InvalidOperationException`); `IsMemberOf_ReturnsFalse_WhenCallerIsSystem`; in `FamilyWriteGuardTests`, `SaveChanges_Throws_WhenNewRootIsAddedBySystemCaller`, modeled on `SaveChanges_Throws_WhenNewRootIsAddedByDeviceCaller`.
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.BuildingBlocks.UnitTests/GameOver.BuildingBlocks.UnitTests.csproj`. Expected: build fails, `SystemCaller` is unknown.
- [ ] **Step 3: Add the record.** Nothing else changes: the guard and the extensions already accept only the kinds they name. Fix any `switch` over `Caller` that the compiler reports.
- [ ] **Step 4: Run** the unit project and `tests/integration/GameOver.BuildingBlocks.IntegrationTests`. Expected: PASS.
- [ ] **Step 5: Commit** `feat: Add system caller kind`.

### Task 2: Declaring and dispatching integration events

The old publisher keeps working until Task 4 removes it.

**Files:**
- Modify: `src/server/building-blocks/GameOver.BuildingBlocks.Contracts/IIntegrationEvent.cs`
- Create in `src/server/building-blocks/GameOver.BuildingBlocks.Application/Events/`: `IIntegrationEventDeclaration.cs`, `IntegrationEventDeclaration.cs`, `IIntegrationEventSubscription.cs`, `IntegrationEventSubscription.cs`
- Modify: `src/server/building-blocks/GameOver.BuildingBlocks.Application/Bootstrap/BuildingBlocksApplicationBootstrap.cs`
- Create in `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Events/`: `IIntegrationEventDispatcher.cs`, `IntegrationEventDispatcher.cs`, `DeliveryResult.cs`
- Modify: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Bootstrap/BuildingBlocksInfrastructureBootstrap.cs`
- Test: `src/tests/unit/GameOver.BuildingBlocks.UnitTests/Events/IntegrationEventDeclarationTests.cs`, `.../Events/IntegrationEventDispatcherTests.cs`

**Interfaces:**
- Consumes: `SystemCaller` (Task 1)
- Produces:

```csharp
// Contracts
public interface IIntegrationEvent { Guid FamilyId { get; } }

// Application
public interface IIntegrationEventDeclaration
{
    string Name { get; }
    Type DomainEventType { get; }
    Type EventType { get; }
    IIntegrationEvent Map(IDomainEvent domainEvent);
    string Serialize(IIntegrationEvent integrationEvent);
    IIntegrationEvent Deserialize(string payload);
}

public interface IIntegrationEventSubscription
{
    string HandlerName { get; }
    Task Handle(IServiceProvider scope, IIntegrationEvent integrationEvent, CancellationToken cancellationToken);
}

// in the extension(IServiceCollection services) block
public IServiceCollection AddIntegrationEvent<TDomainEvent, TEvent>(string name, Func<TDomainEvent, TEvent> map)
    where TDomainEvent : IDomainEvent
    where TEvent : IIntegrationEvent;

// Infrastructure
public enum DeliveryResult { Delivered, Failed }

internal interface IIntegrationEventDispatcher
{
    Task<DeliveryResult> Dispatch(string name, Guid familyId, string payload, CancellationToken cancellationToken);
}
```

- [ ] **Step 1: Write failing declaration tests:** `AddIntegrationEvent_Throws_WhenNameIsDeclaredTwice`, `AddIntegrationEvent_Throws_WhenDomainEventIsMappedTwice` (both `InvalidOperationException`, thrown by the registration call); `Deserialize_ReturnsEqualEvent_WhenPayloadWasSerialized`; `Serialize_WritesPropertyNames_WhenEventIsSerialized` (literal `{"FamilyId":"...","Content":"..."}`: property names are part of the stored contract); `Deserialize_Throws_WhenPayloadIsNull` (payload `null` gives `JsonException`); `Deserialize_Throws_WhenPropertyIsMissing` (`{"FamilyId":"..."}` for an event that also requires `Content` gives `JsonException`); `Deserialize_ReturnsEvent_WhenPayloadHasUnknownProperty`.
- [ ] **Step 2: Write failing dispatcher tests** (service provider with `AddCallerContext()`, `FakeLogger`; reuse the assertions of `IntegrationEventPublisherTests` for the log format):
  - `Dispatch_CallsEveryHandler_WhenHandlersAreRegistered`: `Delivered`.
  - `Dispatch_CallsRemainingHandlers_WhenOneHandlerThrows`: `Failed`, the second handler received the event, one error.
  - `Dispatch_CallsRemainingHandlers_WhenOneHandlerCannotBeCreated`: `Failed`, the other handler received the event.
  - `Dispatch_ReturnsDelivered_WhenNoHandlerIsRegistered`: no log record.
  - `Dispatch_ReturnsFailed_WhenEventNameIsUnknown` and `Dispatch_ReturnsFailed_WhenPayloadIsUnreadable`: one error, no handler called.
  - `Dispatch_GivesHandlerSystemCallerAndFamilyOfEvent_WhenCalled`: `ICallerContext.Caller` is `SystemCaller`, `FamilyIds` is exactly `[familyId]`.
  - `Dispatch_GivesEveryHandlerItsOwnScope_WhenSeveralAreRegistered`: two handlers record different `ICallerContext` instances.
  - `Dispatch_Throws_WhenCancelled`: a handler that observes a cancelled token gives `OperationCanceledException`, no error is logged.
  - In every failing case, neither the payload nor the exception message nor the inner message is in the log, and `Exception` of the record is `null`.
- [ ] **Step 3: Run** the unit project. Expected: build fails on the missing types.
- [ ] **Step 4: Implement.**
  - `AddIntegrationEvent` checks the declarations already in `services` (registered as singleton instances of `IIntegrationEventDeclaration`), then adds the new one.
  - `AddIntegrationEventHandler<TEvent, THandler>` keeps its current registration for the old publisher and also adds `AddKeyedScoped<IIntegrationEventHandler<TEvent>, THandler>(typeof(THandler))` and a keyed singleton `IIntegrationEventSubscription` with key `typeof(TEvent)`. The subscription resolves the handler from the given scope by its key, so a handler that cannot be created fails alone.
  - `IntegrationEventDispatcher` is a singleton with `IEnumerable<IIntegrationEventDeclaration>`, `IServiceProvider` (keyed subscriptions), `IServiceScopeFactory`, and a logger. It creates and initializes a scope per subscription. Its general `catch` has the filter `when (!cancellationToken.IsCancellationRequested)` and the `CA1031` pragma with a reason, as `IntegrationEventPublisher` has.
  - `System.Text.Json` with one shared options instance: `RespectRequiredConstructorParameters` and `RespectNullableAnnotations` are `true`, everything else is default. `Deserialize` throws `JsonException` for a `null` result. `ChildProfileRemoved` already has `FamilyId`; add it to test events that lack it.
- [ ] **Step 5: Run** the unit project and `dotnet build server.slnf`. Expected: PASS, no warnings.
- [ ] **Step 6: Commit** `feat: Declare and dispatch integration events per scope`.

### Task 3: Outbox table, storing, and delivery after the commit

**Files:**
- Create in `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Outbox/`: `OutboxMessage.cs`, `OutboxModelBuilderExtensions.cs`, `IOutboxStore.cs`, `OutboxStore.cs`, `IOutboxDelivery.cs`, `OutboxDelivery.cs`
- Modify: `.../Data/UnitOfWork.cs`, `.../Bootstrap/BuildingBlocksInfrastructureBootstrap.cs`
- Modify in `src/tests/integration/GameOver.BuildingBlocks.IntegrationTests/`: `DataTestBase.cs`, `TestModel/TestDbContext.cs`, `TestModel/TestItem.cs`
- Create there: `Outbox/OutboxTestBase.cs`, `Outbox/OutboxStoreTests.cs`, `Outbox/OutboxDeliveryTests.cs`, `TestModel/ItemArchived.cs` (event, recording handler, probe), `TestModel/NoOutboxDbContext.cs`

**Interfaces:**
- Consumes: Task 2
- Produces:

```csharp
internal sealed class OutboxMessage : Entity
{
    // Type, FamilyId, Payload, OccurredAt, FailedAttempts; private setters
    public static OutboxMessage Create(string type, Guid familyId, string payload, DateTimeOffset occurredAt);
}

public static class OutboxModelBuilderExtensions
{
    extension(ModelBuilder modelBuilder) { public ModelBuilder AddOutbox(); }
}

// Public because the public UnitOfWork takes them in its constructor.
public interface IOutboxStore<TContext> where TContext : DbContext
{
    // Adds rows to the context without saving. Returns the IDs of every message the context has not saved yet,
    // including those left by a failed save.
    IReadOnlyList<Guid> Add(IReadOnlyList<IDomainEvent> domainEvents);
}

public interface IOutboxDelivery<TContext> where TContext : DbContext
{
    Task<DeliveryResult> Deliver(Guid messageId, CancellationToken cancellationToken);
}
```

Mapping: table `outbox_messages`, `Id` with `ValueGeneratedNever()`, `Payload` with column type `jsonb`, all columns required.

- [ ] **Step 1: Prepare the test model.** `TestItem.Archive()` also raises `TestItemArchived(Guid Id, Guid FamilyId)`. `ItemArchived(Guid FamilyId, Guid ItemId) : IIntegrationEvent`. `TestDbContext` calls `AddOutbox()`; `DataTestBase` truncates `test.outbox_messages` too and gets `protected virtual void ConfigureServices(IServiceCollection services)`. `OutboxTestBase` overrides it to declare `"test.item-archived"` and register the recording handler, whose probe can be told to fail, and records the caller, the family IDs, and the `TestItem` IDs its scope can see. `NoOutboxDbContext` maps `TestItem` without `AddOutbox()`.
- [ ] **Step 2: Write failing store tests:**
  - `SaveChanges_StoresNeitherChangeNorEvent_WhenSaveFails`: archive an item that another scope deleted; expect `DbUpdateConcurrencyException` and an empty outbox.
  - `SaveChanges_StoresChangeAndEvent_WhenHandlerFails`: item archived, one row with `Type` `test.item-archived`, the family, `OccurredAt` equal to `Time.GetUtcNow()`, `FailedAttempts` 1.
  - `SaveChanges_StoresChangeAndEvent_WhenLockTransactionIsOpen`: the same after `AcquireTransactionLock`; and `Dispose_StoresNoEvent_WhenLockTransactionIsNotCommitted`.
  - `SaveChanges_Throws_WhenContextHasNoOutbox`: `InvalidOperationException` naming the context and the event name. No table is needed, because it throws before any command.
  - `SaveChanges_StoresNoEvent_WhenDomainEventIsNotDeclared`: `TestItemRenamed`.
  - `SaveChanges_StoresEvent_WhenSecondSaveSucceeds`: the first save fails through a `CommandProbe` or an equivalent one-time failure; the second save of the same scope stores the change, the handler receives the event once, and no row is left. Also `SaveChanges_AddsNoEvent_WhenOneMappingThrows`: with two mapped events of which the second mapping throws, no `OutboxMessage` is tracked and the aggregates keep their domain events.
- [ ] **Step 3: Write failing delivery tests:**
  - `SaveChanges_DeliversEventAndDeletesRow_WhenHandlerSucceeds`; the handler sees the committed change.
  - `SaveChanges_DeletesRow_WhenNoHandlerIsRegistered`.
  - `SaveChanges_DeliversEvent_WhenRequestIsCancelledAfterCommit`: use `Probe.CancelAfterFirst`, saving a new item (its domain event handler cancels) and an archived item together.
  - `SaveChanges_LimitsHandlerToFamilyOfEvent_WhenCallerHasTwoFamilies`: `SystemCaller`, only the event's family, items of the other family not visible.
  - `Deliver_IncrementsFailedAttempts_WhenHandlerFailsAgain`: 2 after the second attempt, row kept.
  - `Deliver_ReturnsDelivered_WhenMessageIsGone`: no handler called.
  - `Deliver_ReturnsFailed_WhenDatabaseIsUnavailable`: a provider whose data source points to a closed port; no exception, one error of the `OutboxDelivery` category (EF Core logs its own records), no connection string in it.
- [ ] **Step 4: Run** `dotnet test --project tests/integration/GameOver.BuildingBlocks.IntegrationTests/GameOver.BuildingBlocks.IntegrationTests.csproj`. Expected: build fails on the missing types.
- [ ] **Step 5: Implement.**
  - `OutboxStore<TContext>` (scoped) finds declarations by the domain event's runtime type, checks `context.Model.FindEntityType(typeof(OutboxMessage))` when there is something to store, maps all events, and only then adds the rows with the time of `TimeProvider`. It returns the IDs of all tracked `OutboxMessage` entries in state `Added`.
  - `UnitOfWork.SaveChanges`: collect domain events, `store.Add`, clear the events, save, commit an open transaction, dispatch domain events, deliver each ID with `CancellationToken.None`. The store runs before the events are cleared, so a mapping that throws loses nothing.
  - `OutboxDelivery<TContext>` (singleton) loads the row without tracking in a scope of its own, disposes that scope, dispatches, then in a new scope deletes the row with `ExecuteDelete` or increments `FailedAttempts` with `ExecuteUpdate`. No transaction or connection is held while handlers run. Its general `catch` has the same token filter as the dispatcher (`when (!cancellationToken.IsCancellationRequested)`, never by exception type), so with `CancellationToken.None` nothing reaches a committed request; it logs and returns `Failed`. A failed event logs one error with message ID, event name, and the new `FailedAttempts`.
  - Register both as open generics in `AddBuildingBlocksInfrastructure`.
- [ ] **Step 6: Run** the integration project and the unit project. Expected: PASS, including the unchanged `UnitOfWorkTests`.
- [ ] **Step 7: Commit** `feat: Store and deliver integration events through an outbox`.

### Task 4: Move `ChildProfileRemoved` to the outbox

**Files:**
- Modify: `src/server/modules/families/GameOver.Families.Application/Bootstrap/FamiliesApplicationBootstrap.cs`, `src/server/modules/families/GameOver.Families.Infrastructure/Data/FamiliesDbContext.cs`
- Create: migration `AddOutbox` in `src/server/modules/families/GameOver.Families.Infrastructure/Data/Migrations/`
- Delete: `.../Children/RemoveChild/ChildProfileRemovedHandler.cs`, `IIntegrationEventPublisher.cs`, `IntegrationEventPublisher.cs`, `IntegrationEventPublisherTests.cs`; the publisher registrations in both building-block bootstraps
- Test: `src/tests/unit/GameOver.Families.UnitTests/Children/ChildHandlerTests.cs`, `src/tests/integration/GameOver.Host.IntegrationTests/Devices/ChildRemovalTests.cs`; create `src/tests/integration/GameOver.Host.IntegrationTests/Families/StoredOutbox.cs`

**Interfaces:**
- Consumes: `AddIntegrationEvent`, `AddOutbox`
- Produces: `internal static class StoredOutbox` over direct SQL on `families.outbox_messages`: `Task Add(string connectionString, Guid familyId, Guid childId, DateTimeOffset occurredAt)`, `Task<int> Count(string connectionString, Guid familyId)`, `Task<int> FailedAttempts(string connectionString, Guid familyId)`, `Task MakeOlder(string connectionString, Guid familyId, TimeSpan age)`

- [ ] **Step 1: Write failing tests.** In `ChildHandlerTests`, replace the publisher test with `AddFamiliesApplication_DeclaresChildProfileRemoved_WhenRegistered`: the declaration has the name `families.child-profile-removed` (literal) and maps `ChildProfileRemovedDomainEvent` to `ChildProfileRemoved` with the same IDs. In `ChildRemovalTests.DeleteChild_UnmapsOnlyItsAccounts_WhenFamilyHasOtherMappings`, also assert `StoredOutbox.Count` is 0.
- [ ] **Step 2: Run** both projects. Expected: the new assertions fail (no declaration, no table).
- [ ] **Step 3: Implement** the declaration from the spec, call `modelBuilder.AddOutbox()`, delete the old publisher, and remove the unkeyed handler registration from `AddIntegrationEventHandler`.
- [ ] **Step 4: Generate the migration** with the settings from `docs/operations/local-development.md`: `dotnet ef migrations add AddOutbox --project server/modules/families/GameOver.Families.Infrastructure --startup-project server/host/GameOver.Host --context FamiliesDbContext --output-dir Data/Migrations`. Review: one new table `families.outbox_messages`, nothing else, no `ValueGeneratedOnAdd`.
- [ ] **Step 5: Run** `dotnet test --solution server.slnf`. Expected: PASS, including the event tests in `ChildEndpointsTests`.
- [ ] **Step 6: Commit** `feat: Deliver child removal through the outbox`.

### Task 5: Hourly retry

**Files:**
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Outbox/OutboxRetryJob.cs`
- Modify: `.../Bootstrap/BuildingBlocksInfrastructureBootstrap.cs`, `.../Jobs/ICleanupJob.cs` (its summary: also repeats failed deliveries), `src/server/host/GameOver.Host/Jobs/CleanupCommand.cs`, `src/server/host/GameOver.Host/Program.cs`
- Test: `src/tests/integration/GameOver.BuildingBlocks.IntegrationTests/Outbox/OutboxRetryJobTests.cs`, `src/tests/integration/GameOver.Host.IntegrationTests/Families/OutboxRetryTests.cs`, `src/tests/integration/GameOver.Host.IntegrationTests/Jobs/CleanupCommandTests.cs`

**Interfaces:**
- Consumes: `IOutboxDelivery<TContext>`, `StoredOutbox`, `CleanupJobs.Run`
- Produces: `internal sealed class OutboxRetryJob<TContext> : ICleanupJob` with `Name` `$"{schema}-outbox"`, registered by `AddModuleDbContext`; `RunCleanupJobs` returns `Task<int>`, the exit code

- [ ] **Step 1: Write failing job tests** (`OutboxTestBase`): `Run_DeliversEvent_WhenItIsFiveMinutesOld`; `Run_SkipsEvent_WhenItIsYounger` (4 minutes 59 seconds); `Run_DeliversOtherEventsAndThrows_WhenOneFails` (a row with an unknown type is older than a good one: the good one is delivered, the bad one stays with `FailedAttempts` 1, `InvalidOperationException`); `Run_DoesNothing_WhenContextHasNoOutbox`.
- [ ] **Step 2: Write failing host tests** in `OutboxRetryTests`, using a `ParentTokenTestHost` whose extra `ChildProfileRemoved` handler can be told to fail:
  - `DeleteChild_ReturnsNoContentAndKeepsEvent_WhenHandlerFails`: `204`, `FailedAttempts` 1; then, with the handler working and the row made 10 minutes older, `families-outbox` delivers and `Count` is 0.
  - `Run_UnmapsAccounts_WhenEventWasStoredButNotDelivered` (simulated crash): a mapped account and a row from `StoredOutbox.Add`, 10 minutes old; after the job the account is unmapped and the row is gone.
  - `Run_ChangesNothing_WhenEventIsDeliveredTwice`: add the same event again and run the job; the accounts equal the state after the first run.
  - `Run_LeavesOtherFamilyMapped_WhenItsAccountHasSameChildId`: accounts in two families mapped to one child ID; only the event's family changes.
  - The fixture shares one database, so every test that expects success leaves no failing row behind.
- [ ] **Step 3: Write failing command tests** in `CleanupCommandTests`: `Program_RunsRemainingJobsAndExitsNonZero_WhenOneJobFails` (drop table `devices.pairings` in a database of its own; exit code 1, output contains `Running cleanup devices-accounts`, so the job after the failed one ran); extend the success test with `Running cleanup families-outbox`. The process output also holds EF Core's own error, so check our record in a separate test: `RunCleanupJobs_LogsNoExceptionMessage_WhenJobThrows`, with a `GameOverFactory` whose extra `ICleanupJob` throws a private message, a fake logger, and only records of category `GameOver.Host.Jobs`; it returns 1.
- [ ] **Step 4: Run** both integration projects. Expected: the new tests fail.
- [ ] **Step 5: Implement.** The job returns when the model has no `OutboxMessage`, reads the eligible IDs ordered by `OccurredAt`, then `Id`, delivers each, and throws after the last one when any result is `Failed`. `RunCleanupJobs` catches per job, logs job name, exception type, and stack frames without source files, continues, and returns 1 when any job failed; `Program` returns that value. `ValidateStartupOptions` still fails the whole command.
- [ ] **Step 6: Run** both integration projects. Expected: PASS.
- [ ] **Step 7: Commit** `feat: Retry undelivered integration events hourly`.

### Task 6: Documentation and definition of done

**Files:**
- Create: `docs/architecture/decisions/0031-transactional-outbox.md` (take the next free number if 0031 is used on `origin/main`)
- Modify: `docs/architecture/decisions/README.md`, `0014-clean-architecture-modules.md`, `0022-scheduled-jobs-as-container-jobs.md`, `0001-modular-monolith.md`, `docs/architecture/overview.md`, `deployment.md`, `security-and-privacy.md`, `docs/operations/local-development.md`, `docs/backlog/epics/E01-platform.md`, `E04-devices.md`, `.agents/rules/backend.md`, `.agents/rules/tests.md`

- [ ] **Step 1: Write the ADR** from the spec: context, the owner decisions with reasons, the design, the rejected alternatives, consequences and known limits. Do not mention or link `docs/superpowers/`.
- [ ] **Step 2: Update the other documents** as the spec lists under Documentation. In `backend.md`, replace the publisher rule: declare with `AddIntegrationEvent` and a name that never changes, map the table with `AddOutbox()` plus a migration, handlers are idempotent, finish their work or throw, wait for advisory locks instead of skipping, never use in-memory queues, and run as `SystemCaller` in the family of the event; the payload shape is a contract like the name. In `tests.md`, add `StoredOutbox` and `OutboxTestBase`. Set the story to `Done` with notes on the decisions.
- [ ] **Step 3: Check** that `git grep -n "IIntegrationEventPublisher\|not durable" -- docs .agents src ":!docs/superpowers"` and `git grep -n "in-memory integration events\|in-memory events" -- docs/architecture` find nothing that describes current behavior.
- [ ] **Step 4: Run the definition of done:** `dotnet csharpier check .`, `dotnet build GameOver.slnx`, `dotnet test --solution server.slnf`, `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings, no failures, no findings, and no change in `src/server/host/openapi/gameover-api-v1.json`.
- [ ] **Step 5: Commit** `docs: Record the transactional outbox`.

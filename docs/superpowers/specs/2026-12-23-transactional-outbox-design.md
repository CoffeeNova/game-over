# Transactional outbox for integration events: design

Story: E01-F01-S09
Communication: comm/e01-f01-s09, file `communication.md`. The channel is local to this PC: run `.scratch/story-comm.sh` (git-ignored, in the story worktree) with the same arguments instead of `.agents/scripts/story-comm.sh`.

## Intent

When a module changes something other modules must react to, the reaction must happen even if a handler fails or the process dies right after the commit. Today a lost event leaves a device account mapped to a removed child, and with E06-F06-S01 it would leave a child's usage data in the database for good.

Goals: one reusable mechanism in the building blocks; a module only declares its event and its handlers. `ChildProfileRemoved` is the first user.

Non-goals: a message broker, exactly-once delivery, ordering guarantees between events, per-handler delivery state, repair of events lost before this story, events without a family.

Anti-goal: an undelivered event that nobody notices.

## Approaches

| Approach | Trade-off | Outcome |
|---|---|---|
| A. Own code, one outbox table in the schema of each publishing module | Uses the module's own transaction, keeps schema ownership, a module stays extractable. Each new publishing module needs a migration | Chosen by the owner |
| B. Own code, one shared table | One migration, but modules write into a shared schema, which breaks "each module owns one schema" | Rejected |
| C. A library such as Wolverine | Less own code, but a new dependency that is large for one event; its license and whether it can deliver from a container job (ADR-0022) were not checked | Rejected |

## Decisions

Owner decisions of 2026-12-23:

| # | Decision | Reason |
|---|---|---|
| 1 | Approach A, one common mechanism in `BuildingBlocks` | Reuse without breaking module boundaries |
| 2 | A failed event is retried by the hourly `cleanup` without a limit, is never dropped, and logs an error on each failure | The event may stand for child data that still has to be deleted; after a fix it is handled without manual work |
| 3 | A retry repeats the whole event for every handler; there is one row per event | Handlers are idempotent, and state per handler is not worth its cost now. Revisit when a handler cannot be repeated safely, for example one that sends email |
| 4 | The channel to the developer is local | The developer works on the same PC |

Design proposals shown to the owner with decision 3 and accepted: events are stored before the commit; the request waits for the first delivery as today, but a handler failure does not fail it; handlers run outside the request's scope with the family of the event only, as a new caller kind; `cleanup` takes only events older than 5 minutes; rows hold no names; a failing job no longer stops the jobs after it.

Designer's calls (the developer may question them): the declaration by lambda, one scope per handler, the names below, and removing `IIntegrationEventPublisher`.

## Design

### Declaring events

`GameOver.BuildingBlocks.Contracts.IIntegrationEvent` gets `Guid FamilyId { get; }`. Every integration event belongs to one family, and delivery needs it for the family scope.

A publishing module maps its domain event in its `Application` bootstrap:

```csharp
services.AddIntegrationEvent<ChildProfileRemovedDomainEvent, ChildProfileRemoved>(
    "families.child-profile-removed",
    removed => new ChildProfileRemoved(removed.FamilyId, removed.ChildId)
);
```

- The name is stored in the row, so it is a contract: it does not follow a renamed class, and it never changes while rows with it can exist. A duplicate name, or a second mapping of the same domain event type, throws at registration.
- The payload is a contract too. A new property is an optional constructor parameter; a removed, renamed, or retyped property needs a new event name. Payloads are read with `RespectRequiredConstructorParameters` and `RespectNullableAnnotations`, because by default a missing property silently becomes an empty value (an empty child ID finds no accounts, and the event would be deleted as handled).
- The mapping is a pure function. If it throws, the save fails and nothing is committed or added to the context.
- A handler finishes its work before it returns, or throws. It waits for an advisory lock, in a fixed key order, and never skips work because a lock is held: a normal return deletes the event. It never hands work to in-memory state such as the email queue, because `cleanup` runs without the hosted services that read it.
- `ChildProfileRemovedHandler`, `IIntegrationEventPublisher`, and `IntegrationEventPublisher` are removed: modules no longer publish by hand. `IDomainEventHandler<TEvent>` and its dispatch after commit do not change.
- Subscribers still register with `AddIntegrationEventHandler<TEvent, THandler>()` and implement `IIntegrationEventHandler<TEvent>`.

### Storing

Table `outbox_messages` in the module's schema (`families` now), mapped by a building-block extension that the module's `DbContext` calls in `OnModelCreating`:

| Column | Type | Content |
|---|---|---|
| `id` | `uuid`, key | `Guid.CreateVersion7()`, created in code |
| `type` | `text` | Declared event name |
| `family_id` | `uuid` | Family of the event. No foreign key |
| `payload` | `jsonb` | The event record as JSON |
| `occurred_at` | `timestamptz` | From `TimeProvider` |
| `failed_attempts` | `integer` | Failed deliveries so far |

`UnitOfWork<TContext>` adds one row per mapped domain event before `SaveChangesAsync`, so the row and the change commit together, also when a command opened its own transaction. If a module maps an event but its context has no outbox table, the save throws. When a save fails and the same context is saved again, the rows of the first attempt are stored and delivered with the second.

The outbox row is technical data, not an `IFamilyOwned` entity: the job must read it without a caller, and no request reads it.

### Delivering

One delivery service per publishing context, used by the unit of work and by the job. For one stored event it:

1. Finds the declaration by `type` and deserializes the payload. An unknown type or an unreadable payload is a failed delivery.
2. Runs every subscriber, each in a new DI scope. The scope's caller context is initialized with `SystemCaller` and exactly the event's `FamilyId`. A separate scope means that changes a failed handler left in its `DbContext` cannot be saved by the next handler.
3. After a failure of one handler, still runs the others.
4. Deletes the row when all handlers succeeded or there are none; otherwise increments `failed_attempts`.

After the commit the unit of work first dispatches domain events, then delivers the rows it stored, both without the request's cancellation token. Nothing thrown by delivery, including a failed delete of the row, reaches the request.

`SystemCaller` is a new case of `Caller` without data. It is not a parent or a device, so `FamilyWriteGuard` does not let it create a family, and every check for a parent or device refuses it. Only the delivery service initializes a scope with it; an architecture test is not needed for that now.

### Retrying

`<schema>-outbox` (`families-outbox`) is an `ICleanupJob` run by the hourly `cleanup` command. It reads the IDs of all rows with `occurred_at` at least 5 minutes in the past, oldest first, and delivers each once. If any delivery failed, the job throws after the last one. `AddModuleDbContext` registers the job for every module, and it does nothing when the context maps no outbox table, so a publishing module cannot forget its retries.

No lock: the 5 minutes keep the job away from a delivery in progress, and a rare double delivery (two overlapping runs, or a request that takes longer) is harmless because handlers are idempotent and deleting a missing row does nothing.

`CleanupCommand` runs every job even when one fails, logs the failed one by name, and then ends with a non-zero exit code, so the failure is visible in the job's execution history.

### Logging

The rules here cover the records of our own code. EF Core logs its own error for a failed command, which stays out of scope (owner decision in E01-F01-S06). One error per failed handler, and one for a failed event with message ID, event name, and `failed_attempts`. Handler failures keep the current format: handler type, event type, exception type, stack frames without source files. Never the payload, exception messages, inner exceptions, or the exception object (ADR-0014, Events). `CleanupCommand` follows the same rule for a failed job.

## Acceptance criteria and tests

| Criterion | Test | Level |
|---|---|---|
| Stored in the same transaction | A save that fails in the database leaves neither the change nor a row; a save whose delivery fails leaves both | Integration (`BuildingBlocks`) |
| | The same inside a transaction opened with `AcquireTransactionLock` | Integration (`BuildingBlocks`) |
| | A mapped event in a context without the outbox table throws and commits nothing | Integration (`BuildingBlocks`) |
| Delivered right after commit | `DELETE` of a child unmaps its accounts and leaves no row (extends `ChildRemovalTests`) | Integration (`Host`) |
| | A cancelled request still delivers after the commit | Integration (`BuildingBlocks`) |
| Delivered again after a failure | Failing handler: the request returns `204`, the row stays with `failed_attempts` 1; when the handler works again, the job delivers and deletes the row | Integration (`Host`) |
| | Simulated crash: the child is gone and the row exists, but nothing was delivered; the job unmaps the accounts | Integration (`Host`) |
| | The job skips a row younger than 5 minutes; one failing event does not stop the next; the job throws after the pass | Integration (`BuildingBlocks`) |
| | `cleanup` runs the jobs after a failed one and exits non-zero | Integration (`Host`) |
| Handlers are idempotent | Delivering `ChildProfileRemoved` twice changes nothing the second time | Integration (`Host`) |
| Family scope without a request caller | The handler sees `SystemCaller` and only the event's family; rows of another family are not visible | Integration (`BuildingBlocks`) |
| | Cross-family: delivery through the job does not touch accounts of another family mapped to the same child ID | Integration (`Host`) |
| | `SystemCaller` cannot add an `IFamilyRoot` (`FamilyWriteGuardTests`) | Integration (`BuildingBlocks`) |
| | Parent and device checks refuse `SystemCaller` (`CallerContextExtensionsTests`) | Unit |
| Delivered events are deleted | Covered above, and with no registered handler | Integration (`BuildingBlocks`) |
| No personal data | Neither payload nor exception message reaches the logs, for a failing handler, a handler that cannot be created, and an unreadable payload | Unit |
| Declarations | A duplicate name and a second mapping of a domain event throw | Unit |
| Stored events survive a release | A payload with a missing property is a failed delivery, not an event with empty values | Unit |
| Dispatch | The remaining handlers run after one fails; an unknown type is a failure | Unit |

## Documentation

- New ADR "Transactional outbox for integration events" (next free number, 0031 today) and its line in the ADR index. Approved by the owner through the story and the decisions above.
- ADR-0014: Events links to the new ADR and describes storing before the commit; the building-block table, Consistency across modules, and the caller kinds follow. Its rule on `ExecuteUpdate` and `ExecuteDelete` allows them for the outbox rows during delivery, and the family scope exception for building blocks names `IIntegrationEvent.FamilyId`. The new ADR records why delivery and `CleanupCommand` catch every exception.
- ADR-0022: `ICleanupJob` also covers repeated delivery; a failed job does not stop the others. The rule "a job uses a try-lock and never waits" gets an exception for integration event handlers run by the outbox job: they wait for the lock as the request path does, and hold it only for their own short transaction.
- `backend.md`: how to declare an event, idempotent handlers, `SystemCaller`, delivery is durable. `tests.md` when a reusable helper is added.
- `overview.md`, `deployment.md`, `local-development.md`: what `cleanup` runs now. `deployment.md` still says no job is registered; correct that sentence. The release flow names the `cleanup` image (see Rollout), and the `cleanup` role needs the data rights of the API in every publishing and subscribing schema, not only the right to delete.
- `0001-modular-monolith.md`, `overview.md`, and `deployment.md` stage 3: integration events are stored in an outbox and delivered in-process, no longer only in memory.
- `security-and-privacy.md`: the outbox holds the family and child IDs until delivery, and no names.
- Backlog: status and notes of this story; the "known limit" note of E04-F02-S01 and its note that `CleanupCommand` does not catch; the `cleanup` role and image in the E01-F05 notes and the E01-F06 row.

No new dependency, no new kind of child data (IDs that are already stored), no hosting cost beyond the existing `cleanup` job, no API change.

## Rollout

The migration only adds a table, so the previous release keeps working. An event published by the previous release during a deployment can still be lost, as today. After a rollback to a release without the outbox, stored rows wait until a release with it runs again.

An image delivers an event only to the handlers it contains, and deletes the row when they succeed. So `cleanup` must never run an older image than `api`: a release updates `cleanup` before `api`, and a rollback updates it after `api`. The remaining limit: while a release without a certain handler runs, during a deployment or after a rollback, that handler misses the events delivered in that time. A story that adds a subscriber to an existing event decides whether it needs a one-time repair.

## Known limits

- After a failure, the next attempt can take a little over an hour.
- In `dev`, retries need the scheduled `cleanup` job, which E01-F05 creates.
- Events are not ordered. A later event of a family may be handled before an earlier one that failed.

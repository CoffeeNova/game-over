# ADR-0031: Transactional outbox for integration events

Status: Accepted

Owner decisions of 2026-12-23. Written during E01-F01-S09.

## Context

- Modules react to each other's changes through integration events ([ADR-0014](0014-clean-architecture-modules.md#events)). Until now the event existed only in memory after the commit, so a failing handler or a process that died right after the commit lost it.
- A lost `ChildProfileRemoved` leaves a device account mapped to a child that no longer exists. Once other modules store data about a child, a lost event would leave that data in the database for good.
- The worst outcome is an undelivered event that nobody notices.
- The `api` app may scale to zero, so repeated delivery cannot rely on the API process ([ADR-0022](0022-scheduled-jobs-as-container-jobs.md)).

## Decision

Integration events are stored in the transaction of the change that caused them, delivered in-process right after the commit, and delivered again by the hourly `cleanup` command until every handler succeeds.

Owner decisions:

| Decision | Reason |
|---|---|
| Own code in the building blocks, one outbox table in the schema of each publishing module | Uses the module's own transaction and keeps schema ownership, so a module stays extractable |
| A failed event is retried without a limit, never dropped, and logs an error on each failure | It may stand for child data that still has to be deleted; after a fix it is handled without manual work |
| One row per event; a retry repeats the event for every handler | Handlers are idempotent, and state per handler is not worth its cost now. Revisit when a handler cannot be repeated safely, for example one that sends email |

### Declaring

- Every integration event has a `FamilyId`. A publishing module maps its domain event in its `Application` bootstrap with `AddIntegrationEvent<TDomainEvent, TEvent>(name, map)` and maps the table with `AddOutbox()` in its `DbContext`. Modules never publish by hand.
- The name is stored in the row, so it is a contract: it does not follow a renamed class and does not change while rows with it can exist. A duplicate name or a second mapping of a domain event throws at registration.
- The payload is a contract too. A new property is an optional constructor parameter; a removed, renamed, or retyped property needs a new event name. A missing or null required property is a failed delivery, not an empty value: an empty child ID would match nothing, and the event would be deleted as handled.
- The mapping is a pure function. If it throws, nothing is committed.

### Storing

- `UnitOfWork` adds one row per mapped domain event to `outbox_messages` before it saves, so the row and the change commit together, also inside a transaction the command opened. A mapped event in a context without the table fails the save.
- When a save fails, the rows leave the context and the aggregates keep their events, so a later save stores an event only if it still tracks the aggregate that raised it. A handler that discards the failed change must detach the aggregate or clear the change tracker, not reload it, because a reloaded instance keeps its events.
- The row is technical data and not `IFamilyOwned`: the job reads it without a caller, and no request reads it.

### Delivering

- Each handler runs in its own DI scope, so changes that a failed handler left in its `DbContext` cannot be saved by the next one. The caller of that scope is `SystemCaller` with exactly the family of the event. `SystemCaller` is neither a parent nor a device: it cannot create a family, and checks for a parent or a device refuse it. Only the dispatcher of integration events uses it.
- After a failure the remaining handlers still run. The row is deleted when all handlers succeeded or there are none; otherwise `failed_attempts` grows.
- A handler is registered with `AddIntegrationEventHandler`. One registered any other way would be skipped and the event deleted, so a host test refuses it.
- A handler finishes its work before it returns, or throws, because a normal return deletes the event. It waits for advisory locks, in a fixed key order, and never skips work because a lock is held. It never hands work to in-memory state such as the email queue: `cleanup` runs without the hosted services that read it.
- Delivery after the commit ignores the cancellation of the request, and its failures never reach the request.

### Retrying

- `AddModuleDbContext` registers the job `<schema>-outbox` for every module, so a publishing module cannot forget it. It delivers each event that is at least 5 minutes old once per run, oldest first, and reports the number of failed deliveries at the end, so the run ends as failed.
- There is no lock. The 5 minutes keep the job away from a delivery in progress, and a rare double delivery is harmless because handlers are idempotent.
- `cleanup` runs every job even when one fails and then exits with a non-zero code, so the failure shows in the job's execution history.

### Catching every exception

The dispatcher, the delivery, and `CleanupCommand` catch `Exception`, against the general rule in [csharp-style.md](../../../.agents/rules/csharp-style.md). The change is already committed, one failing handler or job must not stop the others, and nothing is lost: the row stays stored or the exit code reports the failure. A cancelled run is not a failure and is not caught.

Their log records carry handler type, event type or name, message ID, exception type, and stack frames without source files. They never carry the payload, an exception message, an inner exception, or the exception object. EF Core's own error records are out of scope.

## Alternatives

- One shared outbox table: one migration instead of one per module, but modules would write into a shared schema, which breaks "each module owns one schema".
- A library such as Wolverine: less own code, but a large new dependency for one event. Its license and whether it can deliver from a container job were not checked.
- A message broker: a new service to run and pay for, with no need while all modules run in one process.

## Consequences

- Each new publishing module needs a migration for its table.
- `cleanup` is no longer only about deleting. Its database role needs the data rights of the API in every publishing and subscribing schema.
- An image delivers an event only to the handlers it contains and then deletes the row. `cleanup` must therefore never run an older image than `api`: a release updates `cleanup` before `api`, a rollback after it.
- While a release without a certain handler runs, that handler misses the events delivered in that time. A story that adds a subscriber to an existing event decides whether it needs a one-time repair.
- After a rollback to a release without the outbox, stored rows wait until a release with it runs again.
- When a module is extracted, a broker adapter replaces the in-process delivery; storing stays the same.

Known limits:

- Delivery is at least once and not ordered: a later event of a family may be handled before an earlier one that failed.
- After a failure the next attempt can take a little over an hour.
- Events lost before this decision are not repaired.

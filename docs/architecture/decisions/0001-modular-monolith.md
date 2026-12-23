# ADR-0001: Modular monolith in one container

Status: Accepted

## Context

One developer with AI agents, a 1 GiB VM, a $15/month budget, and a requirement to scale later. Each separate .NET process costs roughly 100-200 MB of memory (estimate). Separate services would also need a message broker to push events from the REST side to the realtime side.

## Decision

One ASP.NET Core process in one container, internally split into modules (Identity, Families, Devices, Policies, Usage, Security, Notifications, Realtime). Modules own their tables (one PostgreSQL schema each), expose interfaces, and communicate in-process through interfaces and integration events, which are stored in an outbox until delivered ([ADR-0031](0031-transactional-outbox.md)). The internal structure of a module (Clean Architecture layers, vertical slices, Mediator) is defined in [ADR-0014](0014-clean-architecture-modules.md).

## Alternatives

- Microservices per module: too much memory and operational overhead for the budget and team size.
- Unstructured monolith: cheapest now, expensive to split later.

## Consequences

- One deployable, one set of logs, shared authentication.
- Module boundaries must be enforced (architecture tests that forbid cross-module references to internals and tables).
- Splitting a module later requires replacing the in-process delivery of integration events with a broker adapter.

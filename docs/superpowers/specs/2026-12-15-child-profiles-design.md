# E03-F02-S01 Child profiles: design

Story: `docs/backlog/epics/E03-family.md`, E03-F02-S01. Owner decisions in chat on 2026-12-15.

## Intent

Parents of a family add the children they control, rename them, give them an avatar, and remove them. Every later per-child feature (account mapping E04-F02, policies E05, usage E06-F06, panel E09-F07) references a child profile by ID. Removing a child must eventually remove what other modules hold about it; this story provides the signal, the subscribers come with their modules.

## Goals

- Owners and Admins (every family member) add, read, rename or change the avatar of, and remove child profiles of their own family.
- Fields: display name (trimmed, 1 to 40 characters) and an optional avatar key.
- `GET /api/v1/families/{familyId}` lists the family's children with ID, display name, and avatar.
- Removing a child publishes the integration event `ChildProfileRemoved`; a minimal in-process integration event mechanism is added for it.
- Cross-family tests for every endpoint.

## Non-goals

- Unmapping device accounts and deleting usage data: there are no device accounts or usage rows yet. E04-F02-S01 and E06-F06-S01 subscribe to `ChildProfileRemoved` and carry those acceptance criteria and tests (owner decision, option 1).
- A built-in avatar set on the server (owner decision): clients define the set and draw the images; the server stores a key.
- New roles: roles stay Owner and Admin, children have no accounts (owner decision). No Owner-versus-Admin distinction on these endpoints.
- Durable event delivery (outbox, Wolverine durable local queues): decided later in its own ADR, see Approaches.
- A limit on the number of children and unique display names within a family.

## Anti-goals

- The avatar field becoming free text that can hold personal data (a name, a birth year).
- A child of one family readable or writable by a member or device of another family, including by mixing a foreign `familyId` with an own `childId` or the other way round.
- An integration event mechanism that lets a failing subscriber fail the already committed request.
- Logging a child's display name or avatar key.

## Constraints

- ADR-0014: Domain without EF; `Api` references only own `Application`; `Contracts` references only `BuildingBlocks.Contracts` and `Shared.Contracts`, no packages; family isolation through the query filter, `FamilyWriteGuard`, and the `FamilyId` concurrency token.
- `backend.md`: endpoints under `/api/v1` with a policy, additive API changes, OpenAPI document and Bruno updated, expand/contract migrations, no personal data in logs, `CrossFamily` tests.
- Security and privacy section 7: a child profile holds display name and avatar only.

## Approaches (decided with the owner)

Storage:
- **Chosen: separate aggregate `ChildProfile`** in the Families module, table `families.child_profiles`. Changes touch one row; other modules reference the child by ID.
- Rejected: child entity inside the `Family` aggregate. Every change loads and saves the whole family; family-wide invariants that would justify it (limit, unique names) are not needed.

Avatar:
- **Chosen: optional key, format checked, set not fixed** (owner decision). `null` means no avatar.
- Rejected: built-in set on the server (owner: the panel draws them, the server should not know the set).

Removal side effects:
- **Chosen: integration event `ChildProfileRemoved`** in `Families.Contracts`, tested for publication here; reactions move to E04-F02-S01 and E06-F06-S01.
- Rejected: dropping the criterion from this story without an event.

Integration event delivery:
- **Chosen: own minimal mechanism** in building blocks, modeled on the domain event dispatch: `IIntegrationEventPublisher`, `IIntegrationEventHandler<TEvent>`, `services.AddIntegrationEventHandler<TEvent, THandler>()`. Synchronous, in process, after commit, failures logged. Modules depend only on these interfaces, so a durable implementation can replace it later.
- Layering (confirmed with the owner): `Contracts` hold only data (the `IIntegrationEvent` marker, event records); ports in `BuildingBlocks.Application`; the implementation in `BuildingBlocks.Infrastructure`. A third-party library may later replace the implementation behind the same ports, together with durable delivery and its own ADR.
- Rejected: Mediator notifications (`Contracts` may not reference `Mediator.Abstractions`; the source generator does not support open generic messages, so a wrapper in Infrastructure is not possible; handlers registered by tests are invisible to the source generator; the default publisher most likely rethrows subscriber exceptions, a hypothesis not verified). MassTransit v9 (commercial license, ADR-0011) and v8 (support ends 2026-12-31, [massient.com](https://massient.com/)). SlimMessageBus memory provider (same non-durable guarantee, one more dependency). Wolverine (MIT, durable local queues, but a framework that overlaps Mediator and needs its own tables and background agents; candidate for the later durability ADR).

## Design

### Domain (`GameOver.Families.Domain/Children/`)

- `ChildProfile : AggregateRoot, IFamilyOwned, IAuditable`: `FamilyId`, `DisplayName`, `Avatar` (`string?`), `CreatedAt`, `UpdatedAt`.
- `ChildProfile.Create(familyId, displayName, avatar)` returns `union ChildProfileCreateResult(ChildProfile, ValidationError)`.
- `Update(displayName, avatar)` replaces both fields and returns a union of a success value and `ValidationError` (ADR-0013); on failure nothing changes.
- `MarkRemoved()` records the domain event `ChildProfileRemovedDomainEvent(FamilyId, ChildId)` (not `IFamilyOwned`: the architecture test skips domain events that do not derive from `Entity`, ADR-0014 Enforcement); the command handler calls it, then removes the aggregate through the repository. The unit of work collects events from tracked aggregates, including deleted ones (the builder verifies this and adjusts if not).
- Validation: display name trimmed, 1 to 40 characters (`DisplayNameMaxLength = 40`). Avatar `null`, or 1 to 32 characters matching `\A[a-z0-9-]+\z` (`AvatarMaxLength = 32`).

### Building blocks: integration events

- `GameOver.BuildingBlocks.Contracts.IIntegrationEvent` (exists, unchanged).
- `GameOver.BuildingBlocks.Application/Events`: `IIntegrationEventHandler<in TEvent> where TEvent : IIntegrationEvent` (`Task Handle(TEvent, CancellationToken)`), `IIntegrationEventPublisher` (`Task Publish<TEvent>(TEvent, CancellationToken) where TEvent : IIntegrationEvent`), `services.AddIntegrationEventHandler<TEvent, THandler>()` (scoped).
- Implementation `IntegrationEventPublisher` in `GameOver.BuildingBlocks.Infrastructure` (ADR-0014 lists integration event dispatch there), registered by the building block bootstrap. Generic `Publish<TEvent>` resolves `IEnumerable<IIntegrationEventHandler<TEvent>>` in the current scope, so no invoker or reflection is needed. Failure semantics are the same as for domain events (ADR-0014 Events): a handler that throws is logged (event type and handler type only) and does not stop the others; if the handlers cannot be created (resolving the enumerable throws, a DI misconfiguration), the failure is logged with the event type and that event's handlers are skipped. Neither fails the request. Zero handlers is a no-op.
- Publishing happens only after commit: modules publish from a domain event handler, which `DomainEventDispatcher` runs after `SaveChanges`. A subscriber that writes calls its own module's `IUnitOfWork.SaveChanges` (ADR-0014 Data).

### Families Contracts

- `GameOver.Families.Contracts/Children/ChildProfileRemoved(Guid FamilyId, Guid ChildId) : IIntegrationEvent`.

### Application (`GameOver.Families.Application/Children/`)

- `AddChild/`: `AddChildCommand(FamilyId, DisplayName, Avatar)`; family must be visible through the filtered `IReadRepository<Family>`, else `NotFoundError`; then `ChildProfile.Create`, `IRepository<ChildProfile>.Add`. Result `union AddChildResult(ChildProfileModel, ValidationError, NotFoundError)`.
- `GetChild/`: `GetChildQuery(FamilyId, ChildId)`; `NotFoundError` when the filtered lookup finds nothing or the child's `FamilyId` differs from the route.
- `UpdateChild/`: `UpdateChildCommand(FamilyId, ChildId, DisplayName, Avatar)`; same lookup rule; result `(ChildProfileModel, ValidationError, NotFoundError)`.
- `RemoveChild/`: `RemoveChildCommand(FamilyId, ChildId)`; same lookup rule; `MarkRemoved`, `Remove`; result `union RemoveChildResult(Removed, NotFoundError)` (success type name builder's call).
- `ChildProfileRemovedHandler : IDomainEventHandler<ChildProfileRemovedDomainEvent>` maps to `ChildProfileRemoved` and calls `IIntegrationEventPublisher.Publish`. Registered in `FamiliesApplicationBootstrap` with `AddDomainEventHandler`.
- Child lookups use the repositories' `GetById` plus the route family check; no ID specification. Projection spec `ChildProfilesOfFamily(familyId)` ordered by `CreatedAt`, then `Id` as a tie-breaker. `Guid.CreateVersion7()` in .NET does not keep order within one millisecond, so `Id` alone is not creation order; strict order for children created at the same instant is not promised.
- `GetFamily` adds children: `FamilyModel` gets `Children` (`IReadOnlyList<ChildProfileModel>`), read with `ChildProfilesOfFamily`. `ChildProfileModel(Id, DisplayName, Avatar)`.
- The family query filter limits every lookup; the explicit route check (`child.FamilyId == familyId`) keeps the URL honest when a parent belongs to several families later.

### Api (`GameOver.Families.Api/Children/ChildEndpoints.cs`)

All with `FamilyPolicies.ParentAccount`, tag `Children`:

| Method and route | Success | Errors |
|---|---|---|
| `POST /api/v1/families/{familyId:guid}/children` | `201` + `Location: /api/v1/families/{familyId}/children/{childId}` + `ChildProfileResponse` | `400`, `404` |
| `GET /api/v1/families/{familyId:guid}/children/{childId:guid}` | `200 ChildProfileResponse` | `404` |
| `PUT /api/v1/families/{familyId:guid}/children/{childId:guid}` | `200 ChildProfileResponse` | `400`, `404` |
| `DELETE /api/v1/families/{familyId:guid}/children/{childId:guid}` | `204` | `404` |

`401` without a parent token (device tokens included, as for the existing family endpoints), `403` without a parent account.

### Shared contracts (`GameOver.Shared.Contracts/Families`)

- `ChildProfileRequest(DisplayName, Avatar)` for `POST` and `PUT`: `[Required, StringLength(40)]` on the name, `[StringLength(32), RegularExpression("^[a-z0-9-]+$")]` on the avatar (domain repeats the checks after trimming).
- `ChildProfileResponse(Id, DisplayName, Avatar)`.
- `FamilyChildResponse` gets `string? Avatar` (additive).

### Data

- Migration `AddChildProfiles`: table `families.child_profiles` (`id`, `family_id`, `display_name` varchar(40), `avatar` varchar(32) null, `created_at`, `updated_at`), index on `family_id`, foreign key to `families.families` (same module). Configuration with `ValueGeneratedNever` on the key.
- Hard delete. Removing a family (E03-F07) is out of scope; the foreign key uses `Cascade` so that story's hard delete removes children too (builder's call if it prefers `Restrict` and leaves it to E03-F07).

### Logging

- Handlers log child and family IDs only. Log assertion test: no display name or avatar key in logs.

## Tests (acceptance first)

- Unit (`GameOver.Families.UnitTests`): `ChildProfile.Create` and `Update` (trim, 0, 1, 40, 41 characters, whitespace only; avatar `null`, valid, empty, 33 characters, upper case, space, trailing newline); `MarkRemoved` records the event; `ChildProfileRemovedHandler` publishes the mapped event.
- Unit (`GameOver.BuildingBlocks.UnitTests`): publisher calls every handler, continues after a throwing handler, logs and skips the event's handlers when they cannot be created, logs without event content, no-op without handlers.
- Host (`GameOver.Host.IntegrationTests/Families/ChildEndpointsTests`):
  - `PostChildren`: `201` with `Location` and body; avatar optional; `400` for invalid name and avatar; `404` for unknown family; `CrossFamily.AssertNotFoundForOtherFamilyParent` (no row created in the target family); `401` without token and with a device token.
  - `GetChild`: `200`; `404` for unknown child, for an own child under a foreign `familyId`, for a foreign child under the own `familyId`; `CrossFamily`.
  - `PutChild`: `200` and persisted; `400`; `404` cases as for `GetChild`; another family's parent gets `404` and the child is unchanged.
  - `DeleteChild`: `204`, child gone from `GET /families/{id}`; `ChildProfileRemoved` delivered to a test handler registered through `AddIntegrationEventHandler`; `404` cases as above; another family's parent gets `404`, child still exists, no event.
  - `GetFamily`: lists children with avatar; another family's children never appear.
  - Logs contain no display name or avatar key.
  - Endpoint authorization test passes.

## Documentation

- ADR-0014 update: integration event mechanism (interfaces, delivery semantics, loss on crash, replaceable later), and that Mediator is not used for integration events.
- `backend.md`: integration events through `IIntegrationEventPublisher` and `AddIntegrationEventHandler`, published only from domain event handlers.
- `security-and-privacy.md` section 7: child profile storage (`families.child_profiles`), avatar is a format-restricted key.
- Backlog: E03-F02-S01 acceptance criteria updated to the owner decisions (avatar key, event instead of unmapping and deletion) and status; E04-F02-S01 and E06-F06-S01 get the subscriber criteria, including a plan for a lost event (reconciliation job or outbox).
- OpenAPI document regenerated; Bruno requests for the four endpoints; E2E scenarios in `docs/operations/test-scenarios/e2e/server/families.md`; `.agents/rules/tests.md` if a reusable helper is added.

## Clarifications after the builder check (architect's calls)

- **Family response mapping.** `FamilyResponseMapper.ToResponse(model, children)` loses its separate `children` argument: children come from `FamilyModel.Children`. `CreateFamily` builds the model with an empty list (a new family has no children), so `POST /families` still answers `children: []`.
- **Events of deleted aggregates.** `UnitOfWork` collects events from `ChangeTracker.Entries<AggregateRoot>()`, which includes `Deleted` entries; the `DeleteChild` host test proves the event arrives.
- **Two dispatch loops.** The integration publisher repeats the log-and-continue loop of `DomainEventInvoker`; the shared part (run handlers, log failures) is extracted into one internal helper if it fits without reflection, otherwise the duplication is accepted and noted in ADR-0014.
- **ADR-0014 edits** rewrite the Mediator usage line (integration events no longer go through Mediator) and keep "domain and integration event dispatch" in `BuildingBlocks.Infrastructure`, adding the new types.
- **Consumers of `FamilyChildResponse`.** No client deserializes it yet; adding `Avatar` is additive.

## Decisions made by the architect (reviewed by the owner with the document)

- `PUT` replaces name and avatar together; no `PATCH`.
- Display names need not be unique within a family; no limit on the number of children.
- A `familyId` and `childId` mismatch in the URL answers `404`, not `400`.
- Children are listed in creation order (`CreatedAt`, then `Id`); ties within the same instant have no promised order.
- Device tokens get `401` on these endpoints, as on the existing family endpoints.

## Left to the builder

Type and folder names inside the slices, exact problem texts, whether `Update` returns the model or the aggregate, the success type of removal, `Cascade` versus `Restrict` on the family foreign key.

# E03-F02-S01 Child profiles Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Parents add, read, update, and remove child profiles of their own family; removal publishes `ChildProfileRemoved` through a new minimal integration event mechanism.

**Architecture:** New aggregate `ChildProfile` in the Families module (own table, family query filter and write guard apply automatically), four minimal API endpoints under `/api/v1/families/{familyId}/children`, `GET /families/{id}` lists children. Integration events: ports in `BuildingBlocks.Application`, synchronous after-commit publisher in `BuildingBlocks.Infrastructure`, published from a Families domain event handler.

**Tech Stack:** .NET 11 / C# 15, ASP.NET Core minimal APIs, EF Core + PostgreSQL, Mediator, Ardalis.Specification, Mapperly, NUnit + Shouldly + NSubstitute, Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-15-child-profiles-design.md`

## Global Constraints

- All `dotnet` commands run from `src/`. Read `.agents/rules/csharp.md`, `csharp-style.md`, `backend.md`, `tests.md` before writing C#; `.editorconfig` wins on formatting; format changed files with CSharpier.
- Display name: trimmed, 1 to 40 characters. Avatar: `null`, or 1 to 32 characters matching `\A[a-z0-9-]+\z` (`\z`, not `$`).
- Expected errors are unions (ADR-0013); endpoint `switch` has a `null` arm, never `_`.
- Every endpoint: `FamilyPolicies.ParentAccount`; foreign or unknown family or child, and a child whose `FamilyId` differs from the route, answer `404`.
- No display name or avatar key in logs; log IDs only.
- No new packages. No commits unless the owner asks.
- Test names `Method_Outcome_WhenCondition` with `// Arrange`, `// Act`, `// Assert`.

## Review Focus

- A trailing newline or upper-case letter in the avatar (`"fox\n"`, `"Fox"`) must be refused: covered in Task 2 domain tests.
- An own child addressed under a foreign `familyId` (and a foreign child under the own `familyId`) must give `404` and change nothing: covered in Task 1 host tests for `GET`, `PUT`, `DELETE`.
- A `DELETE` by another family's parent must neither delete nor publish an event: covered in Task 1 (not deleted) and Task 5, Step 5 (no event).
- `PUT` with `avatar: null` clears the avatar (replace semantics, not "keep"): covered in Task 1 (`PutChild_ClearsAvatar_WhenAvatarIsNull`).
- A throwing integration event subscriber must not turn a committed `DELETE` into `500`: covered in Task 3 publisher unit tests (the host test uses a well-behaved handler).

---

### Task 1: Shared contracts and acceptance tests (host)

**Files:**
- Create: `src/shared/contracts/GameOver.Shared.Contracts/Families/ChildProfileRequest.cs`, `.../Families/ChildProfileResponse.cs`
- Modify: `src/shared/contracts/GameOver.Shared.Contracts/Families/FamilyResponse.cs` (`FamilyChildResponse` gets `string? Avatar` as last parameter)
- Modify: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/ParentTokenTestHost.cs` (`Create(TimeSpan? clockSkew = null, Action<IServiceCollection>? configure = null)`, applied after the existing configuration)
- Create: `src/tests/integration/GameOver.Host.IntegrationTests/Families/ChildEndpointsTests.cs`

**Interfaces:**
- Produces: `ChildProfileRequest(string DisplayName, string? Avatar)` with `[property: Required, StringLength(40)]` on `DisplayName` and `[property: StringLength(32, MinimumLength = 1), RegularExpression("^[a-z0-9-]+$")]` on `Avatar` (comment: limits repeat `ChildProfile` constants, shared contracts cannot reference the domain); `ChildProfileResponse(Guid Id, string DisplayName, string? Avatar)`; `FamilyChildResponse(Guid Id, string DisplayName, string? Avatar)`.
- The event assertions of `DeleteChild` need types from Tasks 3 and 5; they are added in Task 5, Step 5.

- [ ] **Step 1: Write the acceptance tests** in `ChildEndpointsTests` (one fixture, `ParentTokenTestHost` with the verified profile like `FamilyEndpointsTests`, each test creates its own parent and family through `POST /families`). Paths: `/api/v1/families/{familyId}/children[/{childId}]`. Tests:
  - `PostChildren_ReturnsCreated_WhenRequestIsValid`: `201`, `Location` = `/api/v1/families/{familyId}/children/{id}`, body `DisplayName "Anna"`, `Avatar "fox"`.
  - `PostChildren_StoresTrimmedName_WhenNameIsPadded` (`" Anna "` → `"Anna"`).
  - `PostChildren_ReturnsCreatedWithoutAvatar_WhenAvatarIsNull`.
  - `PostChildren_ReturnsBadRequest_WhenNameIsInvalid` with `[TestCase("")]`, `[TestCase("   ")]`, 41 `a`.
  - `PostChildren_ReturnsBadRequest_WhenAvatarIsInvalid` with `[TestCase("")]`, `[TestCase("Fox")]`, `[TestCase("fox cub")]`, `[TestCase("fox\n")]`, 33 `a`.
  - `PostChildren_ReturnsNotFound_WhenFamilyIsUnknown`.
  - `PostChildren_ReturnsNotFound_WhenParentIsOfOtherFamily` via `AssertNotFoundForOtherFamilyParent`, then the owner's `GET /families/{id}` has no children.
  - `PostChildren_ReturnsUnauthorized_WhenTokenIsMissing`, `PostChildren_ReturnsUnauthorized_WhenDeviceTokenOfSameFamilyIsSent`.
  - `GetChild_ReturnsChild_WhenCallerIsMember`; `GetChild_ReturnsNotFound_WhenChildIsUnknown`; `GetChild_ReturnsNotFound_WhenParentIsOfOtherFamily` (`CrossFamily`); `GetChild_ReturnsNotFound_WhenChildBelongsToOtherFamily` (own `familyId`, other family's `childId`); `GetChild_ReturnsNotFound_WhenFamilyIdIsOfOtherFamily` (other family's `familyId`, own `childId`).
  - `PutChild_ReturnsUpdatedChild_WhenRequestIsValid` (name and avatar changed, then `GET` returns the new values); `PutChild_ClearsAvatar_WhenAvatarIsNull`; `PutChild_ReturnsBadRequest_WhenNameIsInvalid` (`""`); `PutChild_ReturnsNotFound_WhenParentIsOfOtherFamily` (`CrossFamily`, then the owner's `GET` shows the original values); `PutChild_ReturnsNotFound_WhenChildBelongsToOtherFamily`.
  - `DeleteChild_ReturnsNoContent_WhenChildExists`: `204`, then `GET` child `404`, `GET /families/{id}` without the child.
  - `DeleteChild_ReturnsNotFound_WhenParentIsOfOtherFamily` (`CrossFamily`, child still readable by the owner); `DeleteChild_ReturnsNotFound_WhenChildBelongsToOtherFamily`; `DeleteChild_ReturnsNotFound_WhenChildIsUnknown`.
  - `GetFamily_ReturnsChildrenWithAvatar_WhenFamilyHasChildren` (two children, in creation order).
  - `GetFamily_ListsOnlyOwnChildren_WhenTwoFamiliesHaveChildren`: two parents, each with a family and a child; each `GET /families/{ownId}` lists exactly its own child.
  - `PostChildren_LogsNoNameOrAvatar_WhenChildIsAdded`, `PutChild_LogsNoNameOrAvatar_WhenChildIsUpdated`, `DeleteChild_LogsNoNameOrAvatar_WhenChildIsRemoved`: use distinctive values (`"Zoltanna"`, `"lynx-blue"`), `ClearLogs` first, then `LogTexts` must not contain them.
- [ ] **Step 2: Run** `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter ChildEndpointsTests`. Expected: compile failure for the missing event types or, with stubs, failures with `404`/`405` for the child routes.

### Task 2: `ChildProfile` aggregate

**Files:**
- Create: `src/server/modules/families/GameOver.Families.Domain/Children/ChildProfile.cs`, `.../Children/ChildProfileRemovedDomainEvent.cs`
- Test: `src/tests/unit/GameOver.Families.UnitTests/Children/ChildProfileTests.cs`

**Interfaces:**
- Produces: `public sealed class ChildProfile : AggregateRoot, IFamilyOwned, IAuditable` with `DisplayNameMaxLength = 40`, `AvatarMaxLength = 32`, properties `FamilyId`, `DisplayName`, `Avatar` (`string?`), `CreatedAt`, `UpdatedAt` (private setters, ReSharper comment as in `Family`).
- `public static ChildProfileCreateResult Create(Guid familyId, string displayName, string? avatar)`; `public union ChildProfileCreateResult(ChildProfile, ValidationError);`
- `public ChildProfileUpdateResult Update(string displayName, string? avatar)`; `public union ChildProfileUpdateResult(ChildProfile, ValidationError);` (returns `this` on success; nothing changes on failure).
- `public void MarkRemoved()` raises `ChildProfileRemovedDomainEvent(Guid FamilyId, Guid ChildId) : IDomainEvent, IFamilyOwned` (the architecture rule requires `IFamilyOwned` on every module Domain type with a `Guid FamilyId`; the marker has no effect on types that EF does not map).

- [ ] **Step 1: Write failing tests**: `Create_ReturnsChild_WhenNameAndAvatarAreValid` (`FamilyId`, trimmed name, avatar); `Create_ReturnsValidationError_WhenNameIsInvalid` (`""`, `"   "`, 41 chars); `Create_AcceptsName_WhenNameHas40Characters`; `Create_AcceptsNullAvatar_WhenAvatarIsNull`; `Create_ReturnsValidationError_WhenAvatarIsInvalid` (`""`, `"Fox"`, `"fox cub"`, `"fox\n"`, `"lis"` in Cyrillic, 33 chars); `Create_AcceptsAvatar_WhenAvatarHas32Characters`; `Update_ReplacesNameAndAvatar_WhenValuesAreValid`; `Update_ClearsAvatar_WhenAvatarIsNull`; `Update_KeepsValues_WhenNameIsInvalid`; `MarkRemoved_RaisesRemovedEvent_WhenCalled` (event equals `new ChildProfileRemovedDomainEvent(child.FamilyId, child.Id)`).
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Families.UnitTests/GameOver.Families.UnitTests.csproj --filter ChildProfileTests`; expected compile failure.
- [ ] **Step 3: Implement** the aggregate. Avatar check with a `[GeneratedRegex(@"\A[a-z0-9-]+\z")]` plus the length bounds; error texts from private factory methods (`InvalidDisplayName()`, `InvalidAvatar()`), messages built from the constants.
- [ ] **Step 4: Run** the same filter; expected PASS.

### Task 3: Integration event building block

**Files:**
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Application/Events/IIntegrationEventHandler.cs`, `.../Events/IIntegrationEventPublisher.cs`
- Modify: `src/server/building-blocks/GameOver.BuildingBlocks.Application/Bootstrap/BuildingBlocksApplicationBootstrap.cs` (add `AddIntegrationEventHandler<TEvent, THandler>()`, scoped)
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Events/IntegrationEventPublisher.cs` (`internal sealed`)
- Modify: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Bootstrap/BuildingBlocksInfrastructureBootstrap.cs` (`services.TryAddScoped<IIntegrationEventPublisher, IntegrationEventPublisher>()` in `AddBuildingBlocksInfrastructure`)
- Test: `src/tests/unit/GameOver.BuildingBlocks.UnitTests/Events/IntegrationEventPublisherTests.cs` (add `InternalsVisibleTo` for this test assembly in the Infrastructure project file if missing)

**Interfaces:**
- Produces: `public interface IIntegrationEventHandler<in TEvent> where TEvent : IIntegrationEvent { Task Handle(TEvent integrationEvent, CancellationToken cancellationToken); }`
- Produces: `public interface IIntegrationEventPublisher { Task Publish<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken) where TEvent : IIntegrationEvent; }`
- Produces: `services.AddIntegrationEventHandler<TEvent, THandler>()` where `TEvent : IIntegrationEvent`, `THandler : class, IIntegrationEventHandler<TEvent>`.

- [ ] **Step 1: Write failing tests** with a real `ServiceCollection`, `FakeLogger` (Microsoft.Extensions.Diagnostics.Testing, already used by the repo; check before using) and test event records: `Publish_CallsEveryHandler_WhenHandlersAreRegistered`; `Publish_CallsRemainingHandlers_WhenOneHandlerThrows` (and logs one error naming handler and event type, not event content); `Publish_LogsErrorAndSkipsHandlers_WhenHandlersCannotBeCreated` (one factory registration that throws: an error naming the event type is logged, no handler of that event runs, `Publish` does not throw; same semantics as `DomainEventInvoker`, ADR-0014 Events); `Publish_Completes_WhenNoHandlerIsRegistered`; `Publish_DoesNotThrow_WhenHandlerThrows`.
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.BuildingBlocks.UnitTests/GameOver.BuildingBlocks.UnitTests.csproj --filter IntegrationEventPublisherTests`; expected compile failure.
- [ ] **Step 3: Implement** the publisher: resolve `IEnumerable<IIntegrationEventHandler<TEvent>>` from the injected `IServiceProvider` (same scope), run each, log and continue as `DomainEventInvoker` does (same `CA1031` justification comments, structured templates with `{HandlerType}` and `{EventType}`). Extract a shared helper with `DomainEventInvoker` only if it needs no reflection and keeps both readable; otherwise keep the two loops.
- [ ] **Step 4: Run** the same filter; expected PASS.

### Task 4: Persistence

**Files:**
- Create: `src/server/modules/families/GameOver.Families.Infrastructure/Data/ChildProfileConfiguration.cs`
- Modify: `.../Data/FamiliesDbContext.cs` (apply the configuration), `.../Bootstrap/FamiliesInfrastructureBootstrap.cs` (`IRepository<ChildProfile>`, `IReadRepository<ChildProfile>`)
- Create: migration `AddChildProfiles` in `.../Data/Migrations` (EF tool output)

**Interfaces:**
- Consumes: `ChildProfile` (Task 2).
- Produces: table `families.child_profiles` (`id`, `family_id`, `display_name` varchar(40) not null, `avatar` varchar(32) null, `created_at`, `updated_at`), index on `family_id`, FK `family_id` → `families.id` with `Cascade`; key `ValueGeneratedNever()`, `Ignore(DomainEvents)`.

- [ ] **Step 1: Implement** the configuration and registrations (mirror `FamilyConfiguration`). FK without a navigation: `builder.HasOne<Family>().WithMany().HasForeignKey(child => child.FamilyId).OnDelete(DeleteBehavior.Cascade)`.
- [ ] **Step 2: Generate the migration**: `dotnet ef migrations add AddChildProfiles --project server/modules/families/GameOver.Families.Infrastructure --startup-project server/host/GameOver.Host --context FamiliesDbContext --output-dir Data/Migrations` (check `docs/operations/local-development.md` for the exact documented command first). Review: only a new table, index, FK; no `ValueGeneratedOnAdd`.
- [ ] **Step 3: Run** `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj` and the migration tests `--filter Migrat` in `GameOver.Host.IntegrationTests`; expected PASS.

### Task 5: Application slices and event publication

**Files:**
- Create in `src/server/modules/families/GameOver.Families.Application/Children/`: `Models/ChildProfileModel.cs`, `ChildProfileById.cs` (spec), `ChildProfilesOfFamily.cs` (projection spec), `ChildProfileMapper.cs` (Mapperly), `ChildLookup.cs` (helper for the shared "find in route family or `NotFoundError`" rule, name builder's call), `AddChild/AddChildCommand.cs` + `AddChildHandler.cs`, `GetChild/GetChildQuery.cs` + `GetChildHandler.cs`, `UpdateChild/UpdateChildCommand.cs` + `UpdateChildHandler.cs`, `RemoveChild/RemoveChildCommand.cs` + `RemoveChildHandler.cs`, `RemoveChild/ChildProfileRemovedHandler.cs`
- Create: `src/server/modules/families/GameOver.Families.Contracts/Children/ChildProfileRemoved.cs`
- Modify: `.../Application/Families/Models/FamilyModel.cs` (add `IReadOnlyList<ChildProfileModel> Children`), `.../Families/FamilyMapper.cs` (take children), `.../Families/GetFamily/GetFamilyHandler.cs` (read `ChildProfilesOfFamily`), `.../Families/CreateFamily/CreateFamilyHandler.cs` (empty children), `.../Bootstrap/FamiliesApplicationBootstrap.cs` (`AddDomainEventHandler<ChildProfileRemovedDomainEvent, ChildProfileRemovedHandler>()`)
- Test: `src/tests/unit/GameOver.Families.UnitTests/Children/*HandlerTests.cs`, update `Families/GetFamilyHandlerTests.cs`, `Families/CreateFamilyHandlerTests.cs`

**Interfaces:**
- Consumes: Tasks 2 to 4.
- Produces: `ChildProfileRemoved(Guid FamilyId, Guid ChildId) : IIntegrationEvent` (namespace `GameOver.Families.Contracts.Children`).
- Produces: `ChildProfileModel(Guid Id, string DisplayName, string? Avatar)`.
- Produces: `AddChildCommand(Guid FamilyId, string DisplayName, string? Avatar) : ICommand<AddChildResult>`, `public union AddChildResult(ChildProfileModel, ValidationError, NotFoundError)`.
- Produces: `GetChildQuery(Guid FamilyId, Guid ChildId) : IQuery<GetChildResult>`, `public union GetChildResult(ChildProfileModel, NotFoundError)`.
- Produces: `UpdateChildCommand(Guid FamilyId, Guid ChildId, string DisplayName, string? Avatar) : ICommand<UpdateChildResult>`, `public union UpdateChildResult(ChildProfileModel, ValidationError, NotFoundError)`.
- Produces: `RemoveChildCommand(Guid FamilyId, Guid ChildId) : ICommand<RemoveChildResult>`, `public union RemoveChildResult(ChildRemoved, NotFoundError)`, `public sealed record ChildRemoved;`.
- Produces: `FamilyModel(Guid Id, string Name, string TimeZone, IReadOnlyList<FamilyMemberModel> Members, IReadOnlyList<ChildProfileModel> Children)`.

- [ ] **Step 1: Write failing unit tests** (NSubstitute repositories): `AddChild_ReturnsNotFound_WhenFamilyIsNotVisible` (`IReadRepository<Family>.GetById` returns `null`, nothing added); `AddChild_AddsChild_WhenFamilyIsVisible`; `AddChild_ReturnsValidationError_WhenNameIsInvalid`; `GetChild_ReturnsNotFound_WhenChildFamilyDiffersFromRoute`; `UpdateChild_ReturnsNotFound_WhenChildFamilyDiffersFromRoute`; `RemoveChild_RemovesChildAndRaisesEvent_WhenChildExists` (`Remove` called, aggregate holds `ChildProfileRemovedDomainEvent`); `RemoveChild_ReturnsNotFound_WhenChildIsMissing` (no `Remove`); `Handle_PublishesChildProfileRemoved_WhenDomainEventIsHandled` (`IIntegrationEventPublisher.Publish(new ChildProfileRemoved(familyId, childId), ...)` received); `GetFamily` test asserts children are returned.
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Families.UnitTests/GameOver.Families.UnitTests.csproj`; expected compile failure.
- [ ] **Step 3: Implement.** Lookups: tracked `IRepository<ChildProfile>.GetById` for update and remove, `IReadRepository<ChildProfile>.GetById` for get; `null` or `child.FamilyId != command.FamilyId` gives `NotFoundError`. `AddChild` checks the family with `IReadRepository<Family>.GetById` before creating, so a foreign family yields `404`, never a write guard `500`. Handlers log `"... child {ChildId} in family {FamilyId}"` only. `ChildProfilesOfFamily(familyId)` orders by `CreatedAt`, then `Id` (GUID v7 from .NET is not monotonic within one millisecond).
- [ ] **Step 4: Run** the unit tests; expected PASS.
- [ ] **Step 5: Add the event acceptance tests** to `ChildEndpointsTests`: `ParentTokenTestHost.Create(configure: ...)` registers `services.AddSingleton<ConcurrentQueue<ChildProfileRemoved>>()` and `services.AddIntegrationEventHandler<ChildProfileRemoved, RecordingChildProfileRemovedHandler>()` (new test file `Families/RecordingChildProfileRemovedHandler.cs`, enqueues every event). `DeleteChild_PublishesChildProfileRemoved_WhenChildExists` (queue contains `new ChildProfileRemoved(familyId, childId)`); `DeleteChild_PublishesNothing_WhenParentIsOfOtherFamily` (no event with that child ID). Run with Task 6; they fail until the endpoints exist.

### Task 6: Endpoints

**Files:**
- Create: `src/server/modules/families/GameOver.Families.Api/Children/ChildEndpoints.cs`, `.../Children/ChildResponseMapper.cs` (Mapperly)
- Modify: `.../Api/Bootstrap/FamiliesModuleBootstrap.cs` (`MapGroup(ApiRoutes.V1).MapFamilyEndpoints().MapChildEndpoints()`), `.../Api/Families/FamilyEndpoints.cs` and `FamilyResponseMapper.cs` (drop the `children` argument and its comment; children come from the model)
- Regenerated: `src/server/host/openapi/gameover-api-v1.json` (host build)

**Interfaces:**
- Consumes: Task 5 commands and queries, Task 1 contracts.
- Produces: routes `/families/{familyId:guid}/children` (`POST`) and `/families/{familyId:guid}/children/{childId:guid}` (`GET`, `PUT`, `DELETE`), tag `Children`, each `.RequireAuthorization(FamilyPolicies.ParentAccount)`, `.Produces(401)`, `.Produces(403)`, `.Produces(404)`; `POST` `201` with `Location` `{ApiRoutes.V1}/families/{familyId}/children/{id}`, `PUT` `200`, `DELETE` `204`; `ValidationError` → `ValidationProblem` like `FamilyEndpoints.ToProblems`.

- [ ] **Step 1: Implement** the endpoints with exhaustive `switch` expressions and `null` arms.
- [ ] **Step 2: Build** `dotnet build server.slnf`; check that `gameover-api-v1.json` changed only additively (new paths, `avatar` on the family child schema).
- [ ] **Step 3: Run** `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "ChildEndpointsTests|FamilyEndpointsTests|EndpointAuthorization"`; expected PASS.

### Task 7: Documentation, Bruno, backlog

**Files:**
- Modify: `docs/architecture/decisions/0014-clean-architecture-modules.md`: Mediator section (integration events no longer go through Mediator, reason), building block table (new types in Application and Infrastructure), Events section (integration event mechanism: ports, publish only from domain event handlers after commit, log and continue, loss on crash, replaceable behind the ports together with durable delivery in a later ADR), dated update paragraph (owner decision 2026-12-15, E03-F02-S01).
- Modify: `.agents/rules/backend.md`: integration events through `IIntegrationEventPublisher` from a domain event handler, subscribers registered with `AddIntegrationEventHandler`, a subscriber that writes calls its own `IUnitOfWork.SaveChanges`.
- Modify: `.agents/rules/tests.md`: `ParentTokenTestHost.Create(configure)`, `RecordingChildProfileRemovedHandler` if reusable.
- Modify: `docs/architecture/security-and-privacy.md` section 7: child profile in `families.child_profiles`, avatar is an optional key restricted to `a-z0-9-` (no free text), hard delete, `ChildProfileRemoved` drives deletion in other modules.
- Modify: `docs/backlog/epics/E03-family.md` E03-F02-S01: acceptance criteria per owner decisions (optional avatar key defined by clients; removal publishes `ChildProfileRemoved`, unmapping and usage deletion in E04-F02-S01 and E06-F06-S01), notes with decisions, status.
- Modify: `docs/backlog/epics/E04-devices.md` E04-F02-S01 and `docs/backlog/epics/E06-windows-service.md` E06-F06-S01: subscriber criterion on `ChildProfileRemoved` (unmap accounts; delete usage of the child's accounts) with a test, and a plan for a lost event (idempotent reconciliation job or outbox decision).
- Create: `bruno/Families/add-child.yml` (sets `childId` on `201`), `get-child.yml`, `update-child.yml`, `remove-child.yml`; update `get-family.yml` docs if it mentions empty children.
- Modify: `docs/operations/test-scenarios/e2e/server/families.md`: scenarios SRV-FAM-05 (add, read, update, remove a child), SRV-FAM-06 (another family cannot read, change, or remove a child), each `Status: Automated: ChildEndpointsTests.<name>`.

- [ ] **Step 1: Write** the changes above (no em-dashes, no hard-wrapped paragraphs, no link to `docs/superpowers/`).

### Task 8: Definition of done

- [ ] `dotnet csharpier check .` (after `dotnet csharpier format` on changed files)
- [ ] `dotnet build GameOver.slnx`
- [ ] `dotnet test --solution linux.slnf`
- [ ] `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`
- [ ] `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`: no warnings or errors.
- [ ] `git diff --stat` reviewed; OpenAPI document and Bruno included.

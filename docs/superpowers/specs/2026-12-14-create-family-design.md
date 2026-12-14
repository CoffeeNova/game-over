# E03-F01-S01 Create a family: design

Story: `docs/backlog/epics/E03-family.md`, E03-F01-S01. Owner approved the design in chat on 2026-12-14.

## Intent

A verified parent creates the family group that every later family feature (child profiles, devices, policies, PINs) hangs off, and becomes its Owner. The panel then reads the family with its members shown by login. This story also closes the write-side gap left by E03-F01-S02: query filters protect reads only.

## Goals

- `POST /api/v1/families` creates a family (name 1 to 60 characters, IANA time zone); the creator becomes Owner.
- Unverified parents get `403`; a parent who already belongs to a family gets `409` (MVP limit, data model allows many memberships).
- `GET /api/v1/families` lists the caller's families; `GET /api/v1/families/{familyId}` returns one family with members (role, login, verified email) and children.
- A central write guard rejects writing family-owned rows of a family the caller does not belong to.
- The rule "entity keys are GUID v7 created in code" is written in `backend.md` and ADR-0014 and enforced by an architecture test.

## Non-goals

- Child profiles (E03-F02): `children` is always an empty array in this story.
- Invitations, member management, roles beyond Owner and Admin at creation (E03-F03, E03-F04).
- A write-guard opt-out for background jobs: no job writes family data yet; the first one adds it with an ADR-0014 update.
- Role-based authorization (Owner versus Admin) on endpoints: no endpoint in this story needs it.

## Anti-goals

- Any path where a missing caller lets a write through (the guard fails closed like the filter).
- A second implementation of the email verification check outside Identity.
- An API shape that hard-codes "one family per parent" (`/families/current`).

## Constraints

- ADR-0014: `Families.Api` may not reference any type of another module, including `Identity.Contracts`; only `Families.Application` may. Domain has no EF.
- `backend.md`: security check implemented once in the owning module; every endpoint names a policy; family-scoped endpoints tested through `CrossFamily`; migrations expand/contract; no personal data in logs.
- API changes are additive; OpenAPI document and Bruno updated in the same change.

## Approaches (decided with the owner)

Write guard:
- **Chosen: central `SaveChangesInterceptor` in building blocks** with a narrow exception for creating a new family (`IFamilyRoot`). Same place and same source of family IDs as the read filter.
- Rejected: no guard (relies on handler discipline, residual risk stays); guard plus a separate bypass for family creation (same thing with a less visible exception).

Email verification check:
- **Chosen: new Identity policy `VerifiedParent`** (ParentAccount requirements plus `gameover_email_verified == "true"`), used only by `POST /families` in this story; likely reused by invitation acceptance (E03-F03).
- Rejected: check inside the Families handler (claims in the command, authorization rule in business code); folding the check into `ParentAccount` (would lock a member out of the family when their provider email becomes unverified, a global rule nobody decided).

GET shape:
- **Chosen: list plus detail** (`GET /families`, `GET /families/{familyId}`). Panel gets the ID from the list; later resources live under `/families/{id}/...`; detail is directly testable with `CrossFamily.AssertNotFoundForOtherFamilyParent`.
- Rejected: one `GET /families` with full details (grows with memberships, detail needed later anyway); `GET /families/current` (fixes "one family" in the contract).

## Design

### Domain (`GameOver.Families.Domain`)

- New aggregate `Family : AggregateRoot, IFamilyRoot, IAuditable` in `Families/` (folder name the builder's call): `Name`, `TimeZone`, `FamilyId` (equal to `Id`, a stored column so the existing filter expression `entity.FamilyId` works unchanged), `Members` collection, `CreatedAt`, `UpdatedAt`.
- `Family.Create(name, timeZone, ownerParentId)` returns a union of `Family` and `ValidationError`, creates the Owner member. Name is trimmed, then 1 to 60 characters. Time zone validity is checked in Application (see below) or Domain through an injected check; builder's call, but Domain stays free of anything but the BCL.
- `FamilyMember` becomes a child entity of `Family` (derives `Entity`, still `IFamilyOwned`, `IAuditable`), gets `Role` (`FamilyRole` enum: `Owner`, `Admin`). It is no longer an aggregate root, so `IRepository<FamilyMember>` disappears; `FamilyMemberships` keeps reading `Set<FamilyMember>()` with `AcrossFamilies`.
- `Members` loaded with the aggregate through `AutoInclude`.

### Building blocks

- `GameOver.BuildingBlocks.Domain.IFamilyRoot : IFamilyOwned`: marker for the entity that defines a family.
- `FamilyWriteGuard` (name builder's call), a `SaveChangesInterceptor` in `GameOver.BuildingBlocks.Infrastructure/Data`, registered by `AddModuleDbContext` for every module context, sync and async paths:
  - Allowed family IDs = `ModuleDbContext.FamilyScopeIds` plus `FamilyId` of every `IFamilyRoot` entry in state `Added`.
  - For each `IFamilyOwned` entry: `Added` and `Deleted` check the current `FamilyId`; `Modified` checks both the original and the current value. Not allowed throws `InvalidOperationException` (programmer error, global handler answers `500`). The message names only the entity type.
  - A context that is not a `ModuleDbContext` throws, like the model customizer.
- Architecture test: only types in `GameOver.Families.Domain` implement `IFamilyRoot`, with fixtures that break the rule.
- ADR-0014 Family isolation and `backend.md` describe the guard, `IFamilyRoot`, and that the first cross-family writing job adds an opt-out.

### Identity

- `ParentPolicies.VerifiedParent = "VerifiedParent"` in `Identity.Contracts`; registered in `ParentAuthenticationBootstrap` with the `ParentBearer` scheme, `CallerIdentityRequirement(ParentClaims.IdentityType)`, `RequireClaim(ParentClaims.ParentId)`, `RequireClaim(ParentClaims.EmailVerified, "true")`.
- `ParentAuthorizationResultHandler`: missing account keeps `403 parent-account-required` (takes precedence); failed verification claim gives `403` with problem type `email-verification-required`.
- Tests: policy refuses unverified, missing claim, device tokens; problem types.

### Application (`GameOver.Families.Application`)

- `FamilyPolicies` (static class, `public` because `Api` uses it): `ParentAccount = ParentPolicies.ParentAccount`, `VerifiedParent = ParentPolicies.VerifiedParent`. New convention: a module `Api` names another module's policy through a constant of its own `Application`. Recorded in ADR-0014 and `backend.md`.
- Slices:
  - `Families/CreateFamily/`: `CreateFamilyCommand(Name, TimeZone)`, handler reads the parent from `ICallerContext` (`ParentCaller`; anything else is a programmer error since the policy guarantees a parent), takes the advisory lock `IFamilyCreationLock.Acquire(parentId)` (implemented in Infrastructure with `AcquireTransactionLock`, key prefix builder's call, pattern of `AdvisoryParentLock`), then checks existing membership with the existing port `IFamilyMemberships.ListFamilyIdsOfParent` (reads across families). The filtered repository cannot be used here: `ICallerContext.FamilyIds` was resolved before the lock, so a family committed by a concurrent request of the same parent is invisible to the filter. Non-empty list gives `ConflictError`. Result union: `FamilyModel`, `ValidationError`, `ConflictError`.
  - `Families/ListFamilies/`: query returns `IReadOnlyList<FamilySummaryModel>` (ID, name, caller's role) through a projection specification; filter limits rows to the caller's families.
  - `Families/GetFamily/`: query by ID returns `FamilyModel` or `NotFoundError`; members' login and email from `IParentProfiles.List` with the member IDs of the loaded family only.
- Time zone check: `TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) && zone.HasIanaId`; value stored as given. Runtime image `aspnet:11.0-resolute-chiseled-extra` has tzdata. Input length capped at the edge (64 characters, builder's call).

### Api (`GameOver.Families.Api`)

- `MapFamiliesEndpoints` maps a `/api/v1` group: `POST /families` (`VerifiedParent`), `GET /families` and `GET /families/{familyId:guid}` (`ParentAccount`). `services.AddValidation()` in the module bootstrap.
- Responses: `201 Created` with `Location: /api/v1/families/{id}` and `FamilyResponse`; `400` validation problem; `409` problem; `404` for unknown or foreign family. Exhaustive `switch` with a `null` arm.
- The host already calls `MapFamiliesEndpoints` (`HostBootstrap.cs`), which is empty today; it gets the group.

### Shared contracts (`GameOver.Shared.Contracts/Families`)

- `CreateFamilyRequest(Name, TimeZone)` with DataAnnotations (`Required`, `StringLength`).
- `FamilySummaryResponse(Id, Name, Role)`, `FamilyResponse(Id, Name, TimeZone, Members, Children)`, `FamilyMemberResponse(ParentId, Role, Login, Email)`, `FamilyChildResponse(Id, DisplayName)` (E03-F02 adds fields additively). Role serialized as a string (`Owner`, `Admin`).

### Data

- One migration in `Families.Infrastructure/Data/Migrations`: table `families.families` (`id`, `family_id`, `name`, `time_zone`, `created_at`, `updated_at`), column `family_members.role` (text, non-null, default `Admin`), foreign key `family_members.family_id` to `families.id` (same module, allowed). Unique index on `(family_id, parent_id)` stays; index on `parent_id` stays non-unique.
- Nothing is deployed; local databases with orphan membership rows (from manual tests) fail the foreign key and must be reset. Documented in the PR.
- `FamilyMemberDatabase.Add` (test helper) also inserts the family row (idempotent), so `CrossFamily` keeps working.

### GUID v7 rule

- `backend.md` and ADR-0014: entity keys are `Guid` created in code by `Entity` (`Guid.CreateVersion7()`), never generated by the database.
- Architecture tests (ArchUnitNET, with fixtures): a class in a module `Domain` namespace with an `Id` property derives from `GameOver.BuildingBlocks.Domain.Entity`; no server code calls EF database-generated value APIs (`ValueGeneratedOnAdd`, `UseIdentityColumn`, `UseIdentityAlwaysColumn`, `UseIdentityByDefaultColumn`, `UseSerialColumn`, `UseHiLo`, `UseSequence`, `HasDefaultValueSql`), found by method name like the `IgnoreQueryFilters` rule. Generated migration code is excluded if needed. This replaces the "model test" mentioned in chat; the owner is told in the final report.

### Logging

- Log the family ID and parent ID only; never the family name, login, or email (log assertion test).

## Tests (acceptance first)

- Unit (`GameOver.Families.UnitTests`): `Family.Create` (trim, bounds, Owner member), time zone check (IANA accepted, Windows ID and garbage refused), handler branches with substitutes.
- Integration (`GameOver.BuildingBlocks.IntegrationTests`): guard refuses Added, Modified (both directions), Deleted rows of a foreign family; refuses any family-owned write with an anonymous caller; allows rows of the caller's family; allows a new `IFamilyRoot` and its children in the same save; refuses a child of a new family saved without its root.
- Host (`GameOver.Host.IntegrationTests/Families`):
  - `PostFamilies`: `201` with Owner and `Location`; `400` for empty, whitespace, 61-character name, unknown and Windows time zone; `403 email-verification-required` for an unverified parent; `403 parent-account-required` without an account; `401` without a token; device token refused; `409` for a second family; concurrent pair creates exactly one family.
  - `GetFamilies`: own family with role; empty list without family; another family's parent sees none (`AssertOtherFamilyParentSeesNone`).
  - `GetFamily`: members with login and email; `404` via `CrossFamily` for a parent and a device of another family; `404` for an unknown ID.
  - Logs contain no family name, login, or email.
  - Endpoint authorization test passes (all new endpoints name a policy).
- Architecture tests: the new rules with fixtures.

## Documentation

- ADR-0014 (guard, `IFamilyRoot`, GUID rule, policy re-export convention), `backend.md`, `.agents/rules/tests.md` (helper change).
- `security-and-privacy.md` section 4 (residual risk closed, `VerifiedParent`), section 7 (family name may contain a surname; stored in `families.families`).
- OpenAPI document regenerated by the host build; Bruno requests for the three endpoints.
- E2E scenarios `docs/operations/test-scenarios/e2e/server/families.md`.
- Story status and notes in `E03-family.md`.

## Clarifications after the builder check (architect's calls)

- **Nullable login and email.** `FamilyMemberResponse.Login` and `.Email` are nullable: the login is missing until the provider sends `given_name`, the email is `null` while unverified (`ParentProfileModel`). A member whose ID `IParentProfiles.List` leaves out (account deleted) is still listed with both `null`.
- **Lock and transaction.** `AcquireTransactionLock` (today `internal` in `Identity.Infrastructure/Data/TransactionLockExtensions.cs`) moves to `GameOver.BuildingBlocks.Infrastructure/Data` as an extension on `ModuleDbContext`, because a second module needs it (ADR-0014 building block rule); Identity switches to it. It opens the transaction on the scoped `FamiliesDbContext` if none is open; `IFamilyMemberships`, the repository, and the unit of work use the same scoped context, so the lock, the membership read, and the insert share one transaction that `UnitOfWork` commits.
- **IDs on creation.** `Entity` assigns `Id` in its constructor, so `Family.Create` sets `FamilyId = Id` on the family and `FamilyId = family.Id` on the Owner member in code before `SaveChanges`. The guard checks the `Family` entry itself like any `IFamilyOwned` row; its `FamilyId` is in the allowed set because it is an added `IFamilyRoot`.
- **Existing writers of `family_members`.** No production code creates members today (`FamilyMember.Create` has no callers; tests insert rows with raw SQL through `FamilyMemberDatabase`); nothing injects `IRepository<FamilyMember>`.
- **Filtered required navigation.** Both `Family` and `FamilyMember` carry the same `FamilyScope` filter. If EF Core still reports the required-navigation-with-query-filter warning (warnings are errors), the builder makes the `Members` relationship satisfy it without suppressing the warning globally, and records what was done in ADR-0014.

## Left to the builder

Folder and type names, lock key format, exact problem details text, the 64-character time zone cap, whether the time zone check sits in Domain or Application.

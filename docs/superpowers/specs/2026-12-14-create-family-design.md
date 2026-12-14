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
  - Allowed family IDs = `ModuleDbContext.FamilyScopeIds`, plus the `FamilyId` of every `IFamilyRoot` entry in state `Added` only when the caller is a `ParentCaller`. For every added `IFamilyRoot`, whatever the caller, the current `FamilyId` must equal its own primary key value (a single `Guid` key) before anything else is checked; a mismatch throws `InvalidOperationException` before any SQL, so a new root cannot claim the ID of an existing family. For an `AnonymousCaller` or a `DeviceCaller` a valid added root extends nothing and is checked like any other `IFamilyOwned` row (it passes only when its `FamilyId` is already among the caller's families), so creating a family is a parent-only write and the guard fails closed. `ModuleDbContext` exposes the caller as an internal member next to `FamilyScopeIds`, read from `ICallerContext.Caller`, and the guard reads it from there.
  - For each `IFamilyOwned` entry: `Added` checks the current `FamilyId`; `Modified` and `Deleted` check both the original and the current value. Not allowed throws `InvalidOperationException` (programmer error, global handler answers `500`). The message names only the entity type.
  - A context that is not a `ModuleDbContext` throws, like the model customizer.
- The write protection has two layers (owner decision, 2026-12-14):
  - Layer 1, in memory: `FamilyWriteGuard` as above. It sees the tracked values only and throws `InvalidOperationException`.
  - Layer 2, in the database: `FamilyScopeModelCustomizer` marks `FamilyId` of every root `IFamilyOwned` entity type as an EF concurrency token. EF then adds the original `FamilyId` to the `WHERE` clause of every `UPDATE` and `DELETE` of the root row, so a detached entity whose `FamilyId` was tampered to an allowed value does not match the stored row of another family. EF throws `DbUpdateConcurrencyException` (global handler answers `500`) and the stored row stays untouched. A `FamilyId` that moves between two of the caller's families still saves, because the original value is the one stored. No migration is needed: a concurrency token adds no column or constraint.
  - Owner-approved restrictions (owner decision, 2026-12-14): `FamilyScopeModelCustomizer` throws `InvalidOperationException` at model creation, naming the entity type, for two mappings whose writes the guard and the token cannot fully verify. (1) A family-owned hierarchy in table-per-type shape: a derived type in its own table next to the root table, whether configured with `UseTptMappingStrategy` or with explicit `ToTable` names. An update that changes only derived columns sends no command on the root row, so the root's `FamilyId` token is never checked. Table per hierarchy (derived types share the root's row) and table per concrete type (each table carries `FamilyId`) stay supported. (2) A nested owned entity of a family-owned root, stored in its own table, whose ownership foreign key references an alternate key of its owned owner instead of the owner's primary key: the chain walk and the marking of unchanged owners rely on the owner's primary key, so the true chain can stay hidden. Owned entities in separate tables whose ownership references the owner's primary key stay supported. Types that are not family-owned are not affected.
  - Owned entities (owner decision, 2026-12-14): an owned entity stored in its own table is saved without a command on its root row, and the tracker holds only what the caller claims about its owners, so the root token alone neither checks the stored family when only owned entities change nor proves that a stored owned row belongs to the root it is attached to in memory (derived types of a table-per-hierarchy mapping and owned types in the row of the root share the root's row and are covered by the token; table per type is rejected, see above). Two database-side checks close this, with no migration:
    - `FamilyScopeModelCustomizer` marks the ownership foreign key of every owned entity type that has its own table, its own key (the foreign key is not part of the primary key), and a family-owned root as an EF concurrency token. `UPDATE` and `DELETE` of the owned row then match the stored owner as well, so a detached row whose in-memory owner differs from the stored one (for example a foreign line placed under a root of the caller's family) matches no row and the save fails with `DbUpdateConcurrencyException`. A foreign key that is part of the primary key is matched in the `WHERE` clause anyway, and a type stored in the row of its owner (table splitting) or in JSON has no foreign key column of its own. When the foreign key references an alternate key of the root (a direct owner), the customizer marks the alternate key properties of the root as concurrency tokens too, so the root's claimed alternate key is matched in the database as well: a root that claims the key of another family's root is no match.
    - Before checking, the guard walks every `Added`, `Modified`, or `Deleted` owned entry up its ownership chain (also through several levels), matching each owner by key values, once with the current and once with the original (stored) foreign key values, so a reassigned owned entity is verified at both its old and its new owner. Every `Unchanged` owned entry on the chain gets its token foreign key marked as modified, and an `Unchanged` root gets `FamilyId` marked as modified. A key property cannot be marked as modified in EF, so key foreign keys and a `FamilyId` that is part of a key of the root are skipped: a primary key is matched in the `WHERE` clause of every command, and a root whose `FamilyId` is part of the key that the owned foreign key references (for example a root keyed by its `FamilyId`) is verified through that foreign key. For an unchanged root whose `FamilyId` is part of a key, the guard also checks the claimed `FamilyId` against the allowed families before any SQL (an unchanged root is otherwise never checked), and when the owned foreign key references a key that does not contain `FamilyId` (owner decision, 2026-12-14: supported, not rejected) the save verifies the stored family in the database: `ModuleDbContext` overrides `SaveChanges` and `SaveChangesAsync`, validates first (no SQL for a refused write), and then, in one transaction, runs `SELECT 1 FROM root WHERE <referenced key> = @claimed AND family_id = @claimed FOR SHARE` per such root (`StoredFamilyVerification`, locked in a fixed order) before the write. An empty result throws `DbUpdateConcurrencyException` and nothing is written. The share lock makes a concurrent change or reassignment of the root wait until the save finished, so there is no gap between the check and the write. The save uses an existing transaction (left to its owner: never committed, disposed, or rolled back by it, and the lock stays until the owner ends it) or, when there is none, begins one, commits it after the write, and disposes it (rollback) on any exception or cancellation, so the `UnitOfWork` sees no leftover transaction. The locking query is PostgreSQL syntax. The same save then also sends `UPDATE ... SET fk = @current WHERE id = @id AND fk = @original` for each link and `UPDATE root SET family_id = @current WHERE id = @id AND family_id = @original`: they write the values already stored for the caller's own rows, and any link or root that differs from the stored row matches no row, so the whole save fails with `DbUpdateConcurrencyException` and the transaction (or the savepoint of an explicit transaction) rolls the owned changes back. A marked root then goes through the normal checks of layer 1 (original and current `FamilyId` allowed). If an owned entry's root (current or original) is not tracked (for example the foreign key was set by hand), the guard throws `InvalidOperationException` before any SQL. Roots that are not family-owned are not touched. A root implementing `IAuditable` gets a new `UpdatedAt` when only its owned entities change, which is intended: the aggregate changed. Exception: a root whose `FamilyId` is part of a key keeps its old `UpdatedAt`, because EF cannot mark a key property as modified (the planned `Family` has its own `Id` key, so it is not affected).
  - Limits of both layers: raw SQL, `ExecuteUpdate`, and `ExecuteDelete` bypass the tracker and the interceptor, so code using them must scope by the caller's families itself. The concurrency token is the database-side check for a detached entity whose in-memory original `FamilyId` differs from the stored row, which the in-memory guard cannot see.
- Architecture test: only types in `GameOver.Families.Domain` implement `IFamilyRoot`, with fixtures that break the rule.
- ADR-0014 Family isolation and `backend.md` describe both layers, `IFamilyRoot`, the bypasses above, and that the first cross-family writing job adds an opt-out.

### Identity

- `ParentPolicies.VerifiedParent = "VerifiedParent"` in `Identity.Contracts`; registered in `ParentAuthenticationBootstrap` with the `ParentBearer` scheme, `CallerIdentityRequirement(ParentClaims.IdentityType)`, `RequireClaim(ParentClaims.ParentId)`, `RequireClaim(ParentClaims.EmailVerified, "true")`.
- `ParentAuthorizationResultHandler`: missing account keeps `403 parent-account-required` (takes precedence); failed verification claim gives `403` with problem type `email-verification-required`.
- Tests: policy refuses unverified, missing claim; a device token gets `401`; problem types.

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
- Integration (`GameOver.BuildingBlocks.IntegrationTests`): guard refuses Added, Modified and Deleted rows of a foreign family (Modified and Deleted also when a foreign original is relabeled to an allowed value, with the stored row left unchanged), on the asynchronous and the synchronous save path; refuses any family-owned write with an anonymous caller; allows rows of the caller's family; allows a `FamilyId` that moves between the caller's families; allows a new `IFamilyRoot` and its children in the same save for a `ParentCaller` without families; refuses a new `IFamilyRoot` and its child from an anonymous caller, from a device caller without families, and from a device caller with a family; refuses a child of a new family saved without its root; refuses a context that is not a `ModuleDbContext` on both save paths; refuses a new `IFamilyRoot` whose `FamilyId` differs from its own ID for every caller kind (a parent, also when the value is an ID of the caller's and when a child of that foreign family is saved in the same call; a device of the family named by the value; an anonymous caller), without storing the root, and still saves a new root whose `FamilyId` equals its ID for a device caller whose families already contain it (the invariant is applied exactly, no further policy). Database layer: a detached item with a tampered `FamilyId` raises `DbUpdateConcurrencyException` on `UPDATE` and on `DELETE` and leaves the foreign stored row unchanged; the model test checks that every root `IFamilyOwned` entity has `FamilyId` as a concurrency token and that an unmapped `FamilyId` fails model creation. Owned entities (`OwnedEntityWriteTests`, a root with a collection, a nested collection, and a single entity in their own tables plus one in the root row): a detached root with a tampered `FamilyId` raises `DbUpdateConcurrencyException` when an owned entity is modified, added, removed (collection cleared), or nested two levels deep, when the root is removed, on the synchronous path, and inside an explicit transaction (nothing of the foreign row changes); a tracked root of another family with a modified owned entity throws `InvalidOperationException`; an owned entry whose root is not tracked (modified or deleted, foreign key set by hand) throws `InvalidOperationException`; a stored owned row of another family placed in memory under a root of the caller's family (line modified or removed, nested note modified under a foreign note ID, note of a foreign line modified through the spoofed line) raises `DbUpdateConcurrencyException` and the foreign rows stay unchanged; a foreign line moved to a root of the caller's family raises `DbUpdateConcurrencyException` when its original root is tracked with a tampered `FamilyId` and `InvalidOperationException` when its original root is not tracked; the model test checks which ownership foreign keys are concurrency tokens; the model tests also check that model creation fails for a family-owned table-per-type hierarchy (both with `UseTptMappingStrategy` and with explicit tables) and for a nested owned entity with an alternate ownership key, and that table per hierarchy, table per concrete type, owned entities with their own tables and keys, and the same table-per-type and alternate-key mappings under roots that are not family-owned build; the same changes on the caller's own family save, including a root that moves between two of the caller's families and a line moved between two roots of the caller's family.
- Host (`GameOver.Host.IntegrationTests/Families`):
  - `PostFamilies`: `201` with Owner and `Location`; `400` for empty, whitespace, 61-character name, unknown and Windows time zone; `403 email-verification-required` for an unverified parent; `403 parent-account-required` without an account; `401` without a token; `401` for any device token (`VerifiedParent` authenticates through `ParentBearer` only, so a device token is not authenticated); `409` for a second family; concurrent pair creates exactly one family.
  - `GetFamilies`: own family with role; empty list without family; another family's parent sees none (`AssertOtherFamilyParentSeesNone`).
  - `GetFamily`: members with login and email; `404` via `CrossFamily.AssertNotFoundForOtherFamilyParent` for a parent of another family; `401` for a device token of the same family and for a device token of another family (the endpoint is parent-only, so `CrossFamily.AssertNotFoundForOtherFamilyDevice` does not apply); `404` for an unknown ID.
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
- **IDs on creation.** `Entity` assigns `Id` in its constructor, so `Family.Create` sets `FamilyId = Id` on the family and `FamilyId = family.Id` on the Owner member in code before `SaveChanges`. The guard checks the `Family` entry itself like any `IFamilyOwned` row; its `FamilyId` is in the allowed set because it is an added `IFamilyRoot` whose `FamilyId` equals its `Id`, which the guard verifies.
- **Existing writers of `family_members`.** No production code creates members today (`FamilyMember.Create` has no callers; tests insert rows with raw SQL through `FamilyMemberDatabase`); nothing injects `IRepository<FamilyMember>`.
- **Filtered required navigation.** Both `Family` and `FamilyMember` carry the same `FamilyScope` filter. If EF Core still reports the required-navigation-with-query-filter warning (warnings are errors), the builder makes the `Members` relationship satisfy it without suppressing the warning globally, and records what was done in ADR-0014.

## Left to the builder

Folder and type names, lock key format, exact problem details text, the 64-character time zone cap, whether the time zone check sits in Domain or Application.

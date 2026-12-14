# Create a Family Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A verified parent creates a family and becomes its Owner; parents list and read their families; a central guard rejects writes of family-owned rows outside the caller's families.

**Architecture:** `Family` aggregate in Families with members inside; `IFamilyRoot` marker plus a `SaveChangesInterceptor` write guard in building blocks; Identity policy `VerifiedParent`; three minimal API endpoints under `/api/v1/families`.

**Tech Stack:** .NET 11, C# 15, EF Core 11 + Npgsql, Mediator, Ardalis.Specification, NUnit, Shouldly, NSubstitute, Testcontainers, ArchUnitNET.

**Spec:** `docs/superpowers/specs/2026-12-14-create-family-design.md`

## Global Constraints

- All `dotnet` commands run from `src/`. Read `.agents/rules/csharp.md`, `csharp-style.md`, `backend.md`, `tests.md` before writing C#; follow `src/.editorconfig`.
- Name 1 to 60 characters after trim; time zone accepted only when `TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) && zone.HasIanaId`; time zone input at most 64 characters.
- Problem types: `email-verification-required` (new), `parent-account-required` (existing, takes precedence).
- Routes: `POST /api/v1/families` (`VerifiedParent`), `GET /api/v1/families` and `GET /api/v1/families/{familyId:guid}` (`ParentAccount`). `Location: /api/v1/families/{id}`.
- Roles serialized as strings `Owner`, `Admin`.
- Logs carry family and parent IDs only; never family name, login, email.
- No commits (main checkout, owner policy). No new packages.
- Test names `Method_Outcome_WhenCondition`, `// Arrange`, `// Act`, `// Assert`.
- Host tests: `TestIssuer` profile properties are instance-wide and `email_verified` defaults to false when absent, so tests needing a verified parent set `host.Issuer.EmailVerified = true` (and `Email`, `GivenName`) before `CreateParent()`.

## Review Focus

- Whitespace-only or padded names (`"  "`, `" Smith "`): expect `400` for the first, stored `"Smith"` for the second. Test in Task 4 (domain) and Task 5 (host).
- Windows time zone ID (`"Pacific Standard Time"`) and wrong case (`"europe/berlin"`): expect `400` for the Windows ID; case behavior is whatever `TimeZoneInfo` does on Linux (case-sensitive), so the test pins `400` for `"Not/AZone"` and `201` for `"Europe/Berlin"` only. Task 4.
- Concurrent `POST` by one parent: exactly one family row, one `201` and one `409`. Task 5.
- A parent whose `IParentProfiles` entry is missing (unknown ID): listed with `login` and `email` `null`, not dropped, not `500`. Task 5 handler unit test.
- `GET /families/{id}` with a device token of the same family: refused (`403`, parent policy), not data. Task 5.

---

### Task 1: Write guard and transaction lock in building blocks

**Files:**
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Domain/IFamilyRoot.cs`
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Data/FamilyWriteGuard.cs`
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Data/TransactionLockExtensions.cs` (moved from Identity)
- Delete: `src/server/modules/identity/GameOver.Identity.Infrastructure/Data/TransactionLockExtensions.cs`
- Modify: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Bootstrap/BuildingBlocksInfrastructureBootstrap.cs` (register guard singleton in `AddBuildingBlocksInfrastructure`, add to `AddInterceptors` in `AddModuleDbContext`)
- Modify: `AdvisoryParentLock.cs`, `AdvisoryDeviceIdentityLock.cs` (use the moved extension; `using GameOver.BuildingBlocks.Infrastructure.Data`)
- Test: `src/tests/integration/GameOver.BuildingBlocks.IntegrationTests/FamilyWriteGuardTests.cs`
- Test model: `TestModel/TestGroup.cs` (`public sealed class TestGroup : AggregateRoot, IFamilyRoot` with `FamilyId == Id`, `static Create()`), add `DbSet<TestGroup> Groups` to `TestDbContext` (`ToTable("groups")`, `Id` `ValueGeneratedNever`), truncate `test.groups` in `DataTestBase.SetUpServices`.

**Interfaces:**
- Produces: `public interface IFamilyRoot : IFamilyOwned;` (namespace `GameOver.BuildingBlocks.Domain`).
- Produces: `public sealed class FamilyWriteGuard : SaveChangesInterceptor` (public like `AuditInterceptor`, because `Bootstrap` registers it as a framework-resolved concrete type).
- Produces: `public static class TransactionLockExtensions { extension(ModuleDbContext context) { public Task AcquireTransactionLock(string key, CancellationToken cancellationToken); } }` — same body as the Identity version.

- [ ] **Step 1: Write failing tests** in `FamilyWriteGuardTests : DataTestBase`, each saving through the keyed `IUnitOfWork` of the scope:
  - `SaveChanges_Throws_WhenAddedItemBelongsToOtherFamily` (scope of `FamilyId`, add `TestItem.Create("x", Guid.CreateVersion7())`, `Should.ThrowAsync<InvalidOperationException>`).
  - `SaveChanges_Throws_WhenCallerIsAnonymous` (`CreateAnonymousScope`, add item of `FamilyId`).
  - `SaveChanges_Throws_WhenModifiedItemBelongsToOtherFamily` (seed item of other family, load it in a scope of both families, then save in a scope of `FamilyId` only after attaching and `Rename`).
  - `SaveChanges_Throws_WhenFamilyIdIsChangedToOtherFamily` (load own item, set `FamilyId` through EF `Entry(item).Property(nameof(TestItem.FamilyId)).CurrentValue = other`).
  - `SaveChanges_Throws_WhenDeletedItemBelongsToOtherFamily` (attach a detached item of another family with `Remove`).
  - `SaveChanges_Saves_WhenItemBelongsToCallerFamily`.
  - `SaveChanges_Saves_WhenNewRootAndItsItemAreAddedTogether` (anonymous-free parent scope with no families: add `TestGroup.Create()` and `TestItem.Create("x", group.Id)`).
  - `SaveChanges_Throws_WhenItemOfNewFamilyIsAddedWithoutRoot`.
  - Exception message contains the entity type name and no GUID (`ShouldNotContain(otherFamily.ToString())`).
  - Seeding (`Seed`) runs in an anonymous scope today; change `Seed` to use `CreateScope(...)` of the seeded items' families, so it passes the guard.
- [ ] **Step 2:** Run `dotnet test --project tests/integration/GameOver.BuildingBlocks.IntegrationTests/GameOver.BuildingBlocks.IntegrationTests.csproj --filter FamilyWriteGuardTests`. Expected: refusal tests FAIL (nothing throws).
- [ ] **Step 3:** Implement `FamilyWriteGuard`: override `SavingChanges` and `SavingChangesAsync`; non-`ModuleDbContext` throws; allowed = `FamilyScopeIds` ∪ `FamilyId` of `Added` `IFamilyRoot` entries; check `Added`/`Deleted` current value, `Modified` original and current `FamilyId` (`entry.Property(nameof(IFamilyOwned.FamilyId)).OriginalValue`). Message factory `ForeignFamilyWrite(Type)`.
- [ ] **Step 4:** Move the lock extension; switch Identity callers. Run the full building blocks integration tests and `GameOver.Identity.UnitTests`. Expected: PASS (existing tests in `RepositoryTests`, `FamilyScopeTests`, `UnitOfWorkTests` may need their writes moved into scopes with matching families; fix the test setup, never the guard).

### Task 2: Architecture rules for `IFamilyRoot` and GUID keys

**Files:**
- Create: `src/tests/fitness/GameOver.ArchitectureTests/Code/CodeRules.EntityKeys.cs`, `EntityKeyRulesTests.cs`, `Fixtures/EntityKeyFixtures.cs`
- Modify: `Code/CodeRules.FamilyOwned.cs`, `FamilyOwnedRulesTests.cs`, `Fixtures/FamilyOwnedFixtures.cs`

**Interfaces:**
- Produces: `CodeRules.FamilyRootViolations(Architecture architecture, string namespaceRoot)`: a type implementing `GameOver.BuildingBlocks.Domain.IFamilyRoot` outside `{root}.Families.Domain` (fixtures use root `GameOver.FamilyOwnedFixtures` style; real root `GameOver`).
- Produces: `CodeRules.EntityBaseViolations(Architecture architecture, string namespaceRoot)`: a class in a module `Domain` namespace with a property named `Id` that does not derive from `GameOver.BuildingBlocks.Domain.Entity`.
- Produces: `CodeRules.DatabaseGeneratedKeyViolations(Architecture architecture)`: any call to `ValueGeneratedOnAdd`, `UseIdentityColumn`, `UseIdentityAlwaysColumn`, `UseIdentityByDefaultColumn`, `UseSerialColumn`, `UseHiLo`, `UseSequence`, `HasDefaultValueSql` (match by method name prefix with `(` or `<`, like `IgnoreQueryFilters`). Exclude types in `*.Data.Migrations` namespaces only if a real migration snapshot trips it; say so in a comment.

- [ ] **Step 1:** Fixtures: an `IFamilyRoot` in a non-Families `Domain` namespace (broken), one in `...Families.Domain` (clean); a Domain class with `Id` not deriving `Entity` (broken), one deriving it (clean), one with `Id` in `Application` (not checked); classes calling each banned EF method (broken, one per method, including a lambda and a generic overload), one calling `ValueGeneratedNever` (clean).
- [ ] **Step 2:** Tests per rule, following `FamilyOwnedRulesTests`: `..._ReturnsNone_WhenRealCodeIsScanned`, `..._ReportsOnlyBrokenFixtures_WhenFixturesAreScanned`, `..._Throws_WhenArchitectureHasNoTypes`. Run `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`; fixture tests FAIL before the rules exist.
- [ ] **Step 3:** Implement the three rules with the existing `CallViolations` helper. Run; expected PASS. If the real-code scan reports something, fix the production code, not the rule.

### Task 3: Identity policy `VerifiedParent`

**Files:**
- Modify: `src/server/modules/identity/GameOver.Identity.Contracts/Parents/ParentClaims.cs` (`ParentPolicies.VerifiedParent = "VerifiedParent"`, comment: a valid parent token whose account exists and whose email is verified)
- Modify: `GameOver.Identity.Api/Bootstrap/ParentAuthenticationBootstrap.cs` (policy: scheme, `CallerIdentityRequirement`, `RequireClaim(ParentId)`, `RequireClaim(EmailVerified, "true")`)
- Modify: `GameOver.Identity.Api/Parents/ParentAuthorizationResultHandler.cs` (second problem type when the failed `ClaimsAuthorizationRequirement` is `EmailVerified` and the parent-ID requirement did not fail)
- Modify: `src/tests/integration/GameOver.Host.IntegrationTests/Authorization/EndpointAuthorization.cs` (`Kinds`: `VerifiedParent` counts as parent)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/VerifiedParentPolicyTests.cs` with a probe `/test/verified-parent-only` added to `ParentTokenTestHost` (or the base, next to `MapParentOnly`)

- [ ] **Step 1: Failing tests:** `GetVerifiedParentOnly_ReturnsOk_WhenEmailIsVerified`; `..._ReturnsForbiddenEmailVerificationRequired_WhenEmailIsUnverified` (problem `type` equals `"email-verification-required"`); `..._ReturnsForbiddenEmailVerificationRequired_WhenVerificationClaimIsMissing` (userinfo without `email_verified`); `..._ReturnsForbiddenParentAccountRequired_WhenAccountIsMissing` (token of a subject never posted to `/parents`); `..._ReturnsUnauthorized_WhenTokenIsMissing`; `..._ReturnsUnauthorized_WhenDeviceTokenIsSent` (device token is not authenticated by `ParentBearer`, so `401`; assert what the existing parent-only probe returns for a device token and match it). Plus `EndpointAuthorization` unit-style case: an endpoint with only `VerifiedParent` is not a violation.
- [ ] **Step 2:** Run the new fixture. Expected: FAIL (policy unknown → `500`/exception).
- [ ] **Step 3:** Implement. Run the fixture and `EndpointAuthorizationTests`. Expected: PASS.

### Task 4: Family aggregate, persistence, migration

**Files:**
- Create: `src/server/modules/families/GameOver.Families.Domain/Families/Family.cs`, `FamilyRole.cs`
- Move: `GameOver.Families.Domain/Members/FamilyMember.cs` → `Families/FamilyMember.cs` (namespace `GameOver.Families.Domain.Families`), now `public sealed class FamilyMember : Entity, IFamilyOwned, IAuditable` with `Role`; `internal static FamilyMember Create(Guid familyId, Guid parentId, FamilyRole role)`, called only by `Family` (same assembly).
- Create: `GameOver.Families.Infrastructure/Data/FamilyConfiguration.cs`; modify `FamilyMemberConfiguration.cs` (role as string, `HasDefaultValue("Admin")` — not `HasDefaultValueSql`), `FamiliesDbContext.cs`
- Create: migration `AddFamilies` via `dotnet ef migrations add AddFamilies --project server/modules/families/GameOver.Families.Infrastructure --startup-project server/host/GameOver.Host --output-dir Data/Migrations` (check the exact command in `docs/operations/local-development.md` first)
- Create: `GameOver.Families.Application/Families/IFamilyCreationLock.cs`; `GameOver.Families.Infrastructure/Families/AdvisoryFamilyCreationLock.cs` (key `$"family-creation:{parentId:D}"`), registered in `FamiliesInfrastructureBootstrap` with `IRepository<Family>`/`IReadRepository<Family>` (follow how Identity registers `EfRepository<Parent, IdentityDbContext>`)
- Create: `GameOver.Families.Domain/Families/FamilyTimeZone.cs` (static `IsValid(string id)`), BCL only
- Modify: `src/tests/integration/GameOver.Host.IntegrationTests/Families/FamilyMemberDatabase.cs` (`Add` first runs `INSERT INTO families.families (id, family_id, name, time_zone, created_at, updated_at) VALUES (@family_id, @family_id, 'Test family', 'Etc/UTC', now(), now()) ON CONFLICT (id) DO NOTHING`; member insert sets `role` `'Admin'`)
- Test: `src/tests/unit/GameOver.Families.UnitTests/Families/FamilyTests.cs`, `FamilyTimeZoneTests.cs`; `src/tests/integration/GameOver.Host.IntegrationTests/Families/FamilyMembershipsTests.cs` (existing, must still pass)

**Interfaces:**
- Produces: `public enum FamilyRole { Owner, Admin }`.
- Produces: `public sealed class Family : AggregateRoot, IFamilyRoot, IAuditable` with `string Name`, `string TimeZone`, `Guid FamilyId`, `IReadOnlyList<FamilyMember> Members`, `CreatedAt`, `UpdatedAt`; `public const int NameMaxLength = 60;` `public const int TimeZoneMaxLength = 64;`
- Produces: `public union FamilyCreateResult(Family, ValidationError);` and `public static FamilyCreateResult Create(string name, string timeZone, Guid ownerParentId)`.
- Produces: `public interface IFamilyCreationLock { Task Acquire(Guid parentId, CancellationToken cancellationToken); }`.

- [ ] **Step 1: Failing unit tests:** `Create_ReturnsFamilyWithOwner_WhenInputIsValid` (one member, role `Owner`, member `FamilyId == family.Id == family.FamilyId`); `Create_TrimsName_WhenNameHasSurroundingSpaces` (`" Smith "` → `"Smith"`); `Create_ReturnsValidationError_WhenNameIsEmptyAfterTrim` (`"   "`); `Create_ReturnsValidationError_WhenNameIsLongerThan60` (61 `a`; 60 accepted); `Create_ReturnsValidationError_WhenTimeZoneIsUnknown` (`"Not/AZone"`); `..._WhenTimeZoneIsWindowsId` (`"Pacific Standard Time"`); `IsValid_ReturnsTrue_WhenIdIsIana` (`"Europe/Berlin"`, `"Etc/UTC"`, `"America/Argentina/Buenos_Aires"`).
- [ ] **Step 2:** Run `dotnet test --project tests/unit/GameOver.Families.UnitTests/GameOver.Families.UnitTests.csproj`. Expected: FAIL (types missing).
- [ ] **Step 3:** Implement domain, configuration (`families` table, `FamilyId` column, `Members` navigation with `AutoInclude`, FK on `family_id`, existing indexes kept), lock, registrations; generate the migration and read it (new table, new non-null `role` column with default `'Admin'`, FK). If EF reports the filtered-required-navigation warning, resolve it per the spec without global suppression.
- [ ] **Step 4:** Run Families unit tests and `FamilyMembershipsTests`, `FamilyScopeTests` in Host integration tests. Expected: PASS.

### Task 5: Use cases, contracts, endpoints

**Files:**
- Create: `src/shared/contracts/GameOver.Shared.Contracts/Families/CreateFamilyRequest.cs` (`[Required, StringLength(60)] Name`, `[Required, StringLength(64)] TimeZone`), `FamilyResponse.cs` (`FamilyResponse(Guid Id, string Name, string TimeZone, IReadOnlyList<FamilyMemberResponse> Members, IReadOnlyList<FamilyChildResponse> Children)`, `FamilyMemberResponse(Guid ParentId, string Role, string? Login, string? Email)`, `FamilyChildResponse(Guid Id, string DisplayName)`), `FamilySummaryResponse.cs` (`(Guid Id, string Name, string Role)`)
- Create: `GameOver.Families.Application/FamilyPolicies.cs` (`public static class FamilyPolicies { public const string ParentAccount = ParentPolicies.ParentAccount; public const string VerifiedParent = ParentPolicies.VerifiedParent; }`)
- Create: `GameOver.Families.Application/Families/CreateFamily/{CreateFamilyCommand,CreateFamilyHandler}.cs`, `Families/ListFamilies/{ListFamiliesQuery,ListFamiliesHandler,FamilySummariesOfParent}.cs`, `Families/GetFamily/{GetFamilyQuery,GetFamilyHandler,FamilyById}.cs`, `Families/Models/{FamilyModel,FamilyMemberModel,FamilySummaryModel}.cs`, `Families/FamilyMapper.cs` (Mapperly if it fits, otherwise hand-written)
- Create: `GameOver.Families.Api/Families/FamilyEndpoints.cs`; modify `Bootstrap/FamiliesModuleBootstrap.cs` (`AddValidation()`, `MapFamiliesEndpoints` maps the `/api/v1` group)
- Regenerate: `src/server/host/openapi/gameover-api-v1.json` (host build)
- Test: `src/tests/unit/GameOver.Families.UnitTests/Families/{CreateFamilyHandlerTests,GetFamilyHandlerTests}.cs`; `src/tests/integration/GameOver.Host.IntegrationTests/Families/FamilyEndpointsTests.cs` (host: `ParentTokenTestHost` if it maps production endpoints and exposes `CreateDevice`; otherwise a `FamiliesTestHost : TokenTestHost` and an entry in `.agents/rules/tests.md`)

**Interfaces:**
- Consumes: Task 1 lock extension, Task 3 policy, Task 4 domain and `IFamilyCreationLock`, existing `IFamilyMemberships.ListFamilyIdsOfParent`, `IParentProfiles.List`, `ICallerContext`.
- Produces: `public sealed record CreateFamilyCommand(string Name, string TimeZone) : ICommand<CreateFamilyResult>`; `public union CreateFamilyResult(FamilyModel, ValidationError, ConflictError)`.
- Produces: `public sealed record ListFamiliesQuery : IQuery<IReadOnlyList<FamilySummaryModel>>`; `public sealed record GetFamilyQuery(Guid FamilyId) : IQuery<GetFamilyResult>`; `public union GetFamilyResult(FamilyModel, NotFoundError)`.
- Produces: `FamilyModel(Guid Id, string Name, string TimeZone, IReadOnlyList<FamilyMemberModel> Members)`, `FamilyMemberModel(Guid ParentId, FamilyRole Role, string? Login, string? Email)`, `FamilySummaryModel(Guid Id, string Name, FamilyRole Role)`.

- [ ] **Step 1: Failing handler unit tests** (substitutes): `Handle_ReturnsConflict_WhenParentAlreadyHasFamily` (lock acquired before `ListFamilyIdsOfParent`, `Received.InOrder`); `Handle_AddsFamily_WhenParentHasNoFamily`; `Handle_ReturnsValidationError_WhenNameIsInvalid` (nothing added); `Handle_Throws_WhenCallerIsNotParent`. `GetFamilyHandler`: `Handle_ReturnsMembersWithNullProfile_WhenProfileIsMissing`; `Handle_ReturnsNotFound_WhenFamilyIsNotVisible`; profiles requested only for the family's member IDs.
- [ ] **Step 2: Failing host tests** in `FamilyEndpointsTests` (`[OneTimeSetUp]` host; fresh parents per test):
  - `PostFamilies_ReturnsCreatedWithOwner_WhenParentIsVerified` (status `201`, `Location` `/api/v1/families/{id}`, body name, time zone, one member with role `"Owner"`, login and email from the issuer).
  - `PostFamilies_ReturnsBadRequest_WhenNameIsInvalid` (`[TestCase("")]`, `[TestCase("   ")]`, 61 characters).
  - `PostFamilies_ReturnsBadRequest_WhenTimeZoneIsInvalid` (`"Not/AZone"`, `"Pacific Standard Time"`, 65 characters).
  - `PostFamilies_ReturnsForbidden_WhenEmailIsUnverified` (problem type `email-verification-required`; no family created: `GET /families` empty after verifying).
  - `PostFamilies_ReturnsConflict_WhenParentAlreadyHasFamily`.
  - `PostFamilies_CreatesOneFamily_WhenRequestsRace` (two parallel posts: statuses `{201, 409}`; `GET /families` has one item).
  - `PostFamilies_ReturnsUnauthorized_WhenDeviceTokenIsSent` (match the status the policy gives, see Task 3).
  - `GetFamilies_ReturnsOwnFamilyWithRole_WhenParentIsOwner`; `GetFamilies_ReturnsEmpty_WhenParentHasNoFamily`; `GetFamilies_ReturnsNoOtherFamily_WhenParentIsMemberOfAnother` (`AssertOtherFamilyParentSeesNone`).
  - `GetFamily_ReturnsMembersWithLoginAndEmail_WhenCallerIsMember`; `GetFamily_ReturnsNotFound_WhenParentIsOfOtherFamily` (`AssertNotFoundForOtherFamilyParent`); `GetFamily_ReturnsNotFound_WhenFamilyIsUnknown`; `GetFamily_IsRefused_WhenDeviceTokenOfSameFamilyIsSent` (not `200`); cross-family device: `AssertNotFoundForOtherFamilyDevice` is not applicable to a parent-only endpoint; assert the device is refused instead and note it in the test comment.
  - `PostFamilies_LogsNoNameLoginOrEmail_WhenFamilyIsCreated` (use a distinctive name, login, email; `LogTexts()` contain none).
- [ ] **Step 3:** Run both. Expected: FAIL (endpoints missing → `404`).
- [ ] **Step 4:** Implement handlers (create: caller from `ICallerContext` as `ParentCaller`, else `InvalidOperationException`; lock; `ListFamilyIdsOfParent` non-empty → `ConflictError`; `Family.Create`; `Add`; log `Creating family {FamilyId} for parent {ParentId}`), specifications, endpoints with exhaustive `switch` and `null` arm, `TypedResults.Problem(statusCode: 409)` for conflict and `TypedResults.ValidationProblem` for `ValidationError`.
- [ ] **Step 5:** Build the host (`dotnet build server.slnf`), confirm the OpenAPI diff adds only the three operations and schemas. Run Families unit tests, the new host fixture, `EndpointAuthorizationTests`, `OpenApiTests`. Expected: PASS.

### Task 6: Documentation, Bruno, scenarios, backlog

**Files:**
- Modify: `docs/architecture/decisions/0014-clean-architecture-modules.md` (update of 2026-12-14 in Family isolation: write guard, `IFamilyRoot`, no job opt-out yet; Building blocks table: `IFamilyRoot`, guard, lock extension; rule: entity keys GUID v7 in code; convention: `Api` names another module's policy through its own `Application` constant; Enforcement list: three new rules)
- Modify: `.agents/rules/backend.md` (family scope bullet: write guard and `IFamilyRoot`; new bullet: entity keys; endpoints bullet: policy constants via own `Application`; advisory locks bullet: `AcquireTransactionLock` in building blocks)
- Modify: `.agents/rules/tests.md` (`FamilyMemberDatabase.Add` also inserts the family; `TestGroup` in BuildingBlocks `TestModel`; new host if created)
- Modify: `docs/architecture/security-and-privacy.md` section 4 (replace the residual-risk bullet with the guard; `VerifiedParent` and `email-verification-required`), section 7 (family name and time zone in `families.families`; the name may contain a surname; never logged; deleted with the family)
- Modify: `docs/architecture/overview.md` section 7 only if `Family` key fields differ (they do not; leave it)
- Create: `bruno/Families/folder.yml` (bearer `{{parentAccessToken}}`, next `seq`), `create-family.yml`, `list-families.yml`, `get-family.yml` (`{{familyId}}` variable documented), docs blocks listing status codes like `create-parent.yml`
- Create: `docs/operations/test-scenarios/e2e/server/families.md` (`SRV-FAM-01` create and read, `-02` unverified gets `403`, `-03` second create `409`, `-04` another family `404`; status `Automated: <test name>` where the host test covers it against the API, else `Manual`)
- Modify: `docs/backlog/epics/E03-family.md` (status `In progress`, notes: decisions with links to ADR-0014 and security sections, not to `docs/superpowers/`)

- [ ] **Step 1:** Write the docs. No em-dashes, no hard wraps, no links to `docs/superpowers/`.
- [ ] **Step 2:** `dotnet csharpier check .` from `src/`. Expected: clean.

### Task 7: Definition of done

- [ ] `dotnet tool restore`; `dotnet csharpier format` on changed files, then `dotnet csharpier check .`
- [ ] `dotnet build GameOver.slnx` (no warnings)
- [ ] `dotnet test --solution server.slnf`; `dotnet test --solution windows.slnf`
- [ ] `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`
- [ ] `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj` (no findings)
- [ ] `git status` shows the regenerated OpenAPI document; report everything as-is.

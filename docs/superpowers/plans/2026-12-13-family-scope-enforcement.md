# Family Scope Enforcement Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every family-owned row in every module is filtered to the caller's families by default, the only bypass is one named method guarded by an architecture test, and a reusable test helper proves cross-family requests get `404`.

**Architecture:** `IFamilyOwned`, the caller context, a `ModuleDbContext` base class, the named EF Core query filter `FamilyScope`, and its opt-out live in the building blocks (approach A). The Families module stores memberships, resolves the caller after authorization in a middleware, and is the first user of the opt-out.

**Tech Stack:** .NET 11 / C# 15, ASP.NET Core minimal APIs, EF Core 11.0.1 named query filters, Npgsql, NUnit, Shouldly, NSubstitute, Testcontainers, ArchUnitNET.

**Spec:** `docs/superpowers/specs/2026-12-13-family-scope-enforcement-design.md`

## Global Constraints

- Follow `.agents/rules/csharp.md`, `csharp-style.md`, `backend.md`, `tests.md` and `.editorconfig`. Run every `dotnet` command from `src/`.
- Methods aim for 10 lines, at most two nested `if`s; services use explicit constructors and `private readonly` fields; no `Async` suffix; `CancellationToken cancellationToken` last.
- No reflection where a typed alternative exists (build the filter from a typed `Expression<Func<IFamilyOwned, bool>>`, not `MakeGenericMethod`).
- Logs carry only our IDs, never token values, emails, or names.
- Fail closed: an unset caller context means no families, never all families.
- No new package. No commit steps (owner policy); the owner commits.
- Tests: `Method_Outcome_WhenCondition`, `// Arrange`, `// Act`, `// Assert`.

## Review Focus

1. A request with no matched endpoint (404 route) or a probe pipeline that adds its own routing must not set the caller context twice. Expected: the middleware sets it only when an endpoint is matched; covered in Task 5 (`UseFamilyScope_LeavesContextAnonymous_WhenNoEndpointMatched`).
2. A `DbContext` created before the caller context is set (the middleware's own membership query creates `FamiliesDbContext` first) must still see the families set later. Expected: the filter reads the context at query time; covered in Task 2 (`FamilyScope_UsesFamiliesSetAfterContextCreation_WhenContextIsSetLate`).
3. Two parallel requests with different callers share one cached EF model. Expected: each sees only its families; covered in Task 2 (`FamilyScope_KeepsFamiliesPerScope_WhenScopesRunInParallel`).
4. A parent removed from a family keeps a valid token. Expected: the next request sees nothing; covered in Task 5 (`GetScopedItem_ReturnsNotFound_WhenMembershipWasRemoved`).
5. A parent token without an account (`POST /api/v1/parents` not yet called) on a family-scoped endpoint. Expected: no families; covered in Task 4 (`Resolve_SetsAnonymous_WhenNoCallerIdentity`) and Task 5 (`ParentAccount` policy refuses it before scope).

---

### Task 1: Caller context and family marker in building blocks

**Files:**
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Domain/IFamilyOwned.cs`
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Application/Callers/Caller.cs`, `ICallerContext.cs`, `ICallerContextWriter.cs`, `CallerContext.cs`
- Modify: `src/server/building-blocks/GameOver.BuildingBlocks.Application/Bootstrap/BuildingBlocksApplicationBootstrap.cs`
- Test: `src/tests/unit/GameOver.BuildingBlocks.UnitTests/Callers/CallerContextTests.cs`

**Interfaces:**
- Produces:
  - `public interface IFamilyOwned { Guid FamilyId { get; } }` (namespace `GameOver.BuildingBlocks.Domain`)
  - `public closed record Caller;` `public sealed record AnonymousCaller : Caller;` `public sealed record ParentCaller(Guid ParentId) : Caller;` `public sealed record DeviceCaller(Guid DeviceId) : Caller;` (namespace `GameOver.BuildingBlocks.Application.Callers`)
  - `public interface ICallerContext { Caller Caller { get; } IReadOnlyList<Guid> FamilyIds { get; } }`
  - `public interface ICallerContextWriter { void Set(Caller caller, IReadOnlyList<Guid> familyIds); }`
  - `internal sealed class CallerContext : ICallerContext, ICallerContextWriter` (starts `AnonymousCaller`, `[]`; second `Set` throws `InvalidOperationException`)
  - `services.AddCallerContext()` in the `extension(IServiceCollection services)` block: `TryAddScoped<CallerContext>()`, then `ICallerContext` and `ICallerContextWriter` resolve to that same scoped instance.

- [ ] **Step 1: Write failing tests** in `CallerContextTests`:
  - `Caller_IsAnonymous_WhenNotSet`: `Caller.ShouldBeOfType<AnonymousCaller>()`, `FamilyIds.ShouldBeEmpty()`.
  - `Set_ExposesCallerAndFamilies_WhenSetOnce`: set `ParentCaller(p)`, `[a, b]` and assert both.
  - `Set_Throws_WhenSetTwice`: `Should.Throw<InvalidOperationException>`.
  - `AddCallerContext_ResolvesOneInstancePerScope_WhenBothInterfacesAreRequested`: in one scope, writing through `ICallerContextWriter` is visible through `ICallerContext`; another scope stays anonymous.
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.BuildingBlocks.UnitTests/GameOver.BuildingBlocks.UnitTests.csproj`. Expected: compile failure (types missing).
- [ ] **Step 3: Implement** the types above. `Set` stores a copy of the IDs (`[.. familyIds]`).
- [ ] **Step 4: Run** the same command. Expected: PASS.

### Task 2: `ModuleDbContext`, the named filter, and the opt-out

**Files:**
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Persistence/ModuleDbContext.cs`
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Persistence/FamilyScope.cs`
- Modify: `.../Persistence/SnakeCaseModelCustomizer.cs` (rename to `ModuleModelCustomizer.cs`, class `ModuleModelCustomizer`; it now does both jobs)
- Modify: `.../Bootstrap/BuildingBlocksInfrastructureBootstrap.cs` (`AddModuleDbContext` constraint and `AddCallerContext()` call)
- Modify: every module context to derive from `ModuleDbContext`: `IdentityDbContext`, `FamiliesDbContext`, `DevicesDbContext`, `PoliciesDbContext`, `UsageDbContext`, `SecurityDbContext`, `NotificationsDbContext`
- Modify: `src/tests/integration/GameOver.BuildingBlocks.IntegrationTests/TestModel/TestDbContext.cs`, `TestItem.cs` (implements `IFamilyOwned`), `PersistenceTestBase.cs` (`CreateScope` sets the caller through `ICallerContextWriter` instead of `CurrentFamilyId`)
- Test: `src/tests/integration/GameOver.BuildingBlocks.IntegrationTests/FamilyScopeTests.cs`

**Interfaces:**
- Consumes: Task 1.
- Produces:
  - `public abstract class ModuleDbContext : DbContext` with `protected ModuleDbContext(DbContextOptions options, ICallerContext callerContext)` and `public IReadOnlyList<Guid> FamilyScopeIds => _callerContext.FamilyIds;`
  - `public static class FamilyScope` with `public const string FilterName = "FamilyScope";` and, in an `extension<T>(DbSet<T> set) where T : class, IFamilyOwned` block, `public IQueryable<T> AcrossFamilies()` that returns `set.IgnoreQueryFilters([FilterName])`. This is the only `IgnoreQueryFilters` call in server code.
  - `AddModuleDbContext<TContext>(string schema, string moduleKey) where TContext : ModuleDbContext`.

- [ ] **Step 1: Write failing tests** in `FamilyScopeTests : PersistenceTestBase` (seed items of families A and B through an anonymous scope, since filters do not affect inserts):
  - `FamilyScope_ReturnsNothing_WhenCallerIsAnonymous`
  - `FamilyScope_ReturnsOnlyOwnFamily_WhenCallerHasOneFamily`
  - `FamilyScope_ReturnsBothFamilies_WhenCallerHasTwoFamilies`
  - `FamilyScope_KeepsFamiliesPerScope_WhenScopesRunInParallel` (two scopes, `Task.WhenAll`, each sees only its family)
  - `FamilyScope_UsesFamiliesSetAfterContextCreation_WhenContextIsSetLate` (resolve the `TestDbContext` and run one query first, then `Set`, then query again: second query sees family A)
  - `AcrossFamilies_ReturnsAllFamilies_WhenCallerIsAnonymous`
  - `FamilyScope_AppliesToRepository_WhenSpecificationIsEvaluated` (through `IReadRepository<TestItem>`)
  - Existing persistence tests keep passing with the new `CreateScope`.
- [ ] **Step 2: Run** `dotnet test --project tests/integration/GameOver.BuildingBlocks.IntegrationTests/GameOver.BuildingBlocks.IntegrationTests.csproj`. Expected: compile failure.
- [ ] **Step 3: Implement.**
  - `ModuleModelCustomizer.Customize`: after the snake_case rewrite, for each entity type whose CLR type implements `IFamilyOwned` and that is not owned, set the named filter `FamilyScope.FilterName`. Build it from the typed expression `(IFamilyOwned entity) => ((ModuleDbContext)context).FamilyScopeIds.Contains(entity.FamilyId)` and rebind its parameter to a parameter of the entity CLR type (`ReplacingExpressionVisitor`). EF then parameterizes the context member per query.
  - Every module context: `internal sealed class XDbContext : ModuleDbContext` with constructor `(DbContextOptions<XDbContext> options, ICallerContext callerContext) : base(options, callerContext)`.
  - `TestDbContext`: drop `CurrentFamilyId` and its hand-written filter.
- [ ] **Step 4: Run** the BuildingBlocks integration tests, then `dotnet build server.slnf`. Expected: PASS, no warnings.
- [ ] **Step 5: Check migrations are unaffected:** `dotnet ef migrations has-pending-model-changes` for the Identity context (project `server/modules/identity/GameOver.Identity.Infrastructure`, startup `server/host/GameOver.Host`). Expected: no pending changes (query filters are not part of the snapshot).

### Task 3: Architecture rules and ADR-0014

**Files:**
- Modify: `src/tests/fitness/GameOver.ArchitectureTests/Code/CodeRules.QueryFilters.cs`
- Modify: `src/tests/fitness/GameOver.ArchitectureTests/Code/QueryFilterRulesTests.cs`
- Modify: `src/tests/fitness/GameOver.ArchitectureTests/Code/Fixtures/QueryFilterFixtures.cs`
- Modify: `src/tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj` (reference `GameOver.BuildingBlocks.Infrastructure` only if fixtures cannot see `FamilyScope` yet)
- Modify: `docs/architecture/decisions/0014-clean-architecture-modules.md`

**Interfaces:**
- Consumes: `FamilyScope.AcrossFamilies` from Task 2.
- Produces:
  - `IgnoreQueryFiltersViolations(Architecture)`: unchanged, except that calls made by members named `AcrossFamilies(...)` of the type `GameOver.BuildingBlocks.Infrastructure.Persistence.FamilyScope` (and its compiler-generated nested types) are exempt, matched by full name.
  - `public static IReadOnlyList<Violation> FamilyScopeOptOutViolations(Architecture architecture, string namespaceRoot)`: every type that calls `FamilyScope.AcrossFamilies` must reside in a namespace matching `^{root}\.(?!BuildingBlocks\.)[A-Za-z]+\.Infrastructure(\..+)?$`. Throws when the architecture has no types.

- [ ] **Step 1: Write failing tests and fixtures:**
  - Fixture `{QueryFilterRoot}.Specs.FamilyScope` with a method `AcrossFamilies` calling `IgnoreQueryFilters` stays a violation (the exemption is by full name). Add it to `_brokenFixtures`.
  - Fixtures under a new root, for example `GameOver.ArchitectureTests.OptOutFixtures`: `.Families.Application.ApplicationOptOutCaller`, `.Families.Api.ApiOptOutCaller`, `.Host.HostOptOutCaller` (all violations) and `.Families.Infrastructure.InfrastructureOptOutCaller` (allowed); each calls `AcrossFamilies()` on a `DbSet<T>` parameter.
  - Tests: `FamilyScopeOptOutViolations_ReturnsNone_WhenRealCodeIsScanned`, `FamilyScopeOptOutViolations_ReportsOnlyCallersOutsideInfrastructure_WhenFixturesAreScanned` (exact set), `FamilyScopeOptOutViolations_Throws_WhenArchitectureHasNoTypes`. `IgnoreQueryFiltersViolations_ReturnsNone_WhenRealCodeIsScanned` stays and now covers the exemption.
- [ ] **Step 2: Run** `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: new tests fail, and the real-code `IgnoreQueryFilters` test fails because of `FamilyScope`.
- [ ] **Step 3: Implement** the exemption and the new rule.
- [ ] **Step 4: Run** the same command. Expected: PASS.
- [ ] **Step 5: Update ADR-0014** with an "Update of 2026-12-13 (owner decision, E03-F01-S02)":
  - Building blocks rules: the one exception to "no domain concepts" is the family scope (`IFamilyOwned`, `ICallerContext` and the caller kinds, `ModuleDbContext`, the `FamilyScope` filter and opt-out). It is a cross-cutting security boundary, not domain behavior. The family concept itself stays in Families.
  - Table rows for `BuildingBlocks.Domain`, `.Application`, `.Infrastructure` list the new types.
  - Family isolation: the filter is applied by `AddModuleDbContext` to every `IFamilyOwned` entity, its values are read at query time, it fails closed, and `AcrossFamilies` is the only bypass, callable only from module `Infrastructure`. `FamilyMemberships` is the first caller. Replace the "first such job adds the exemption" sentence.
  - Enforcement: replace the `IgnoreQueryFilters` bullet with the two new rules.
  - "Open points resolved in E01-F01-S04", last bullet: note that E03-F01-S02 added the exemption.

### Task 4: Families membership and caller resolution

**Files:**
- Create: `src/server/modules/families/GameOver.Families.Domain/Members/FamilyMember.cs`
- Create: `src/server/modules/families/GameOver.Families.Application/Callers/CallerClaims.cs`, `ICallerResolver.cs`, `CallerResolver.cs`, `IFamilyMemberships.cs`
- Modify: `.../GameOver.Families.Application/Bootstrap/FamiliesApplicationBootstrap.cs`
- Create: `src/server/modules/families/GameOver.Families.Infrastructure/Members/FamilyMemberships.cs`, `Persistence/FamilyMemberConfiguration.cs`
- Modify: `.../Persistence/FamiliesDbContext.cs`, `.../Bootstrap/FamiliesInfrastructureBootstrap.cs`
- Create: migration `AddFamilyMembers` in `.../Persistence/Migrations/` (generated with `dotnet ef migrations add AddFamilyMembers`)
- Test: `src/tests/unit/GameOver.Families.UnitTests/Callers/CallerResolverTests.cs`; `src/tests/integration/GameOver.Host.IntegrationTests/Families/FamilyMembershipsTests.cs`

**Interfaces:**
- Consumes: Tasks 1 and 2.
- Produces:
  - `public sealed class FamilyMember : AggregateRoot, IFamilyOwned, IAuditable` with `FamilyId`, `ParentId`, `CreatedAt`, `UpdatedAt` and `public static FamilyMember Create(Guid familyId, Guid parentId)`. An aggregate root for now; E03-F01-S01 may move it under `Family`.
  - Table `families.family_members`: `id`, `family_id`, `parent_id`, `created_at`, `updated_at`; unique index (`family_id`, `parent_id`); index `parent_id`; no foreign keys.
  - `public interface IFamilyMemberships { Task<IReadOnlyList<Guid>> ListFamilyIdsOfParent(Guid parentId, CancellationToken cancellationToken); }`, implemented by `internal sealed class FamilyMemberships` with `_context.Set<FamilyMember>().AcrossFamilies()`, no tracking.
  - `public sealed record CallerClaims(Guid? ParentId, Guid? DeviceId, Guid? DeviceFamilyId);`
  - `public interface ICallerResolver { Task Resolve(CallerClaims claims, CancellationToken cancellationToken); }`, implemented by `internal sealed class CallerResolver(IFamilyMemberships, ICallerContextWriter, ILogger<CallerResolver>)` with an explicit constructor. It always calls `Set` exactly once.
  - `AddFamiliesApplication()` registers `ICallerResolver`; `AddFamiliesInfrastructure()` registers `IFamilyMemberships`. Both scoped.
  - `GameOver.Families.Application.csproj` gets a `ProjectReference` to `GameOver.Identity.Contracts` (allowed for Application; `Families.Api` uses it transitively in Task 5). It also gets `stbychkov.AutoLoggerMessage` with `PrivateAssets="all"` if it lacks it.

- [ ] **Step 1: Write failing unit tests** (`CallerResolverTests`, NSubstitute for `IFamilyMemberships` and `ICallerContextWriter`):
  - `Resolve_SetsAnonymous_WhenNoCallerIdentity`: `Set(AnonymousCaller, [])`, memberships not called.
  - `Resolve_SetsParentWithNoFamilies_WhenParentHasNoMembership`
  - `Resolve_SetsParentWithFamilies_WhenParentIsMemberOfTwoFamilies` (`[a, b]`)
  - `Resolve_SetsDeviceWithItsFamily_WhenDeviceHasFamily`: `Set(DeviceCaller(d), [f])`, memberships not called.
  - `Resolve_SetsAnonymousAndLogsWarning_WhenDeviceHasNoFamily`
  - `Resolve_SetsAnonymousAndLogsWarning_WhenBothParentAndDeviceArePresent` (memberships not called; log contains no ID other than ours)
- [ ] **Step 2: Write failing integration tests** (`FamilyMembershipsTests` in Host.IntegrationTests, on a `MigratedDatabase` with the production host; seed rows with SQL in `families.family_members`, using a `FamilyMemberDatabase` helper next to `ParentDatabase`):
  - `ListFamilyIdsOfParent_ReturnsAllFamilies_WhenParentIsMemberOfTwoFamilies` (resolved from an anonymous scope, so it proves the opt-out)
  - `ListFamilyIdsOfParent_ReturnsEmpty_WhenParentIsUnknown`
  - `Migrate_CreatesUniqueMembership_WhenSameParentIsAddedTwice` (second insert fails with unique violation `23505`)
- [ ] **Step 3: Run** both test projects. Expected: compile failure.
- [ ] **Step 4: Implement** the types, configuration, and migration. Review the generated migration: new table only, no logic.
- [ ] **Step 5: Run** both test projects. Expected: PASS.

### Task 5: Middleware, host wiring, and the cross-family helper

**Files:**
- Create: `src/server/modules/families/GameOver.Families.Api/Callers/FamilyScopeMiddleware.cs`
- Modify: `src/server/modules/families/GameOver.Families.Api/Bootstrap/FamiliesModuleBootstrap.cs` (`extension(IApplicationBuilder app) { public IApplicationBuilder UseFamilyScope() }`)
- Modify: `src/server/host/GameOver.Host/Program.cs` (`app.UseFamilyScope();` right after `app.UseAuthorization();`)
- Modify: `src/tests/integration/GameOver.Host.IntegrationTests/ProbeStartupFilter.cs` (`app.UseFamilyScope()` after its `UseAuthorization()`)
- Modify: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/TokenTestHost.cs` and `Identity/Devices/DeviceTokenTestHost.cs` (move `Pair`, `Unpair`, the RSA key, and the fake `IMachineIdentities` registration into the base, so every token host can create devices; add `CreateParent`)
- Create: `src/tests/integration/GameOver.Host.IntegrationTests/Families/FamilyMemberDatabase.cs`, `CrossFamily.cs`, `ScopeTest/ScopedItem.cs`, `ScopeTest/ScopeTestDbContext.cs`, `FamilyScopeTestHost.cs`, `FamilyScopeTests.cs`

**Interfaces:**
- Consumes: Tasks 1, 2, 4; `principal.ParentId`, `principal.DeviceId`, `principal.DeviceFamilyId` from Identity Contracts; `TestIssuer.Issue`, `TestIssuer.IssueDevice`.
- Produces:
  - `FamilyScopeMiddleware` (conventional middleware): when `context.GetEndpoint()` is null it calls `next` without resolving. Otherwise it builds `CallerClaims` from the principal, awaits `ICallerResolver.Resolve(claims, context.RequestAborted)`, then calls `next`.
  - `TokenTestHost`: `Task<TestParent> CreateParent()` (issues a token for a fresh subject, `POST /api/v1/parents`, returns `TestParent(Guid ParentId, string Token)`), `Task<TestDevice> CreateDevice(Guid familyId)` (pairs and returns `TestDevice(Guid DeviceId, string Token)`).
  - `FamilyMemberDatabase` (static, SQL on `families.family_members`): `Add(string connectionString, Guid familyId, Guid parentId)`, `Remove(string connectionString, Guid familyId, Guid parentId)`.
  - `CrossFamily`, an `extension(TokenTestHost host)` block. Each method sends a fresh `HttpRequestMessage` with its own `Authorization` header and never changes `host.Client` defaults:
    - `Task AssertNotFoundForOtherFamilyParent(Func<HttpRequestMessage> request)`: creates a parent who is a member of a new, unrelated family, sends the request, asserts `404`.
    - `Task AssertNotFoundForOtherFamilyDevice(Func<HttpRequestMessage> request)`: pairs a device of a new family, asserts `404`.
    - `Task AssertOtherFamilyParentSeesNone(Func<HttpRequestMessage> request, IEnumerable<Guid> ownRowIds)`: asserts `200` and that the body contains none of the IDs (`D` format).
  - `FamilyScopeTestHost : TokenTestHost` registers `ScopeTestDbContext : ModuleDbContext` (schema `scope_test`) with `AddModuleDbContext`, creates its tables with `IRelationalDatabaseCreator.CreateTablesAsync`, and maps the probes:
    - `GET /test/scoped-items/{id}` (`ParentAccount`): returns `200` with the item, or `404` when the filtered lookup is null.
    - `GET /test/scoped-items` (`ParentAccount`): returns the list.
    - `GET /test/device/scoped-items/{id}` (`DeviceToken`): `200` or `404`.
    - `Task<Guid> SeedItem(Guid familyId)` inserts through an anonymous scope.

- [ ] **Step 1: Write failing tests** in `FamilyScopeTests` (one host per fixture, `[OneTimeSetUp]`, fresh random IDs per test):
  - `GetScopedItem_ReturnsItem_WhenParentIsMember`
  - `GetScopedItem_ReturnsNotFound_WhenParentIsMemberOfOtherFamily` (through `AssertNotFoundForOtherFamilyParent`)
  - `GetScopedItem_ReturnsNotFound_WhenParentHasNoMembership`
  - `GetScopedItem_ReturnsNotFound_WhenMembershipWasRemoved` (same token: `200`, remove row, `404`)
  - `GetScopedItems_ExcludesOtherFamilies_WhenParentIsMemberOfOneFamily` (through `AssertOtherFamilyParentSeesNone`)
  - `GetScopedItems_ReturnsBothFamilies_WhenParentIsMemberOfTwoFamilies`
  - `GetDeviceScopedItem_ReturnsItem_WhenDeviceBelongsToFamily`
  - `GetDeviceScopedItem_ReturnsNotFound_WhenDeviceBelongsToOtherFamily` (through `AssertNotFoundForOtherFamilyDevice`)
  - `GetScopedItem_ReturnsNotFound_WhenRouteIsUnknown` (an unmatched path gets `404` and no exception: the middleware does not resolve)
  - Existing parent, device, and endpoint authorization tests stay green unchanged.
- [ ] **Step 2: Run** `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj`. Expected: the new tests fail.
- [ ] **Step 3: Implement** the middleware, wiring, helpers, and probe host.
- [ ] **Step 4: Run** the Host integration tests. Expected: PASS, including `EndpointAuthorizationTests`.

### Task 6: Documentation and definition of done

**Files:**
- Modify: `.agents/rules/backend.md` (Family scope bullet: family-owned entities implement `IFamilyOwned` and their module context derives from `ModuleDbContext`, and the filter is automatic. Read the family from `ICallerContext`. A filtered lookup by ID answers `404`. Every family-scoped endpoint has a test through `CrossFamily`. `AcrossFamilies` only in module `Infrastructure`, with a reason.)
- Modify: `.agents/rules/tests.md` (list `CrossFamily`, `FamilyScopeTestHost`, `FamilyMemberDatabase`, and the moved `Pair`/`CreateParent`/`CreateDevice` on `TokenTestHost`; update the `PersistenceTestBase` line)
- Modify: `docs/architecture/security-and-privacy.md` section 4 (how scope is resolved per request after authorization: parents from membership without a cache, devices from the registry row; fail closed; the single opt-out)
- Modify: `docs/backlog/epics/E03-family.md` (S02 status `Done` after the owner's review, otherwise `In progress`; notes with links to the design and plan, the decisions, and the write guard deferred to S01)

- [ ] **Step 1:** Update the documents above. Markdown without hard wraps and without em-dashes.
- [ ] **Step 2:** Format: `dotnet csharpier format <changed paths>`, then `dotnet csharpier check .`. Expected: no changes reported.
- [ ] **Step 3:** `dotnet build GameOver.slnx`. Expected: no warnings or errors. Check that `src/server/host/openapi/gameover-api-v1.json` is unchanged (no public endpoint).
- [ ] **Step 4:** `dotnet test --solution server.slnf` and `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: PASS.
- [ ] **Step 5:** `dotnet test --solution windows.slnf`. Expected: PASS (unchanged area, run for the full definition of done).
- [ ] **Step 6:** Inspection gate: `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings or errors.

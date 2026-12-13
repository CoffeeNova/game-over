# Family scope enforcement: design

Story: [E03-F01-S02](../../backlog/epics/E03-family.md#e03-f01-s02-family-scope-enforcement). Architecture: [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md) Family isolation, [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md), [security-and-privacy](../../architecture/security-and-privacy.md) section 4. Builds on [E02-F05-S06](2026-12-10-parent-tokens-design.md) and [E02-F05-S04](2026-12-13-device-tokens-design.md).

Revises an uncommitted draft of 2026-12-09. The owner's choices from that draft stand (approach A, a minimal membership table in this story); only the authentication parts were rewritten for the token handling that E02-F05-S06 and E02-F05-S04 built (owner decision of 2026-12-13).

## Intent

The central guard against cross-family access, built before the first family-scoped endpoint (E03-F01-S01 onward). Every later module gets family isolation without writing filter code, and every later endpoint proves it with one reusable test helper. A parent of family A must never read or change data of family B; a device must never leave its own family.

## Goals

- A request context exposes the caller (parent or device), its ID, and its family IDs, resolved from the authenticated principal and checked against current data.
- EF Core global query filters restrict every family-owned entity in every module to the caller's families, applied centrally.
- Opting out of the filter is possible only through one explicit, named method, enforced by an architecture test.
- A reusable integration test helper runs a request as a member of another family and asserts `404`; `backend.md` requires it for every family-scoped endpoint.

## Non-goals

- `Family` entity, family creation, roles, invitations (E03-F01-S01, E03-F03).
- Authorization handlers by role (Owner versus Admin). Added with the first endpoint that needs them.
- Isolation of devices within one family (residual risk already recorded in security section 4: every device endpoint tests device A against device B).
- Checking the family of written rows (an `Add` with a foreign `FamilyId`). Query filters do not cover writes; handlers take the family ID from the caller context. A write guard is left for a later story if the owner wants one (see Open questions).
- SignalR hub scope checks (E11-F01).

## Anti-goals

- Fail open: any path where a missing or broken caller context returns data of all families.
- A module that has to remember to add the filter.
- A second way around the filter that the architecture test does not see.
- Trusting a family value from a token without the registry or membership check.

## Constraints

- ADR-0014 layering: `Domain` sees only `BuildingBlocks.Domain`; `Application` has no EF or ASP.NET Core; `Api` uses `Infrastructure` only from `Bootstrap`; modules call each other only through `Contracts`.
- `IgnoreQueryFilters` is banned in all server code today. E01-F01-S04 left the exemption to "the story of the first cross-family job"; this story is the first one that needs it (owner decision of 2026-12-13), so it updates ADR-0014 for this case only.
- No default authentication scheme (E02-F05-S04): `HttpContext.User` is empty until the authorization middleware has authenticated with the endpoint's policy scheme. The caller can be resolved only after `UseAuthorization()`.
- The caller identities exist: `principal.ParentId` (from the `GameOver.Parent` identity, present only when the parent account exists) and `principal.DeviceId` / `principal.DeviceFamilyId` (from the `GameOver.Device` identity, values from the registry row in `identity.device_identities`, already checked against the token's family on every request).
- EF Core 10 and later support named query filters and ignoring one filter by name ([query filters](https://learn.microsoft.com/en-us/ef/core/querying/filters)); the solution uses EF Core 11.0.1.
- Security-sensitive code needs negative and cross-family tests (`AGENTS.md`).
- Migrations are expand/contract; new table only, no logic in the database.

## Approaches

| Option | Summary | Trade-off |
|---|---|---|
| **A. Family scope as technical tenancy in building blocks (chosen)** | `IFamilyOwned` in `BuildingBlocks.Domain`, `ICallerContext` in `BuildingBlocks.Application`, the filter applied by `AddModuleDbContext` to every `IFamilyOwned` entity; the Families module resolves the caller | Central and impossible to forget; needs an explicit ADR-0014 exception to "no domain concepts in building blocks" |
| B. Same, with neutral names (`ITenantOwned`, `TenantId`) | Building blocks stay formally free of "family" | Code and docs (ADR-0014, `backend.md`: `FamilyId`) would use different words |
| C. Each module declares its own filter | No building-block exception | Not central; duplication; needs another architecture rule "every `FamilyId` entity has a filter" |

The owner chose A (2026-12-09, confirmed 2026-12-13).

## Design

### Building blocks

- `BuildingBlocks.Domain`: `public interface IFamilyOwned { Guid FamilyId { get; } }`. Every family-owned entity implements it.
- `BuildingBlocks.Application`:
  - `ICallerContext`: read-only view of the current caller: `Caller` (a `union` or `closed` hierarchy of `AnonymousCaller`, `ParentCaller(Guid ParentId)`, `DeviceCaller(Guid DeviceId)`) and `IReadOnlyList<Guid> FamilyIds` (verified families; empty for anonymous callers).
  - The scoped implementation starts empty (anonymous, no families) and is set once per request by the resolver. A second set throws (programmer error).
- `BuildingBlocks.Infrastructure`:
  - `AddModuleDbContext` applies a named query filter (`FamilyScope`) to every entity type that implements `IFamilyOwned`: `entity => familyIds.Contains(entity.FamilyId)`, where `familyIds` is read from `ICallerContext` at query time, never cached in the model. Applied in the model customizer next to the snake_case rewrite. An empty list matches nothing (fail closed).
  - EF caches one model per `DbContext` type and parameterizes only members of the context instance, so the filter expression references a member of the context. Architect's call: a building-block base class (for example `ModuleDbContext`) takes `ICallerContext` and exposes the caller's family IDs; `AddModuleDbContext` constrains `TContext` to it, so a module cannot forget it (compile error). Each module `DbContext` changes its base class and constructor once and adds no filter code. The existing module contexts are migrated in this story.
  - The named opt-out: one method (name left to the builder, for example `FamilyScope.AcrossFamilies<T>(DbSet<T>)`) that calls `IgnoreQueryFilters([FamilyScope])` for the named filter only. It is the only server code allowed to call `IgnoreQueryFilters`.
  - Commands without an HTTP request (`migrate`, `cleanup`) get the empty context, so family-owned rows are invisible to them unless they use the opt-out.
- `identity.device_identities` keeps its `family_id` but does not implement `IFamilyOwned`: it is data about the identity, read before any caller exists (ADR-0024 Implementation).

### Families module

- `Families.Domain`: `FamilyMember : Entity, IFamilyOwned` with `FamilyId`, `ParentId`, `CreatedAt` (`IAuditable`). Minimal for this story (owner decision); E03-F01-S01 adds `Family`, roles, and the create flow, and may make `FamilyMember` a child of the `Family` aggregate.
- The module skeleton exists and is wired: `FamiliesDbContext` (schema `families`) registered through `AddModuleDbContext` with an empty `Initial` migration; `AuditInterceptor` already fills `IAuditable` timestamps.
- `Families.Infrastructure`: table `families.family_members` (`id`, `family_id`, `parent_id`, `created_at`, `updated_at`), unique index on (`family_id`, `parent_id`), index on `parent_id`. No foreign key to Identity (cross-module, by ID only). One migration.
- `Families.Application`: port `IFamilyMemberships` (`ListFamilyIdsOfParent(parentId, cancellationToken)`), and `CallerResolver`, which turns the caller IDs read from the principal into the verified `Caller` plus family IDs and sets the caller context.
- `Families.Infrastructure`: `FamilyMemberships` implements the port with the named opt-out. This is the exemption: looking up which families a parent belongs to must read across families, otherwise resolving the scope would depend on itself.
- `Families.Api`: middleware (`UseFamilyScope()`, called by the host right after `UseAuthorization()`) reads the caller from the principal through the Identity `Contracts` extensions (`ParentId`, `DeviceId`, `DeviceFamilyId`), calls `CallerResolver`, and sets the context before the endpoint runs. `Families.Api` references `GameOver.Identity.Contracts` only. The middleware runs only for requests that passed authorization (a refused request never reaches it).

### Caller resolution rules

- No caller identity on the principal (anonymous endpoint, or a parent token without an account): anonymous, no families. Today the only anonymous endpoints are the health checks; an endpoint without a parent or device policy sees no family-owned rows, by design (fail closed).
- Parent (`principal.ParentId` present): families are the current `family_members` rows of that parent, read on every request, no cache. Parent tokens carry no family claim (ADR-0024), so a parent who joins or leaves a family sees the change on the next request.
- Device (`principal.DeviceId` and `principal.DeviceFamilyId` present): the one family from the `GameOver.Device` identity. That value already comes from the registry row, which E02-F05-S04 checks against the token's family on every request, so the resolver adds no second query.
- A principal with both a parent and a device identity cannot pass any policy (endpoint authorization test, E02-F05-S04); if it reaches the resolver anyway, it is anonymous with a warning log (programmer error), never a merge of both.
- A device identity without a family ID: anonymous, warning log. Logs carry only our IDs, never token values.

### Cross-family test helper

- Lives in `GameOver.Host.IntegrationTests`, next to the token test hosts. It signs real tokens with the existing `TestIssuer` (no test authentication scheme), creates the parent account through `POST /api/v1/parents`, and seeds membership rows in `families.family_members`.
- Shape, for example: `await crossFamily.AssertNotFoundForOtherFamily(request)`: creates a second family with a member parent, sends the request with that parent's token, asserts `404`. A device variant pairs a device of another family through the existing fake machine identity provider and asserts `404`, for device endpoints of E04 and later.
- Contract (architect's call): the helper targets requests that address one family-owned resource by ID (read, change, delete). A filtered lookup returns nothing, and the endpoint maps that to `404`, the same response as a missing ID, so the caller learns nothing about other families. `backend.md` states this mapping. List endpoints are covered by a second assertion of the helper: the response contains none of the other family's rows.
- Proven by a test-only family-owned entity, `DbContext`, and endpoint registered in the test host: own member `200`; member of another family `404`; a parent without membership `404`; a device of another family `404`; the same parent loses access on the next request after its membership row is deleted, with the same token.
- `backend.md` gets a rule: every family-scoped endpoint has a test using the helper. `tests.md` lists the helper.

### Architecture tests (ADR-0014 update)

- `IgnoreQueryFilters` (any overload, EF Core or Ardalis) may be called only inside the named opt-out method in `BuildingBlocks.Infrastructure`, matched by full type and method name; the opt-out itself uses only the overload that names `FamilyScope`. Fixture: a call anywhere else still fails. `RestrictedSpecificationEvaluator` stays, so specifications cannot bypass the filter. The rule scans server assemblies only, as today; the test model in `BuildingBlocks.IntegrationTests` is not affected.
- The named opt-out may be called only from types in a `GameOver.<Module>.Infrastructure` namespace. Fixtures: a call from `Application`, `Api`, or the host fails.
- ADR-0014 records: the family-scope exception to "no domain concepts in building blocks" (family isolation is a cross-cutting security boundary, not domain behavior), the named filter, the opt-out and its rules, and that `FamilyMemberships` is the first caller. The note "the story of the first cross-family job adds the exemption" is replaced.

## Tests (acceptance checks)

| Check | Kind |
|---|---|
| Caller resolution: anonymous; parent with 0, 1, 2 families; device with family; device without family; both identities present | Unit (`Families.UnitTests`) |
| Caller context: starts empty; second set throws | Unit (`BuildingBlocks.UnitTests`) |
| Filter applied to every `IFamilyOwned` entity by `AddModuleDbContext`; empty context reads nothing; context with family A reads only A; context with A and B reads both; two contexts in parallel scopes keep their own families; a context set after the `DbContext` was created is honored | Integration (`BuildingBlocks.IntegrationTests`) |
| Opt-out reads all families and keeps other filters | Integration (`BuildingBlocks.IntegrationTests`) |
| `FamilyMemberships` finds the families of a parent across families, nothing for an unknown parent | Integration (`Families.IntegrationTests`) |
| Full request with real test tokens: own member `200`; other-family parent `404`; parent without membership `404`; device of another family `404`; membership removed loses access on the next request with the same token; parent token without account sees nothing | Integration (`Host.IntegrationTests`, through the helper) |
| Endpoint authorization test unchanged and still green | Integration (`Host.IntegrationTests`) |
| `IgnoreQueryFilters` outside the opt-out fails; opt-out called outside `Infrastructure` fails; real code passes | Architecture tests with fixtures |

The `FamilyMemberships` tests live in `Host.IntegrationTests` because the Families integration project does not exist. "Parent token without account" is covered by the resolver unit test plus the existing `ParentAccount` policy tests.

## Docs to update

- ADR-0014 (see above), `backend.md` (filter is automatic through `IFamilyOwned`; helper required; opt-out rules), `tests.md` (helper), `security-and-privacy.md` section 4 (how scope is resolved, fail closed), E03 backlog story notes and status.
- No public endpoint, so no OpenAPI or Bruno change. No new user flow, so no e2e scenario change. No new kind of child data, no cost impact, no new package expected.

## Open questions

None. Resolved on 2026-12-13 (owner): a write guard (a `SaveChanges` interceptor refusing an added or modified `IFamilyOwned` row whose `FamilyId` is not in the caller's families) is out of scope; it is decided with E03-F01-S01, which creates a family that is not yet in the caller's families. The owner also confirmed approach A after reviewing why the layer rules leave the building blocks as the only central place.

## Left to the builder

- Exact type and method names, the `union` versus `closed` shape of `Caller`, and the expression the customizer builds against the base class member (must be read at query time and verified by the parallel-scope test).
- How the test host gets the family-scope middleware into its probe pipeline (`ProbeStartupFilter` adds its own `UseAuthorization()` after the host pipeline).

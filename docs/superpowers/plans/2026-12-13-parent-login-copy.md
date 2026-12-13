# Parent login copy Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Identity keeps a copy of the parent's login (for now the OIDC `given_name`), returns it from the parent endpoints, and exposes login and verified email by parent ID to other modules.

**Architecture:** Parent authentication (`IdentifyParent`) takes `given_name` from the token or from the userinfo answer it already fetched and adds the internal claim `gameover_given_name`; `POST /api/v1/parents` stores it on the `Parent` aggregate like the email copy. No extra provider call, no stored token. A new query lists parent profiles; `GET /api/v1/parents/me` and the new Contracts interface `IParentProfiles` use it.

**Tech Stack:** .NET 11, ASP.NET Core minimal APIs, EF Core with Npgsql, Mediator, NUnit, Shouldly, Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-13-parent-login-copy-design.md`

## Global Constraints

- Login = OIDC claim `given_name` only; trimmed; empty or whitespace means missing; longer than 200 characters is cut to 200.
- A missing login keeps the last stored copy; a different login replaces it.
- The login never appears in logs; log lines carry the parent ID only.
- The login comes only from data authentication already has: the token's `given_name`, otherwise the `given_name` of the userinfo answer authentication fetched. No extra userinfo call, no `SaveToken`, no Zitadel Action.
- The internal claim `gameover_given_name` is in `ParentClaims.All`, so a token's own copy is removed.
- Migration is additive: nullable `login` `varchar(200)` on `identity.parents`.
- `/api/v1` changes are additive (`login` response field); regenerate and commit `src/server/host/openapi/gameover-api-v1.json`.
- All `dotnet` commands run from `src/`. Follow `.agents/rules/csharp.md`, `csharp-style.md`, `backend.md`, `tests.md`.

## Review Focus

- Token answers the email alone and has no `given_name`: no userinfo call, no login stored, existing login kept. Task 3.
- A forged `gameover_given_name` in the token must not reach the login. Task 3.
- `given_name` that is a JSON non-string (number, array) in the token or userinfo counts as missing, not a 500. Task 3.
- A `given_name` of only spaces does not erase a stored login. Task 1.
- `IParentProfiles.List` with an empty list or duplicate IDs returns an empty list or one entry per parent. Task 4.

---

### Task 1: Login on the Parent aggregate

**Files:**
- Create: `src/server/modules/identity/GameOver.Identity.Domain/Parents/ParentLogin.cs`
- Modify: `src/server/modules/identity/GameOver.Identity.Domain/Parents/Parent.cs`
- Test: `src/tests/unit/GameOver.Identity.UnitTests/Parents/ParentTests.cs`

**Interfaces:**
- Produces: `public static class ParentLogin { public const int MaxLength = 200; public static string? Normalize(string? value); }`; `Parent.Login` (`string?`, private set); `Parent.Create(string issuer, string subject, string? verifiedEmail, string? login, DateTimeOffset now)` (stores `ParentLogin.Normalize(login)`); `public bool Parent.UpdateLogin(string? login)` (normalizes, returns whether it changed).

- [ ] **Step 1: Write failing unit tests** in `ParentTests` (update existing `Create` calls with a `login` argument):
  - `Create_StoresNormalizedLogin_WhenLoginHasSurroundingSpaces`: `"  Pat  "` → `parent.Login == "Pat"`.
  - `UpdateLogin_ReplacesLogin_WhenNewLoginDiffers`: `"Pat"` then `"Sam"` → `true`, `"Sam"`.
  - `UpdateLogin_KeepsLogin_WhenNoNewLogin` with `[TestCase(null)] [TestCase("")] [TestCase("   ")] [TestCase("Pat")]` → `false`, `"Pat"`.
  - `UpdateLogin_CutsLogin_WhenLongerThanLimit`: `new string('a', 250)` → `Login.Length == 200`.
  - `ToString_OmitsLogin`: `parent.ToString()` is `$"Parent {parent.Id}"` for a parent with login `"Pat"`.
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Identity.UnitTests/GameOver.Identity.UnitTests.csproj` → compile failure on `Login`/`UpdateLogin`.
- [ ] **Step 3: Implement** `ParentLogin` and the `Parent` members. Update every caller of `Parent.Create` (`CreateParentHandler` passes `null` until Task 3).
- [ ] **Step 4: Run** the unit tests → pass.

### Task 2: Column and migration

**Files:**
- Modify: `src/server/modules/identity/GameOver.Identity.Infrastructure/Data/Configurations/ParentConfiguration.cs`
- Create: migration `AddParentLogin` in `src/server/modules/identity/GameOver.Identity.Infrastructure/Data/Migrations/` (plus the updated model snapshot)

**Interfaces:**
- Consumes: `Parent.Login`, `ParentLogin.MaxLength` (Task 1).

- [ ] **Step 1: Map** `builder.Property(parent => parent.Login).HasMaxLength(ParentLogin.MaxLength);`
- [ ] **Step 2: Generate** with `dotnet ef migrations add AddParentLogin --project server/modules/identity/GameOver.Identity.Infrastructure --startup-project server/host/GameOver.Host --context IdentityDbContext --output-dir Data/Migrations` (connection string as in `docs/operations/local-development.md`).
- [ ] **Step 3: Review** the migration: only `AddColumn<string>("login", schema "identity", table "parents", maxLength 200, nullable true)`; no other change. `Down` drops the column.
- [ ] **Step 4: Run** `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --treenode-filter "/*/*/MigrationTests/*"` (or the migration test class that exists; find it with a search for `MigratedDatabase`) → pass, the model has no pending changes.

### Task 3: `POST /api/v1/parents` stores the login

**Files:**
- Modify: `src/server/modules/identity/GameOver.Identity.Application/Parents/IdentifyParent/IUserInfoClient.cs` (`UserInfo` gets `string? GivenName`)
- Modify: `src/server/modules/identity/GameOver.Identity.Infrastructure/IdentityProvider/Models/UserInfoResponse.cs` (`string? GivenName` with a converter that reads only a JSON string, otherwise `null`)
- Modify: `src/server/modules/identity/GameOver.Identity.Infrastructure/IdentityProvider/OidcUserInfoClient.cs`
- Modify: `src/server/modules/identity/GameOver.Identity.Application/Parents/IdentifyParent/IdentifyParentQuery.cs` (`TokenEmail` becomes `TokenProfile(string? Email, bool? Verified, string? GivenName)`; `ParentIdentity` gets `string? GivenName`), `IdentifyParentHandler.cs`
- Modify: `src/server/modules/identity/GameOver.Identity.Application/Parents/CreateParent/CreateParentCommand.cs`, `CreateParentHandler.cs`
- Modify: `src/server/modules/identity/GameOver.Identity.Contracts/Parents/ParentClaims.cs` (`GivenName = "gameover_given_name"`, added to `All`), `ParentPrincipalExtensions.cs` (`string? GivenName`)
- Modify: `src/server/modules/identity/GameOver.Identity.Api/Authentication/TokenClaims.cs` (`GivenName = "given_name"`), `src/server/modules/identity/GameOver.Identity.Api/Parents/ParentTokenEvents.cs`, `ParentEndpoints.cs`
- Modify: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/TestIssuer.cs` (`public object? GivenName { get; set; }`, emitted as `given_name` by userinfo; `object` so a test can send a number), `ParentDatabase.cs` (`Task<string?> SingleLogin(CancellationToken)`)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/ParentLoginTests.cs`, `src/tests/unit/GameOver.Identity.UnitTests/Parents/ParentPrincipalExtensionsTests.cs`

**Interfaces:**
- Consumes: `Parent.Create(..., login, now)`, `Parent.UpdateLogin` (Task 1).
- Produces: `UserInfo(string Subject, string? Email, bool? EmailVerified, string? GivenName)`; `ParentIdentity(Guid? ParentId, bool EmailVerified, string? VerifiedEmail, string? GivenName)`; `ParentClaims.GivenName`; `principal.GivenName`; `CreateParentCommand(ProviderAccount Account, string? VerifiedEmail, string? GivenName)`.

- [ ] **Step 1: Write failing tests.** Integration tests in `ParentLoginTests` (same `SetUp`/`TearDown` shape as `ParentEndpointsTests`):
  - `Post_StoresUserInfoGivenName_WhenTokenHasNone`: `Issuer.GivenName = "Pat"` → `SingleLogin == "Pat"`, `UserInfoCalls == 1`.
  - `Post_StoresTokenGivenName_WhenTokenCarriesIt`: token claim `given_name: "Tok"`, `Issuer.GivenName = "Pat"` → `"Tok"`.
  - `Post_StoresNoLogin_WithoutUserInfoCall_WhenTokenAnswersEmailAlone`: token claims `email`, `email_verified: true`, no `given_name`; `Issuer.GivenName = "Pat"` → `null`, `UserInfoCalls == 0`.
  - `Post_UpdatesLogin_WhenGivenNameChanged`: `"Pat"`, fresh token, `"Sam"` → `200`, `"Sam"`.
  - `Post_KeepsLogin_WhenGivenNameIsMissing`: `"Pat"`, fresh token, `Issuer.GivenName = null` → `"Pat"`.
  - `Post_StoresNoLogin_WhenGivenNameIsNotAString`: `Issuer.GivenName = 42` → `null`, response `201`; same with token claim `given_name = 42`.
  - `Post_IgnoresInternalGivenNameClaim_WhenTokenCarriesIt`: token claim `gameover_given_name: "Forged"`, `Issuer.GivenName = "Pat"` → `"Pat"`.
  - `Logs_ContainNoLogin_WhenLoginIsStoredAndUpdated`: `"Pat Login"` then `"Sam Login"` → `LogTexts()` contains neither.
  - Unit: `ParentPrincipalExtensionsTests.GivenName_ReadsInternalClaim_WhenParentIdentityHasIt` and `GivenName_IsNull_WhenClaimIsOnAnotherIdentity` (same pattern as the existing `VerifiedEmail` tests).
- [ ] **Step 2: Run** the Identity unit tests and `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj` → the new tests fail.
- [ ] **Step 3: Implement.**
  - `UserInfoResponse.GivenName` uses a converter that returns the value only for a JSON string, otherwise `null` (like `BooleanOrNullConverter`).
  - `ParentTokenEvents` reads the token's `given_name` only when the claim's `ValueType` is `ClaimValueTypes.String`.
  - `IdentifyParentHandler`: the token's `given_name` wins; when the handler called userinfo and the subject matched, its `GivenName`; otherwise `null`. It never calls userinfo for the name alone (`TokenAnswersAlone` is unchanged).
  - `ParentTokenEvents.ToIdentity` adds `ParentClaims.GivenName` when present.
  - `ParentEndpoints.Create` passes `principal.GivenName`. `CreateParentHandler` calls `Parent.Create(..., command.GivenName, Now)` or `UpdateLogin` on the existing parent and logs `"Parent {ParentId} login updated."` when it changed.
- [ ] **Step 4: Run** the Identity unit tests and `GameOver.Host.IntegrationTests` → pass.

### Task 4: Profiles query, `GET /me`, and `IParentProfiles`

**Files:**
- Create: `src/server/modules/identity/GameOver.Identity.Contracts/Parents/IParentProfiles.cs`, `ParentProfileModel.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Application/Parents/ListParentProfiles/ListParentProfilesQuery.cs`, `ListParentProfilesHandler.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Application/Parents/Specifications/ParentProfilesByIds.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Application/Parents/ParentProfiles.cs`
- Modify: `src/server/modules/identity/GameOver.Identity.Application/Bootstrap/IdentityApplicationBootstrap.cs`
- Modify: `src/shared/contracts/GameOver.Shared.Contracts/Identity/Parents/ParentResponse.cs`
- Modify: `src/server/modules/identity/GameOver.Identity.Api/Parents/ParentEndpoints.cs`
- Modify: `src/server/host/openapi/gameover-api-v1.json` (regenerated by the host build)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/ParentLoginTests.cs`, `ParentProfilesTests.cs`; the test DTO `ParentTestResponse` gets `string? Login`

**Interfaces:**
- Consumes: `Parent.Login` (Task 1), stored logins (Task 3).
- Produces: `public sealed record ParentProfileModel(Guid ParentId, string? Login, string? Email);` `public interface IParentProfiles { Task<IReadOnlyList<ParentProfileModel>> List(IReadOnlyCollection<Guid> parentIds, CancellationToken cancellationToken); }` (implementation `internal sealed class ParentProfiles`, registered scoped, sends `ListParentProfilesQuery(IReadOnlyCollection<Guid> ParentIds) : IQuery<IReadOnlyList<ParentProfileModel>>`); `ParentResponse(Guid ParentId, bool EmailVerified, string? Login)`.

- [ ] **Step 1: Write failing tests.**
  - `ParentLoginTests.GetMe_ReturnsLogin_WhenStored`: `Issuer.GivenName = "Pat"`, create, `GET /me` → `Login == "Pat"`.
  - `ParentLoginTests.GetMe_ReturnsNullLogin_WhenNoneIsKnown` → `Login` is `null`.
  - `ParentLoginTests.Post_ReturnsLogin_WhenCreated` → the `201` body has `Login == "Pat"`.
  - `ParentProfilesTests.List_ReturnsLoginAndEmail_WhenParentsExist`: two parents created through `POST` with different subjects, logins and verified emails; resolve `IParentProfiles` from a host scope → two models with matching values.
  - `ParentProfilesTests.List_LeavesOutUnknownIds_WhenIdIsUnknown` → one known ID plus `Guid.NewGuid()` → one model.
  - `ParentProfilesTests.List_ReturnsEmpty_WhenNoIds` and `List_ReturnsOneEntryPerParent_WhenIdIsRepeated`.
- [ ] **Step 2: Run** `GameOver.Host.IntegrationTests` → the new tests fail.
- [ ] **Step 3: Implement.** `ParentProfilesByIds` filters `parentIds.Contains(parent.Id)` and projects to `ParentProfileModel`; the handler returns `[]` for an empty input without a query. `GetCurrent` sends the query for the caller's parent ID and uses `Login` of the single result; `Create` returns the stored login (from the same query, or the handler result extended with the login; builder's choice).
- [ ] **Step 4: Build the host** (`dotnet build server.slnf`) so the OpenAPI document is regenerated; check the diff only adds `login` to `ParentResponse`.
- [ ] **Step 5: Run** `GameOver.Host.IntegrationTests` and `GameOver.ArchitectureTests` → pass.

### Task 5: Bruno, docs, scenario, backlog

**Files:**
- Modify: `bruno/Identity provider/sign-in-parent.yml` (scope `openid profile email urn:zitadel:iam:org:project:id:{{identityProviderProjectId}}:aud`), `bruno/Parents/get-current-parent.yml` and `create-parent.yml` if they document the response
- Modify: `docs/architecture/security-and-privacy.md` section 7 (the parent copy holds the login, for now the first name, owner decision of 2026-12-13; deleted with the parent; never logged) and section 4 (the internal claim `gameover_given_name`, removed from incoming tokens like the email claims)
- Modify: `docs/architecture/decisions/0024-external-identity-provider.md` (update of 2026-12-13: login copy from `given_name`, taken from the token or the userinfo answer authentication already fetched; Zitadel never puts profile claims into access tokens, [claims](https://zitadel.com/docs/apis/openidoauth/claims); no Zitadel Action)
- Modify: `docs/operations/test-scenarios/e2e/server/parents.md` (scope list in the intro; new `SRV-PAR-05 The parent's login is copied`, Status Manual, Source E02-F01-S08: `POST` returns `login` equal to the first name; `GET /me` returns it; notes whether Zitadel v4.22.0 puts `given_name` in the access token or only in userinfo)
- Modify: `docs/backlog/epics/E09-web-panel.md` (E09-F11-S01 note: request the `profile` scope)
- Modify: `docs/backlog/epics/E02-identity.md` (E02-F01-S08 status `Done`, notes with links to ADR-0024 and security and privacy)
- Modify: `.agents/rules/tests.md` if a reusable helper was added (`TestIssuer.GivenName`, `ParentDatabase.SingleLogin`)

- [ ] **Step 1: Edit** the files above.
- [ ] **Step 2: Run the manual scenario** `SRV-PAR-05` against the dev compose if it is running; record the observed claim location in the scenario and the story notes, or record that it was not run.

### Task 6: Definition of done

- [ ] `dotnet csharpier format` on changed C# files; `dotnet csharpier check .` → clean.
- [ ] `dotnet build GameOver.slnx` → no warnings.
- [ ] `dotnet test --solution server.slnf` and `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj` → pass.
- [ ] `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj` → no warnings or errors.

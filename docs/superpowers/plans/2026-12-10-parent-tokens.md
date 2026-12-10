# API Accepts Parent Tokens Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The API validates parent access tokens from the identity provider, creates parent accounts through an explicit `POST /api/v1/parents`, and exposes our parent ID and the email-verified flag to the rest of the system.

**Architecture:** JWT bearer authentication (scheme `Parent`) in the Identity module validates tokens against the provider's discovery document and checks `azp`. Its `OnTokenValidated` event runs a read-only Mediator query that maps issuer and subject to our parent ID (`identity.user_logins`) and reads `email_verified` from the token or the userinfo endpoint (cached per token). Account creation is a Mediator command behind `POST /api/v1/parents`, serialized by an advisory lock. Provider account operations are a port with a Zitadel adapter, isolated by a new architecture rule.

**Tech Stack:** .NET 11, C# 15, ASP.NET Core minimal APIs, `Microsoft.AspNetCore.Authentication.JwtBearer`, `Microsoft.IdentityModel.Protocols.OpenIdConnect`, EF Core + Npgsql, Mediator, NUnit, Shouldly, NSubstitute, Testcontainers, ArchUnitNET.

**Spec:** `docs/superpowers/specs/2026-12-10-parent-tokens-design.md`

## Global Constraints

- Rules: `.agents/rules/backend.md`, `csharp.md`, `csharp-style.md` (read before any `.cs` edit). `.editorconfig` in `src/`: 4 spaces for `.cs`, 2 for `.json`/`.yml`/`.csproj`.
- All `dotnet` commands run from `src/` of the worktree `C:\Repository\game-over-worktrees\E02-F05-S06`.
- New packages: `Microsoft.AspNetCore.Authentication.JwtBearer` 11.0.x (owner-approved, MIT) and `Microsoft.IdentityModel.Protocols.OpenIdConnect` at the version JwtBearer 11.0.x depends on (MIT, comes with JwtBearer anyway). Check both with the CI `nuget-license` command against `build/license-allowlist.json`.
- Setting keys (exact): `IdentityProvider:Authority`, `IdentityProvider:Audience`, `IdentityProvider:ParentClientId`, `IdentityProvider:Management:ServiceAccountKey`.
- Claim types (exact): `gameover_parent_id`, `gameover_email_verified`. Policy names (exact): `Parent`, `ParentToken`. Problem type for a missing account (exact): `parent-account-required`.
- Advisory lock key (exact): `external-login:{issuer}|{subject}` hashed with `hashtextextended(key, 0)`.
- Allowed JWT algorithms: `RS256`, `RS384`, `RS512`, `PS256`, `PS384`, `PS512`, `ES256`, `ES384`, `ES512`. Clock skew 1 minute. `MapInboundClaims = false`.
- No email, name, subject, or token in any log or exception message. Logs carry our parent ID only.
- No new migration. No change to `ParentUser` columns.
- Expected errors as `union`; no `_ =>` arms; `null => throw new UnreachableException()`.
- Do not weaken architecture tests, the inspection gate, or `.editorconfig` severities.

## Review Focus

- A token whose `azp` is missing but `client_id` matches: accepted; both missing: rejected. Test in Task 5.
- The same access token used for `GET /me` before and after `POST`: the second `GET` must see the new account (no stale negative cache). Test in Task 5.
- Userinfo answers `401` or `5xx` (provider down, token revoked at the provider): not a silent `200` with `emailVerified=false`; the request fails (500 via the global handler) and the log has no token. Test in Task 3 (client) and Task 5 (host).
- `POST /api/v1/parents` with a body or a `Content-Type` other than none: ignored, same result. Test in Task 5.
- An unverified provider account (no email, `email_confirmed = false`) older than 7 days survives `cleanup`. Test in Task 6.

---

### Task 1: Settings and package references

**Files:**
- Modify: `src/Directory.Packages.props` (add the two `PackageVersion` entries in the core group)
- Modify: `src/server/modules/identity/GameOver.Identity.Api/GameOver.Identity.Api.csproj` (add `Microsoft.AspNetCore.Authentication.JwtBearer`)
- Modify: `src/server/modules/identity/GameOver.Identity.Infrastructure/GameOver.Identity.Infrastructure.csproj` (add `Microsoft.IdentityModel.Protocols.OpenIdConnect`)
- Create: `src/server/modules/identity/GameOver.Identity.Application/Parents/IdentityProviderOptions.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Api/Parents/IdentityProviderOptionsValidator.cs`
- Modify: `src/server/modules/identity/GameOver.Identity.Api/Bootstrap/IdentityModuleBootstrap.cs` (register options with `ValidateOnStart`)
- Modify: `src/server/host/GameOver.Host/OpenApi/OpenApiBootstrap.cs` (placeholders for the three required keys)
- Modify: `src/server/host/GameOver.Host/Properties/launchSettings.json` (`IdentityProvider__Authority: http://localhost:8080` in all three profiles)
- Modify: `deploy/compose/docker-compose.dev.yml` (placeholders in `migrate` and `api`, with a comment why)
- Modify: `src/tests/integration/GameOver.Host.IntegrationTests/GameOverFactory.cs` (defaults: Authority `https://issuer.test`, Audience `gameover-api-test`, ParentClientId `web-panel-test`)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/IdentityProviderOptionsTests.cs`

**Interfaces:**
- Produces: `public sealed class IdentityProviderOptions { const string SectionName = "IdentityProvider"; required Uri Authority; required string Audience; required string ParentClientId; IdentityProviderManagementOptions Management { get; set; } = new(); }` and `public sealed class IdentityProviderManagementOptions { string? ServiceAccountKey { get; set; } }` in namespace `GameOver.Identity.Application.Parents`.

- [ ] **Step 1: Write failing tests** `Start_Fails_WhenAuthorityIsMissing`, `Start_Fails_WhenAudienceIsMissing`, `Start_Fails_WhenParentClientIdIsMissing`, `Start_Fails_WhenAuthorityIsHttpOutsideDevelopment` (environment `Production`, Authority `http://issuer.test`), `Start_Fails_WhenAuthorityHasQueryFragmentOrUserInfo` (`TestCase` per variant), `Start_Succeeds_WhenAuthorityIsHttpInTesting`. Each failing case: `factory.CreateClient` throws `OptionsValidationException` whose message contains the key name (for example `IdentityProvider:Authority`). Pattern: `RegistrationTests.Start_Fails_WhenMinimumResponseTimeIsOutOfRange`.
- [ ] **Step 2: Run** `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~IdentityProviderOptionsTests"`. Expected: FAIL (options not registered).
- [ ] **Step 3: Implement** the options, the validator (same shape as `EmailVerificationOptionsValidator`: absolute URI, `https` unless Development or Testing, no query, fragment, or user info; non-empty Audience and ParentClientId), registration, placeholders, launch profiles, compose placeholders, factory defaults, package references.
- [ ] **Step 4: Run** the filter again, then the whole `GameOver.Host.IntegrationTests` project. Expected: PASS, existing tests still green.
- [ ] **Step 5: License check** with the CI `nuget-license` command (see `.github/workflows` for the exact invocation). Expected: no package outside the allowlist.

### Task 2: Identity contracts and parent logins store

**Files:**
- Create: `src/server/modules/identity/GameOver.Identity.Contracts/Parents/ParentClaims.cs` (`ParentClaims`, `ParentPolicies`)
- Create: `src/server/modules/identity/GameOver.Identity.Contracts/Parents/ParentPrincipalExtensions.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Application/Parents/ProviderAccount.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Application/Parents/IParentLogins.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Infrastructure/Parents/ParentLogins.cs`
- Modify: `IdentityInfrastructureBootstrap.cs` (register `IParentLogins`)
- Modify: `GameOver.Identity.UnitTests.csproj` (reference `GameOver.Identity.Contracts`)
- Test: `src/tests/unit/GameOver.Identity.UnitTests/Parents/ParentPrincipalExtensionsTests.cs`
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/ParentLoginsTests.cs`

**Interfaces:**
- Produces (Contracts, namespace `GameOver.Identity.Contracts.Parents`): `public static class ParentClaims { public const string ParentId = "gameover_parent_id"; public const string EmailVerified = "gameover_email_verified"; }`, `public static class ParentPolicies { public const string Parent = "Parent"; public const string ParentToken = "ParentToken"; }`, `extension(ClaimsPrincipal principal) { public Guid? ParentId { get; } public bool IsEmailVerified { get; } }` (a missing or malformed claim gives `null` / `false`).
- Produces (Application, namespace `GameOver.Identity.Application.Parents`): `public sealed record ProviderAccount(string Issuer, string Subject)` with `ToString()` returning `nameof(ProviderAccount)` (the subject must not reach logs); `public interface IParentLogins { Task Lock(ProviderAccount account, CancellationToken cancellationToken); Task<Guid?> FindParentId(ProviderAccount account, CancellationToken cancellationToken); Guid Add(ProviderAccount account, DateTimeOffset createdAt); }`.
- `ParentLogins` (internal, Infrastructure): `Lock` opens a transaction when none is open and runs `SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))` with the key from Global Constraints (like `AdvisoryAccountLock`); `FindParentId` reads `IdentityUserLogin<Guid>` by `LoginProvider == Issuer && ProviderKey == Subject`, no tracking; `Add` adds a `ParentUser` (`Email`, `UserName` null, `EmailConfirmed = false`, `CreatedAt`) and an `IdentityUserLogin<Guid>` (`ProviderDisplayName` null) to the context without saving, returns the new ID.

- [ ] **Step 1: Write failing unit tests**: `ParentId_ReturnsGuid_WhenClaimHoldsGuid`, `ParentId_ReturnsNull_WhenClaimIsMissingOrMalformed`, `IsEmailVerified_ReturnsTrue_WhenClaimIsTrue`, `IsEmailVerified_ReturnsFalse_WhenClaimIsMissingOrFalse`; claim values written as `"true"` / `"false"` (`bool.TrueString` lower-case).
- [ ] **Step 2: Write failing integration tests** (`RegistrationDatabase.Create()` for a migrated database, scope from a `GameOverFactory`): `Add_CreatesUserWithoutEmailAndLogin_WhenSaved` (row has null email and user name, `email_confirmed` false, one `identity.user_logins` row with `login_provider` = issuer, `provider_key` = subject), `FindParentId_ReturnsId_WhenLoginExists`, `FindParentId_ReturnsNull_WhenSubjectDiffersOrIssuerDiffers`. Save through the keyed `IUnitOfWork` (`IdentityModule.Key`) as `EmailVerificationTestHost.Activate` does.
- [ ] **Step 3: Run both** (`--filter "FullyQualifiedName~Parent"` on each project). Expected: FAIL (types missing).
- [ ] **Step 4: Implement** the types above.
- [ ] **Step 5: Run again.** Expected: PASS.

### Task 3: Userinfo client and the identify query

**Files:**
- Create: `src/server/modules/identity/GameOver.Identity.Application/Parents/IdentifyParent/IdentifyParentQuery.cs` (query, result union, `ParentIdentity`, `SubjectMismatchError`)
- Create: `src/server/modules/identity/GameOver.Identity.Application/Parents/IdentifyParent/IdentifyParentHandler.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Application/Parents/IdentifyParent/IUserInfoClient.cs` (and `UserInfo` record)
- Create: `src/server/modules/identity/GameOver.Identity.Infrastructure/Parents/IdentityProviderHttpClient.cs` (`internal static class` with `const string Name = "identity-provider"`)
- Create: `src/server/modules/identity/GameOver.Identity.Infrastructure/Parents/ProviderMetadata.cs` (singleton `ConfigurationManager<OpenIdConnectConfiguration>` over `{Authority}/.well-known/openid-configuration`, using the named client; `RequireHttps` off only in Development and Testing)
- Create: `src/server/modules/identity/GameOver.Identity.Infrastructure/Parents/OidcUserInfoClient.cs`
- Modify: `IdentityInfrastructureBootstrap.cs` (named `HttpClient`, `AddMemoryCache`, `ProviderMetadata`, `IUserInfoClient`)
- Test: `src/tests/unit/GameOver.Identity.UnitTests/Parents/IdentifyParentHandlerTests.cs`
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/OidcUserInfoClientTests.cs`

**Interfaces:**
- Consumes: `ProviderAccount`, `IParentLogins.FindParentId` (Task 2).
- Produces: `public sealed record IdentifyParentQuery(ProviderAccount Account, string AccessToken, DateTimeOffset ExpiresAt, bool? EmailVerifiedClaim) : IQuery<IdentifyParentResult>` (override `ToString()` to `nameof(IdentifyParentQuery)`: it holds a token); `public sealed record ParentIdentity(Guid? ParentId, bool EmailVerified)`; `public sealed record SubjectMismatchError : IError`; `public union IdentifyParentResult(ParentIdentity, SubjectMismatchError)`.
- Produces: `public interface IUserInfoClient { Task<UserInfo> Get(string accessToken, DateTimeOffset expiresAt, CancellationToken cancellationToken); }`, `public sealed record UserInfo(string Subject, bool? EmailVerified)`.
- Produces: `ProviderMetadata` exposes `IConfigurationManager<OpenIdConnectConfiguration> Manager` (Task 5 hands it to JWT bearer).
- `OidcUserInfoClient`: GET the discovery's `userinfo_endpoint` with `Authorization: Bearer`; non-success status throws `HttpRequestException` whose message holds only the status code; reads `sub` and `email_verified` (JSON boolean; absent gives null); caches the `UserInfo` in `IMemoryCache` under the hex SHA-256 of the token with absolute expiration `expiresAt`.

- [ ] **Step 1: Write failing handler unit tests** (NSubstitute for `IParentLogins`, `IUserInfoClient`): `Handle_UsesTokenClaim_WhenEmailVerifiedClaimIsPresent` (userinfo not called), `Handle_ReturnsUserInfoFlag_WhenClaimIsAbsent`, `Handle_ReturnsFalse_WhenNeitherTokenNorUserInfoHasFlag`, `Handle_ReturnsSubjectMismatch_WhenUserInfoSubjectDiffers`, `Handle_ReturnsParentId_WhenLoginExists`, `Handle_ReturnsNullParentId_WhenNoLogin`.
- [ ] **Step 2: Write failing client tests** with a fake primary handler on the named client (serves discovery with `userinfo_endpoint`, `issuer`, `jwks_uri`; counts userinfo calls): `Get_ReadsSubjectAndFlag_WhenProviderAnswers`, `Get_ReturnsNullFlag_WhenClaimIsAbsent`, `Get_CallsProviderOnce_WhenSameTokenIsUsedTwice`, `Get_CallsAgain_WhenTokenDiffers`, `Get_Throws_WhenProviderAnswers401` (message has no token text).
- [ ] **Step 3: Run.** Expected: FAIL.
- [ ] **Step 4: Implement.**
- [ ] **Step 5: Run.** Expected: PASS.

### Task 4: Create parent command

**Files:**
- Create: `src/server/modules/identity/GameOver.Identity.Application/Parents/CreateParent/CreateParentCommand.cs` (command and `CreateParentResult`)
- Create: `src/server/modules/identity/GameOver.Identity.Application/Parents/CreateParent/CreateParentHandler.cs`
- Test: `src/tests/unit/GameOver.Identity.UnitTests/Parents/CreateParentHandlerTests.cs`

**Interfaces:**
- Consumes: `IParentLogins` (Task 2), `TimeProvider`, `ILogger<CreateParentHandler>`.
- Produces: `public sealed record CreateParentCommand(ProviderAccount Account) : ICommand<CreateParentResult>`; `public sealed record CreateParentResult(Guid ParentId, bool Created)`.
- Handler order: `Lock`, `FindParentId`, return `(id, false)` when found; else `Add(account, time.GetUtcNow())`, log `"Parent {ParentId} created."` at Information, return `(id, true)`. The transaction behavior commits.

- [ ] **Step 1: Write failing tests**: `Handle_ReturnsExisting_WhenLoginExists` (no `Add`), `Handle_AddsAndReturnsCreated_WhenNoLogin` (`Add` with the clock's time), `Handle_LocksBeforeFinding` (`Received.InOrder`), `Handle_LogsParentIdOnly_WhenCreated` (`FakeLogger`: message contains the ID, not the subject).
- [ ] **Step 2: Run.** Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run.** Expected: PASS.

### Task 5: Authentication, authorization, endpoints

**Files:**
- Create: `src/shared/contracts/GameOver.Shared.Contracts/Identity/Parents/ParentResponse.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Api/Parents/ParentTokenEvents.cs` (`JwtBearerEvents` subclass: client check, query, claims)
- Create: `src/server/modules/identity/GameOver.Identity.Api/Parents/ParentAuthorizationResultHandler.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Api/Parents/ParentEndpoints.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Api/Bootstrap/ParentAuthenticationBootstrap.cs` (scheme, `JwtBearerOptions` from `IdentityProviderOptions` and `ProviderMetadata.Manager`, policies, result handler)
- Modify: `IdentityModuleBootstrap.cs` (call it; map `ParentEndpoints` in the `/api/v1` group)
- Modify: `src/server/host/GameOver.Host/Program.cs` (`app.UseAuthentication(); app.UseAuthorization();` after `UseIdentityPages`, before `MapStaticAssets`)
- Test helpers: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/TestIssuer.cs`, `ParentTokenTestHost.cs`, `ParentDatabase.cs`
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/ParentEndpointsTests.cs`, `ParentTokenRejectionTests.cs`, `ParentAuthorizationTests.cs`
- Modify: `src/server/host/openapi/gameover-api-v1.json` (regenerated by the build)

**Interfaces:**
- Consumes: Tasks 1 to 4.
- Produces: `public sealed record ParentResponse(Guid ParentId, bool EmailVerified)` in `GameOver.Shared.Contracts.Identity.Parents`.
- Routes: `GET /api/v1/parents/me` (`ParentToken`): `200 ParentResponse`, `404` without account, `401`. `POST /api/v1/parents` (`ParentToken`, no body read): `201 ParentResponse` with `Location: /api/v1/parents/me`, `200 ParentResponse` when existing, `401`. Tag `Parents`. Declare responses with `Produces`.
- `ParentTokenEvents.TokenValidated`: client ID = `azp`, else `client_id`; mismatch or absent: `context.Fail(...)` with a fixed message. Query result `SubjectMismatchError`: `Fail`. Otherwise add `gameover_email_verified` always and `gameover_parent_id` when present to a new `ClaimsIdentity` on the principal. `ExpiresAt` from the validated token's `ValidTo`; `EmailVerifiedClaim` from the token's `email_verified` when it is a boolean.
- `ParentAuthorizationResultHandler`: when the failed requirements include the `Parent` policy's claim requirement and the user is authenticated, write `403` problem details with `type = "parent-account-required"`; otherwise delegate to `AuthorizationMiddlewareResultHandler`.
- `TestIssuer`: RSA 2048 key with `kid`; `Handler` (an `HttpMessageHandler`) serving discovery (`issuer` = `https://issuer.test`, `jwks_uri`, `userinfo_endpoint`), JWKS, and userinfo (configurable per subject: `email_verified` true, false, absent; `sub` override; status code; call counter); `string Issue(string subject, Action<TokenShape>? shape = null)` where `TokenShape` sets issuer, audience, `azp`, `client_id`, lifetime, `nbf`, extra claims, and signing (`Rsa`, `OtherRsa`, `Hmac`, `None`).
- `ParentTokenTestHost`: `GameOverFactory` with a migrated database (`RegistrationDatabase.Create()`), the named client's primary handler replaced by `TestIssuer.Handler`, a probe endpoint `GET /test/parent-only` with policy `Parent` added through an `IStartupFilter` (after `next(app)`: `UseRouting`, `UseAuthorization`, `UseEndpoints`), log capture as in the existing log tests (`LogCapture`).
- `ParentDatabase`: `CountUsers`, `CountLogins`, `RacePosts(HttpClient, string token, int count)` using the `LOCK TABLE identity.users IN SHARE MODE` technique of `RegistrationDatabase.RaceRegistrations`.

- [ ] **Step 1: Write failing endpoint tests** (`ParentEndpointsTests`): `Post_Returns201WithLocationAndId_WhenNoAccount`, `Post_Returns200WithSameId_WhenAccountExists`, `Post_CreatesOneAccount_WhenRacedFiveTimes` (all `201` or `200`, one user, one login), `Post_IgnoresBody_WhenBodyIsSent`, `Post_ReturnsAnotherId_WhenSubjectDiffers`, `GetMe_Returns404_WhenNoAccount`, `GetMe_ReturnsAccount_WhenSameTokenPostedBefore`, `GetMe_ReturnsEmailVerified_FromUserInfo` (`TestCase(true)`, `TestCase(false)`), `GetMe_ReturnsFalse_WhenFlagIsAbsent`, `GetMe_UsesTokenClaim_WithoutUserInfoCall`, `GetMe_CallsUserInfoOnce_WhenSameTokenIsUsedTwice`, `GetMe_Returns500_WhenUserInfoFails` (and no token in logs), `Logs_ContainNoSubjectOrToken_WhenParentIsCreatedAndRead` (parent ID present).
- [ ] **Step 2: Write failing rejection tests** (`ParentTokenRejectionTests`, `TestCaseSource` over both routes): `Request_Returns401_When` no token, another issuer, another audience, expired (beyond 1 minute skew), not yet valid, `alg: none`, HMAC-signed, signed by an unknown key, `azp` of another client, device-like token (`azp` = the subject, as for a JWT profile grant), no `azp` and no `client_id`, userinfo `sub` mismatch; plus `Request_IsAccepted_WhenAzpIsMissingButClientIdMatches`.
- [ ] **Step 3: Write failing authorization tests** (`ParentAuthorizationTests`): `ParentOnly_Returns403WithProblemType_WhenNoAccount` (`type` = `parent-account-required`), `ParentOnly_Returns200_WhenAccountExists`, `ParentOnly_Returns401_WhenNoToken`.
- [ ] **Step 4: Run** `--filter "FullyQualifiedName~Identity.Parents"`. Expected: FAIL.
- [ ] **Step 5: Implement** the files above.
- [ ] **Step 6: Run** the filter, then the whole host integration project. Expected: PASS.
- [ ] **Step 7: Build the host** (`dotnet build server.slnf`) and check that `gameover-api-v1.json` gained both routes and nothing else changed (`git diff`); the API contract check stays additive.

### Task 6: Cleanup keeps provider accounts

**Files:**
- Modify: `src/server/modules/identity/GameOver.Identity.Infrastructure/Verification/IdentityCleanupJob.cs` (both statements of `DeleteBatchOfUnverifiedAccounts`: `AND NOT EXISTS (SELECT 1 FROM identity.user_logins AS l WHERE l.user_id = u.id)`; extend the class comment)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/IdentityCleanupJobTests.cs`

- [ ] **Step 1: Write failing test** `Cleanup_KeepsAccount_WhenItHasExternalLogin`: insert by SQL an unverified user with an email (so the email lock does not hide the case) and a `user_logins` row, created 8 days ago; run cleanup; user still exists. Today the email-less provider accounts are only kept because `hashtextextended(NULL)` yields no lock; the test uses an email so it fails before the fix.
- [ ] **Step 2: Run.** Expected: FAIL (user deleted).
- [ ] **Step 3: Implement** the condition.
- [ ] **Step 4: Run** the whole `IdentityCleanupJobTests`. Expected: PASS.

### Task 7: Provider port and Zitadel adapter

**Files:**
- Create: `src/server/modules/identity/GameOver.Identity.Application/Parents/Provider/IIdentityProviderAccounts.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Infrastructure/IdentityProvider/Zitadel/ZitadelServiceAccountKey.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Infrastructure/IdentityProvider/Zitadel/ZitadelManagementTokens.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Infrastructure/IdentityProvider/Zitadel/ZitadelAccounts.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Infrastructure/IdentityProvider/Zitadel/ZitadelKeyValidator.cs` (`IValidateOptions<IdentityProviderOptions>`: when the key is set it must parse)
- Modify: `IdentityInfrastructureBootstrap.cs`
- Test (in the host integration project, which already sees Infrastructure internals; the unit test project references only Domain and Application): `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/ZitadelAccountsTests.cs`

**Interfaces:**
- Produces: `public interface IIdentityProviderAccounts { Task DeleteAccount(ProviderAccount account, CancellationToken cancellationToken); Task EndSessions(ProviderAccount account, CancellationToken cancellationToken); }`.
- `ZitadelServiceAccountKey`: `internal sealed record ZitadelServiceAccountKey(string KeyId, string UserId, string PrivateKeyPem)`; `static ZitadelKeyResult Parse(string json)`; `union ZitadelKeyResult(ZitadelServiceAccountKey, ValidationError)` with error codes only, never key material. JSON fields: `keyId`, `key` (PEM RSA private key), `userId`.
- `ZitadelManagementTokens.Get(CancellationToken) -> Task<string>`: POST `{Authority}/oauth/v2/token`, form `grant_type=urn:ietf:params:oauth:grant-type:jwt-bearer`, `scope=openid urn:zitadel:iam:org:project:id:zitadel:aud`, `assertion` = RS256 JWT with header `kid` = KeyId and claims `iss` = `sub` = UserId, `aud` = Authority without trailing slash, `iat` now, `exp` now + 5 minutes (from `TimeProvider`). Reuses the token until 1 minute before its `expires_in`.
- `ZitadelAccounts`: throws `InvalidOperationException` when the key is not configured or `account.Issuer` differs from Authority. `DeleteAccount`: `DELETE /v2/users/{subject}`, `404` counts as done. `EndSessions`: `POST /v2/sessions/search` with `{"queries":[{"userIdQuery":{"id":subject}}]}`, then `DELETE /v2/sessions/{id}` with body `{}` for each; repeat the search until it returns none, at most 10 rounds. Endpoints: [DeleteUser](https://zitadel.com/docs/reference/api/user/zitadel.user.v2.UserService.DeleteUser), [ListSessions](https://zitadel.com/docs/reference/api/session/zitadel.session.v2.SessionService.ListSessions), [DeleteSession](https://zitadel.com/docs/reference/api/session/zitadel.session.v2.SessionService.DeleteSession); `ORG_USER_MANAGER` holds `user.delete`, `session.read`, `session.delete` ([defaults.yaml](https://github.com/zitadel/zitadel/blob/v4.22.0/cmd/defaults.yaml)).
- Uses the named client `identity-provider` (Task 3).

- [ ] **Step 1: Write failing tests** (fake primary handler recording requests; key generated in the test): `Parse_ReturnsKey_WhenJsonIsValid`, `Parse_ReturnsError_WhenFieldMissingOrKeyIsNotRsaPem` (error text has no key material), `Start_Fails_WhenServiceAccountKeyIsMalformed`, `DeleteAccount_SendsDeleteWithManagementToken`, `DeleteAccount_Succeeds_WhenUserIsAlreadyGone`, `EndSessions_DeletesEverySessionOfUser`, `ManagementToken_AssertionIsSignedByKeyWithExpectedClaims` (verify signature with the public key; `iss`, `sub`, `aud`, `kid`), `ManagementToken_IsReused_WhenNotExpired`, `Operations_Throw_WhenKeyIsNotConfigured`, `Operations_Throw_WhenIssuerDiffers`.
- [ ] **Step 2: Run.** Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run.** Expected: PASS.

### Task 8: Architecture rule for provider adapters

**Files:**
- Modify: `src/tests/fitness/GameOver.ArchitectureTests/Code/CodeRules.cs` (add `ProviderAdapterViolations`)
- Create: `src/tests/fitness/GameOver.ArchitectureTests/Code/ProviderAdapterRulesTests.cs`
- Create: `src/tests/fitness/GameOver.ArchitectureTests/Code/Fixtures/ShopZitadel.cs`
- Modify: `docs/architecture/decisions/0014-clean-architecture-modules.md` (Enforcement: one bullet for the rule)

**Interfaces:**
- Produces: `public static IReadOnlyList<Violation> ProviderAdapterViolations(Architecture architecture, string namespaceRoot)`: types outside namespaces matching `^{root}\..+\.Zitadel(\..*)?$` and outside `^{root}\.[^.]+\.Infrastructure\.Bootstrap(\..*)?$` must not depend on types in `^{root}\..+\.Zitadel(\..*)?$`.
- Fixtures (namespace root `GameOver.ArchitectureTests.Fixtures`): adapter type `Shop.Infrastructure.IdentityProvider.Zitadel.ShopZitadelClient` and `Shop.Infrastructure.IdentityProvider.Zitadel.ShopZitadelHelper` (uses the client: compliant), `Shop.Infrastructure.Bootstrap.ShopZitadelBootstrap` (uses the client: compliant), `Shop.Infrastructure.Accounts.ShopZitadelLeak` (uses the client: broken).

- [ ] **Step 1: Write failing tests**: `ProviderAdapterViolations_ReturnsNone_WhenRealCodeIsScanned` (also asserts the real architecture has at least one `.Zitadel` type, so the rule cannot pass on nothing), `ProviderAdapterViolations_ReportsOnlyLeak_WhenFixturesAreScanned` (exactly `...Shop.Infrastructure.Accounts.ShopZitadelLeak`).
- [ ] **Step 2: Run** `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: FAIL (method missing).
- [ ] **Step 3: Implement** the rule, fixtures, and the ADR-0014 bullet. Check that the existing fixture-count tests (`LayerDependencyViolations_ReportsOnlyBrokenFixtures_WhenFixturesAreScanned` and others) still pass with the new fixtures.
- [ ] **Step 4: Run** the whole architecture test project. Expected: PASS.

### Task 9: Bootstrap script, Bruno, docs, backlog

**Files:**
- Modify: `deploy/compose/scripts/zitadel-bootstrap.cs` (`SecretKeys.ApiParentClientId = "IdentityProvider:ParentClientId"`; `ApiServiceAccount.Ensure` takes the `web-panel` client ID from `WebPanel.Ensure` and sets it)
- Create: `bruno/Parents/folder.yml` (auth `bearer` with `{{parentAccessToken}}`), `bruno/Parents/create-parent.yml`, `bruno/Parents/get-current-parent.yml` (docs: status codes; token from the `web-panel` code flow with scopes `openid email urn:zitadel:iam:org:project:id:<project ID>:aud`)
- Modify: `bruno/environments/local.yml` and `docker.yml` (`parentAccessToken` variable, empty, with a description; `docker` notes that the container cannot validate tokens yet)
- Create: `docs/operations/test-scenarios/e2e/server/parents.md` (`SRV-PAR-01` create and read with a real Zitadel token, `SRV-PAR-02` second `POST` returns the same ID, `SRV-PAR-03` token of another client gets `401`; Status `Manual`, Source E02-F05-S06)
- Modify: `docs/operations/local-development.md` (settings table rows, User Secrets row `IdentityProvider:ParentClientId`, remove "The API ... do not read these keys yet" for the API, compose `api` limitation, scopes)
- Modify: `docs/architecture/security-and-privacy.md` section 4 (token validation incl. `azp`, userinfo, explicit account creation, nothing stored but the mapping)
- Modify: `docs/backlog/epics/E02-identity.md` (S06 criteria rewritten for explicit creation, notes with decisions and links to the spec; E02-F05-S02 `Done`; E02-F05-S07 criterion: only OIDC endpoints and Login V2 are public, the rest closed at the proxy; new story `E02-F01-S07 Custom registration page` (branding or a Login V2 fork, owner sets milestone and priority))

- [ ] **Step 1: Script check**: `dotnet build ../deploy/compose/scripts/zitadel-bootstrap.cs` (or `dotnet run ... -- --help` if it has one) builds without warnings; `dotnet csharpier check --config-path .csharpierrc ../deploy/compose/scripts`. Expected: clean.
- [ ] **Step 2: Docs review**: no em-dashes (`grep` for `—` in changed files returns nothing), no hard-wrapped paragraphs, links resolve.

### Task 10: Gates

- [ ] `dotnet csharpier format` on changed `.cs` files, then `dotnet csharpier check .`. Expected: clean.
- [ ] `dotnet build GameOver.slnx`. Expected: 0 warnings, 0 errors.
- [ ] `dotnet test --solution server.slnf` and `dotnet test --solution windows.slnf`. Expected: all pass.
- [ ] `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: pass.
- [ ] `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings or errors.
- [ ] License check (CI `nuget-license` command). Expected: pass.
- [ ] Backlog: S06 status `Done` with a gates note.

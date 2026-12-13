# API accepts device tokens Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The API accepts device access tokens (JWT profile grant) under a separate `DeviceBearer` scheme, maps them to our device and family IDs through the device registry on every request, and keeps parent and device callers apart even on endpoints that combine policies.

**Architecture:** Two JWT bearer schemes with no default scheme. Each events class adds a caller identity (`GameOver.Parent` or `GameOver.Device`); every policy requires its caller identity through `CallerIdentityRequirement`. The provider-specific device token shape and family claim are read by a Zitadel adapter behind the port `IDeviceTokens`; the registry check is the Mediator query `IdentifyDeviceQuery`.

**Tech Stack:** .NET 11 / C# 15, ASP.NET Core JwtBearer, Mediator, Ardalis.Specification, EF Core (PostgreSQL), NUnit, Shouldly, NSubstitute, Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-13-device-tokens-design.md` (approved 2026-12-13, including the security review). Read it before any task.

## Global Constraints

- All `dotnet` commands run from `src/` of the worktree `E:\Repository\game-over-worktrees\E02-F05-S04`. Integration tests need Docker.
- Rules: `.agents/rules/backend.md`, `csharp.md`, `csharp-style.md` (union results, no `Async` suffix, explicit constructors for services, `required` instead of placeholder defaults, methods about 10 lines, ADR-0014 visibility, no reflection).
- Names fixed by the spec: scheme `DeviceBearer`, policy `DeviceToken`, identity types `GameOver.Parent` and `GameOver.Device`, claims `gameover_device_id` and `gameover_device_family_id`, metadata claim `urn:zitadel:iam:user:metadata` with key `family_id`.
- No cache of the device lookup. No new configuration setting. No new package.
- Logs never contain a value read from token claims; only the device ID from the registry row may appear.
- `ParentAuthorizationResultHandler` and the existing parent tests keep their behavior.
- Never use em-dashes; never hard-wrap Markdown paragraphs.
- Commits are allowed in this dedicated worktree (format from the user-level commit rules); never push, never touch PRs, remote branches, or tags.

## Review Focus

1. A parent token with an account on an endpoint that combines `ParentAccount` and `DeviceToken`: expected `403` without `parent-account-required`. Test added to Task 5 (`ParentAndDevice_Returns403_WhenParentTokenIsAlone`).
2. A device token whose `client_id` claim appears twice (array value): expected `401`. Test case in Task 3 (`Read_ReturnsForeignShape_WhenClientIdIsArray`).
3. A device whose registry row was deactivated between two requests with the same token: expected `200` then `401`. Task 5 (`DeviceOnly_Returns401_WhenIdentityIsDeactivatedAfterFirstRequest`).
4. A device token with an upper-case forged internal claim (`GAMEOVER_DEVICE_ID`): extensions return the registry value. Task 5.
5. An unavailable provider during a device request: expected `500`, not `401`. Task 5 (`DeviceOnly_Returns500_WhenProviderMetadataIsUnavailable`).

## Acceptance criteria to tests

| Story criterion (E02-F05-S04) | Tests |
|---|---|
| Validates device tokens like parent tokens (issuer, audience, lifetime, keys from discovery) and maps the subject to our device ID through Identity | Task 5: `DeviceOnly_Returns200WithRegistryIds_WhenTokenIsValid`, `DeviceOnly_Returns401_WhenTokenIsInvalid` (standard cases) |
| Refused (401) when the subject is unknown, the identity is deactivated (also a token issued before), or `family_id` differs | Task 5: `DeviceOnly_Returns401_WhenSubjectIsUnknown`, `..._WhenIdentityIsDeactivatedAfterFirstRequest`, `..._WhenFamilyDiffers`, `Refusals_AreIdentical_WhenRegistryRefuses`; Task 4 handler tests |
| Device token never reaches parent endpoints, parent token never reaches device endpoints | Task 5 separation tests; Task 6 endpoint authorization test |
| Family claim read by the provider adapter; the rest sees only our IDs | Task 3 adapter tests; existing `ProviderAdapterViolations_ReturnsNone_WhenRealCodeIsScanned` |
| Integration tests sign device tokens with the local test issuer | Task 5 (`TestIssuer.IssueDevice`) |
| Security review M1, L1 (caller identities) | Tasks 1, 2, 5 |
| Security review M2, L2 (positive shape, ID token) | Tasks 3, 5 |
| Security review L3 (endpoint authorization) | Task 6 |
| Security review L4, L5 (identical refusals, logs) | Tasks 4, 5 |
| Q4 (parent `act` / `may_act`) | Task 2 |

---

### Task 1: Caller identities in Contracts and `CallerIdentityRequirement`

**Files:**
- Modify: `src/server/modules/identity/GameOver.Identity.Contracts/Parents/ParentClaims.cs`
- Modify: `src/server/modules/identity/GameOver.Identity.Contracts/Parents/ParentPrincipalExtensions.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Contracts/Devices/DeviceClaims.cs` (`DeviceClaims`, `DevicePolicies`)
- Create: `src/server/modules/identity/GameOver.Identity.Contracts/Devices/DevicePrincipalExtensions.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Api/Authentication/CallerIdentityRequirement.cs`
- Modify test: `src/tests/unit/GameOver.Identity.UnitTests/Parents/ParentPrincipalExtensionsTests.cs`
- Create test: `src/tests/unit/GameOver.Identity.UnitTests/Devices/DevicePrincipalExtensionsTests.cs`
- Create test: `src/tests/integration/GameOver.Identity.IntegrationTests/Authentication/CallerIdentityRequirementTests.cs`

**Interfaces:**
- Produces:
  - `ParentClaims.IdentityType = "GameOver.Parent"`; `ParentClaims.All` unchanged (already `OrdinalIgnoreCase`).
  - `DeviceClaims { const string IdentityType = "GameOver.Device"; const string DeviceId = "gameover_device_id"; const string FamilyId = "gameover_device_family_id"; static IReadOnlySet<string> All }` (`StringComparer.OrdinalIgnoreCase`).
  - `DevicePolicies { const string Scheme = "DeviceBearer"; const string DeviceToken = "DeviceToken"; }`.
  - `extension(ClaimsPrincipal)`: `Guid? DeviceId`, `Guid? DeviceFamilyId`; parent extensions `ParentId`, `IsEmailVerified`, `VerifiedEmail` keep their signatures.
  - `internal sealed class CallerIdentityRequirement : AuthorizationHandler<CallerIdentityRequirement>, IAuthorizationRequirement` with `public CallerIdentityRequirement(string identityType)` and `public string IdentityType { get; }`. Self-handling (no DI registration, like `ClaimsAuthorizationRequirement`).

- [ ] **Step 1: Write the failing tests**
  - Parent extension tests: change the `WithClaim` helper to put the claim into `new ClaimsIdentity(claims, "GameOver.Parent")`. Add `ParentId_ReturnsNull_WhenClaimIsOnlyInTokenIdentity` (claim in an identity of type `AuthenticationTypes.Federation`) and `ParentId_ReturnsNull_WhenIdentityTypeDiffersInCase` (type `gameover.parent`).
  - `DevicePrincipalExtensionsTests`: `DeviceId_ReturnsGuid_WhenDeviceIdentityHoldsIt`, `DeviceFamilyId_ReturnsGuid_WhenDeviceIdentityHoldsIt`, `DeviceId_ReturnsNull_WhenClaimIsOnlyInTokenIdentity`, `DeviceId_ReturnsRegistryValue_WhenTokenIdentityHasUpperCaseForgedClaim` (token identity first with `GAMEOVER_DEVICE_ID` = other GUID, device identity second), `DeviceId_ReturnsNull_WhenClaimIsMalformed`.
  - `CallerIdentityRequirementTests` (evaluate through `DefaultAuthorizationService` built with `services.AddAuthorization()` and a policy with the requirement): `Handle_Succeeds_WhenPrincipalHasIdentityOfType`, `Handle_Fails_WhenOnlyOtherCallerIdentityExists`, `Handle_Fails_WhenTypeDiffersInCase`, `Handle_Fails_WhenOnlyTokenIdentityExists`.

- [ ] **Step 2: Run the tests and see them fail to compile or fail**

Run: `dotnet test --project tests/unit/GameOver.Identity.UnitTests/GameOver.Identity.UnitTests.csproj` and `dotnet test --project tests/integration/GameOver.Identity.IntegrationTests/GameOver.Identity.IntegrationTests.csproj`
Expected: build errors for the missing types, or the new parent tests fail.

- [ ] **Step 3: Implement**
  - Extensions read through one private helper per class: `principal.Identities.FirstOrDefault(identity => string.Equals(identity.AuthenticationType, <IdentityType>, StringComparison.Ordinal))?.FindFirst(type)?.Value`.
  - `CallerIdentityRequirement.HandleRequirementAsync` succeeds when any `context.User.Identities` has `AuthenticationType` equal to `IdentityType` (`StringComparison.Ordinal`).

- [ ] **Step 4: Run the tests and see them pass** (same commands; expected all pass).

### Task 2: Parent scheme on caller identities, no default scheme, shared token checks

**Files:**
- Move and modify: `GameOver.Identity.Api/Parents/TokenClaims.cs` to `GameOver.Identity.Api/Authentication/TokenClaims.cs` (namespace `GameOver.Identity.Api.Authentication`)
- Create: `GameOver.Identity.Api/Authentication/ProviderTokenEvents.cs`
- Create: `GameOver.Identity.Api/Authentication/BearerValidation.cs`
- Modify: `GameOver.Identity.Api/Parents/ParentTokenEvents.cs`
- Modify: `GameOver.Identity.Api/Bootstrap/ParentAuthenticationBootstrap.cs`
- Modify: `GameOver.Identity.Api/Parents/ParentEndpoints.cs` (using only)
- Test: `src/tests/integration/GameOver.Identity.IntegrationTests/Authentication/BearerValidationTests.cs`
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/ParentTokenRejectionTests.cs` (new `TokenProblem` cases)

(All `GameOver.Identity.Api` paths are under `src/server/modules/identity/`.)

**Interfaces:**
- Consumes: Task 1 (`ParentClaims.IdentityType`, `DeviceClaims.All`, `CallerIdentityRequirement`).
- Produces:
  - `internal static class TokenClaims`: existing members plus `const string Actor = "act"`, `const string MayAct = "may_act"`, `static bool HasForbiddenMarkers(this ClaimsPrincipal)` in the `extension` block (true when `act`, `may_act`, or any `IdTokenOnly` claim is present), and `static void RemoveInternalClaims(this ClaimsPrincipal)` (removes every claim whose type is in `ParentClaims.All` or `DeviceClaims.All`, from all identities).
  - `internal abstract class ProviderTokenEvents : JwtBearerEvents` with `protected ProviderTokenEvents(IProviderAvailability availability)` and the `MessageReceived` override moved from `ParentTokenEvents` (with its comment).
  - `internal static class BearerValidation`: `static TokenValidationParameters Parameters(string audience)` (the values now in `ConfigureBearer`: issuer, audience, lifetime, signing key, `RequireSignedTokens`, the nine asymmetric algorithms, 1 minute skew; `AuthenticationType` not set) and `static void Configure(JwtBearerOptions options, IProviderMetadata metadata, string audience, Type eventsType)` (sets `ConfigurationManager`, `MapInboundClaims = false`, `EventsType`, `TokenValidationParameters`).

- [ ] **Step 1: Write the failing tests**
  - `BearerValidationTests.TokenIdentity_HasNoCallerIdentityType_WhenTokenIsValidated`: sign a token with a local RSA key, validate it with `new JsonWebTokenHandler().ValidateTokenAsync(token, parameters)` where `parameters = BearerValidation.Parameters("aud")` plus `ValidIssuer` and `IssuerSigningKey`; assert `result.ClaimsIdentity.AuthenticationType` is neither `GameOver.Parent` nor `GameOver.Device` (and record the actual value in the test name's assertion message).
  - Move `ParentTokenRejectionTests.ValidAlgorithms_ContainOnlyAsymmetricSignatures_WhenBearerIsConfigured` unchanged (it reads options; it must still pass).
  - `ParentTokenRejectionTests`: add `TokenProblem.Actor` (`shape.Claims["act"] = new Dictionary<string, string> { ["sub"] = "someone" }`) and `TokenProblem.MayAct` (`shape.Claims["may_act"] = ...same`) to the existing matrix; both expect `401` on every route.

- [ ] **Step 2: Run and see them fail**

Run: `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~ParentTokenRejectionTests"`
Expected: the `Actor` and `MayAct` cases fail with `200`/`201`; `BearerValidationTests` fails to compile.

- [ ] **Step 3: Implement**
  - `ParentAuthenticationBootstrap`: `services.AddAuthentication()` (no default scheme) then `.AddJwtBearer(ParentPolicies.Scheme, _ => { })`; configure with `BearerValidation.Configure(..., typeof(ParentTokenEvents))`. `ParentToken` = `AddAuthenticationSchemes(ParentPolicies.Scheme).AddRequirements(new CallerIdentityRequirement(ParentClaims.IdentityType))`; `ParentAccount` = the same plus `.RequireClaim(ParentClaims.ParentId)` (keep this claim requirement, the result handler keys on it).
  - `ParentTokenEvents` derives from `ProviderTokenEvents`; `IsParentToken` uses `HasForbiddenMarkers()` instead of the `IdTokenOnly` check; `RemoveInternalClaims` comes from `TokenClaims`; `ToIdentity` creates `new ClaimsIdentity(ParentClaims.IdentityType)`.
  - `ParentAuthorizationResultHandler.IsMissingParent` additionally requires an identity of type `ParentClaims.IdentityType` (ordinal). Without it, a device token on an endpoint that combines `ParentAccount` and `DeviceToken` fails the `gameover_parent_id` claim requirement and would get `parent-account-required`. The Task 5 separation tests pin it.

- [ ] **Step 4: Run all parent tests and see them pass**

Run: `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~Identity.Parents"` and the `GameOver.Identity.IntegrationTests` project.
Expected: all pass, including the unchanged S06 tests (`ParentOnly_Returns403WithProblemType_WhenNoAccount`, forged-claim tests).

### Task 3: Zitadel device token adapter

**Files:**
- Create: `src/server/modules/identity/GameOver.Identity.Application/IdentityProvider/IDeviceTokens.cs` (port, result union, errors)
- Create: `src/server/modules/identity/GameOver.Identity.Infrastructure/IdentityProvider/Zitadel/ZitadelDeviceTokens.cs`
- Modify: `src/server/modules/identity/GameOver.Identity.Infrastructure/IdentityProvider/Zitadel/ZitadelMachineIdentities.cs` (expose `FamilyMetadataKey` and `MetadataScope` as `internal const` for reuse, or move them to a small `ZitadelMetadata` static class in the same folder)
- Modify: `src/server/modules/identity/GameOver.Identity.Infrastructure/Bootstrap/IdentityInfrastructureBootstrap.cs` (`services.AddSingleton<IDeviceTokens, ZitadelDeviceTokens>()`)
- Test: `src/tests/integration/GameOver.Identity.IntegrationTests/Devices/ZitadelDeviceTokensTests.cs`
- Test fixtures: `src/tests/integration/GameOver.Identity.IntegrationTests/Devices/ZitadelV4_22Tokens.cs`

**Interfaces:**
- Produces:
  - `public interface IDeviceTokens { ReadDeviceTokenResult Read(IEnumerable<Claim> claims); }`
  - `public sealed record DeviceTokenFamily(Guid FamilyId);`
  - `public sealed record ForeignTokenShapeError : IError;`, `public sealed record FamilyClaimError : IError;`
  - `public union ReadDeviceTokenResult(DeviceTokenFamily, ForeignTokenShapeError, FamilyClaimError);`

- [ ] **Step 1: Write the fixtures and failing tests**
  - `ZitadelV4_22Tokens` (internal static, comment: recorded on 2026-12-13 from Zitadel v4.22.0 in the dev compose, JWT profile grant): `const string AccessTokenPayload` and `const string IdTokenPayload` as raw JSON copied from the spec's Constraints, with device ID `e371975e-4d71-462d-9d0a-a64296d2533f`, family `86effccf-3aa3-4be2-96f0-19a36b43f8cf` (`family_id` = `ODZlZmZjY2YtM2FhMy00YmUyLTk2ZjAtMTlhMzZiNDNmOGNm`), project `403699162316537860`, issuer `http://localhost:8080`. A helper `static IReadOnlyList<Claim> Claims(string payloadJson)` builds `new JsonWebToken($"{header}.{Base64UrlEncoder.Encode(payloadJson)}.")` and returns `[.. token.Claims]`, so the claims have the same types and value types the bearer handler produces.
  - Tests (payload variants derived from the access token JSON with `JsonNode` edits):
    - `Read_ReturnsFamily_WhenTokenIsRecordedAccessToken` (family `86effccf-...`)
    - `Read_ReturnsForeignShape_WhenTokenIsRecordedIdToken`
    - `Read_ReturnsForeignShape_WhenClientIdDiffersFromSubject`
    - `Read_ReturnsForeignShape_WhenClientIdIsMissing`
    - `Read_ReturnsForeignShape_WhenClientIdIsArray`
    - `Read_ReturnsForeignShape_WhenAzpIsPresent` (cases: `azp` = `sub`, `azp` = `web-panel`)
    - `Read_ReturnsFamilyClaimError_WhenMetadataIsMissing`
    - `Read_ReturnsFamilyClaimError_WhenMetadataIsArray` (the documented shape `[{"family_id": "..."}]`)
    - `Read_ReturnsFamilyClaimError_WhenFamilyIsNotBase64`
    - `Read_ReturnsFamilyClaimError_WhenFamilyIsNotGuid` (base64 of `not-a-guid`)
    - `Read_ReturnsFamilyClaimError_WhenFamilyIsNotDFormat` (base64 of the `N` format)
    - `Read_ReturnsFamilyClaimError_WhenFamilyKeyIsMissing`

- [ ] **Step 2: Run and see them fail**

Run: `dotnet test --project tests/integration/GameOver.Identity.IntegrationTests/GameOver.Identity.IntegrationTests.csproj --filter "FullyQualifiedName~ZitadelDeviceTokensTests"`
Expected: compile errors for the missing types.

- [ ] **Step 3: Implement `ZitadelDeviceTokens.Read`**

Steps as private methods: shape check (exactly one `client_id`, equal to the single `sub`, ordinal; no `azp`), then family (exactly one metadata claim; `JsonDocument.Parse` inside a narrow `catch (JsonException)` that returns `FamilyClaimError`; root is an object; `family_id` is a string; `Convert.TryFromBase64String`; ASCII decode; `Guid.TryParseExact(value, "D", ...)`). The class comment says why the shape is provider knowledge (spec, Identity application section).

- [ ] **Step 4: Run and see them pass**; also run `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj` (provider adapter rule must still pass).

### Task 4: `IdentifyDeviceQuery` (registry check and refusal logs)

**Files:**
- Create: `src/server/modules/identity/GameOver.Identity.Application/Devices/IdentifyDevice/IdentifyDeviceQuery.cs` (query, `IdentifiedDevice`, `FamilyMismatchError`, union)
- Create: `src/server/modules/identity/GameOver.Identity.Application/Devices/IdentifyDevice/IdentifyDeviceHandler.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Application/Devices/Specifications/DeviceIdentityByProviderAccount.cs` (with `RegisteredDevice` projection record)
- Test: `src/tests/unit/GameOver.Identity.UnitTests/Devices/IdentifyDeviceHandlerTests.cs`
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Devices/DeviceIdentityByProviderAccountTests.cs`

**Interfaces:**
- Consumes: `ProviderAccount(string Issuer, string Subject)`, `DeviceIdentity`, `DeviceIdentityStatus`, `IReadRepository<DeviceIdentity>.FirstOrDefault(ISpecification<T, TResult>, CancellationToken)`.
- Produces:
  - `public sealed record IdentifyDeviceQuery(ProviderAccount Account, Guid FamilyId) : IQuery<IdentifyDeviceResult>` (override `ToString()` like `IdentifyParentQuery`, so the logging behavior never prints the account).
  - `public sealed record IdentifiedDevice(Guid DeviceId, Guid FamilyId);`
  - `public sealed record FamilyMismatchError : IError;`
  - `public union IdentifyDeviceResult(IdentifiedDevice, NotFoundError, FamilyMismatchError);`
  - `public sealed record RegisteredDevice(Guid DeviceId, Guid FamilyId, DeviceIdentityStatus Status);`
  - `public sealed class DeviceIdentityByProviderAccount : Specification<DeviceIdentity, RegisteredDevice>` filtering `Issuer == account.Issuer && Subject == account.Subject`.

- [ ] **Step 1: Write the failing tests** (`IReadRepository<DeviceIdentity>` substitute, `FakeLogger<IdentifyDeviceHandler>`)
  - `Handle_ReturnsIdentifiedDevice_WhenActiveAndFamilyMatches`
  - `Handle_ReturnsNotFound_WhenNoRow`: and the single log entry is Information, contains no subject, issuer, or family value.
  - `Handle_ReturnsNotFound_WhenDeactivated`: Information log containing the device ID and no family value.
  - `Handle_ReturnsFamilyMismatch_WhenFamilyDiffers`: Warning log containing the device ID and neither family value.
  - `Handle_LogsNothing_WhenDeviceIsIdentified`.
  - Integration `DeviceIdentityByProviderAccountTests.FirstOrDefault_ReturnsRowOfSameIssuerAndSubject_WhenTwoIssuersShareSubject` (seed two rows through SQL; proves the issuer is part of the filter).

- [ ] **Step 2: Run and see them fail** (`dotnet test --project tests/unit/GameOver.Identity.UnitTests/GameOver.Identity.UnitTests.csproj --filter "FullyQualifiedName~IdentifyDeviceHandlerTests"`; expected compile errors).

- [ ] **Step 3: Implement the handler**: one `FirstOrDefault`, then guard returns for no row, not active, family differs; log messages are constant templates (`"Device token refused: unknown subject."`, `"Device token refused: device {DeviceId} is deactivated."`, `"Device token refused: family of device {DeviceId} differs from the registry."`). Handler is `public sealed`.

- [ ] **Step 4: Run and see them pass.**

### Task 5: `DeviceBearer` scheme, `DeviceTokenEvents`, and the device acceptance tests

**Files:**
- Create: `src/server/modules/identity/GameOver.Identity.Api/Devices/DeviceTokenEvents.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Api/Bootstrap/DeviceAuthenticationBootstrap.cs`
- Modify: `src/server/modules/identity/GameOver.Identity.Api/Bootstrap/IdentityModuleBootstrap.cs` (`.AddDeviceAuthentication()` after `.AddParentAuthentication()`)
- Modify test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/TestIssuer.cs` (`IssueDevice`, `IssueDeviceIdToken`)
- Create test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Devices/DeviceTokenTestHost.cs`
- Create test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Devices/DeviceTokenTests.cs`
- Create test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Devices/DeviceTokenSeparationTests.cs`

**Interfaces:**
- Consumes: Tasks 1 to 4 (`DevicePolicies`, `DeviceClaims`, `CallerIdentityRequirement`, `ProviderTokenEvents`, `BearerValidation`, `TokenClaims`, `IDeviceTokens`, `IdentifyDeviceQuery`), `FakeMachineIdentityProvider` (subjects `machine-{deviceId:N}`), `IDeviceIdentities`.
- Produces:
  - `internal sealed class DeviceTokenEvents : ProviderTokenEvents` with constructor `(IMediator mediator, IProviderAvailability availability, IDeviceTokens tokens, ILogger<DeviceTokenEvents> logger)`, registered scoped.
  - `DeviceAuthenticationBootstrap.AddDeviceAuthentication()`: `AddAuthentication().AddJwtBearer(DevicePolicies.Scheme, _ => { })`, `BearerValidation.Configure(..., typeof(DeviceTokenEvents))`, policy `DeviceToken` = `AddAuthenticationSchemes(DevicePolicies.Scheme).AddRequirements(new CallerIdentityRequirement(DeviceClaims.IdentityType))`.
  - `TestIssuer.IssueDevice(string subject, Guid familyId, Action<TokenShape>? configure = null)`: `AuthorizedParty = null`, `ClientId = subject`, metadata claim `{"family_id": base64(familyId "D")}` as a `Dictionary<string, string>`; `TestIssuer.IssueDeviceIdToken(string subject, Guid familyId)`: the recorded ID token shape (`azp` = subject, `aud` = `[Audience, subject]`, `at_hash`, `auth_time`, metadata).
  - `DeviceTokenTestHost.Create()`: database, `TestIssuer`, `FakeMachineIdentityProvider` replacing `IMachineIdentities`, fake logging; probes via an `IStartupFilter`: `GET /test/device-only` (`DeviceToken`, returns `{ deviceId, familyId }` from the extensions), `GET /test/parent-only` (`ParentAccount`), `GET /test/parent-and-device` (both `ParentAccount` and `DeviceToken`); `Task<DeviceIdentityModel> Pair(Guid deviceId, Guid familyId)` through `IDeviceIdentities.Create`, `Task Unpair(Guid deviceId)`.

- [ ] **Step 1: Write the failing acceptance tests**

`DeviceTokenTests`:
- `DeviceOnly_Returns200WithRegistryIds_WhenTokenIsValid`
- `DeviceOnly_Returns401_WhenSubjectIsUnknown`
- `DeviceOnly_Returns401_WhenIdentityIsDeactivatedAfterFirstRequest` (same token: `200`, `Unpair`, `401`)
- `DeviceOnly_Returns401_WhenFamilyDiffers` (cross-family: identity in family A, token with family B)
- `DeviceOnly_Returns401_WhenTokenIsInvalid` over `DeviceTokenProblem`: `MissingFamily`, `MetadataArray`, `FamilyNotBase64`, `ClientIdDiffers`, `ClientIdMissing`, `AzpIsSubject`, `ParentClient` (`azp` = `TestIssuer.ParentClientId`), `Actor`, `MayAct`, `AtHash`, `Nonce`, `RecordedIdTokenShape`, `Issuer`, `Audience`, `Expired`, `NotYetValid`, `NoSignature`, `Hmac`, `OtherKey`
- `Refusals_AreIdentical_WhenRegistryRefuses`: unknown subject, deactivated, family mismatch give equal status, equal `WWW-Authenticate` header values, and equal body bytes
- `DeviceOnly_ReturnsRegistryIds_WhenTokenForgesInternalClaims` (cases `gameover_device_id`, `GAMEOVER_DEVICE_ID`, `gameover_device_family_id`)
- `DeviceOnly_Returns500_WhenProviderMetadataIsUnavailable`
- `Logs_ContainNoTokenValues_WhenUnknownOrShapeIsRefused` (no token, subject, family string in any log text)
- `Logs_ContainOnlyDeviceId_WhenDeactivatedOrMismatchIsRefused` (device ID present; token string and family values absent; levels Information and Warning)
- `Logs_ContainFamilyClaimWarning_WhenFamilyClaimIsMalformed` (Warning, distinct message, no IDs)

`DeviceTokenSeparationTests`:
- `DeviceOnly_Returns401_WhenParentTokenWithAccountIsUsed`
- `ParentEndpoints_Return401_WhenDeviceTokenIsUsed` (cases `GET /api/v1/parents/me`, `POST /api/v1/parents`, `GET /test/parent-only`)
- `ParentAndDevice_Returns403_WhenDeviceTokenIsAlone` (assert the body is not the `parent-account-required` problem)
- `ParentAndDevice_Returns403_WhenParentTokenIsAlone` (parent with account; assert the body is not the `parent-account-required` problem)
- `DeviceOnly_Returns401_WhenParentTokenForgesDeviceClaims`

- [ ] **Step 2: Run and see them fail**

Run: `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~Identity.Devices.DeviceToken"`
Expected: compile errors, then (after a stub scheme) `401`/`500` where `200` is expected.

- [ ] **Step 3: Implement `DeviceTokenEvents.TokenValidated`**

Order from the spec: `RemoveInternalClaims`; `HasForbiddenMarkers` refuses (Information log, reason only); `_tokens.Read(principal.Claims)`: `ForeignTokenShapeError` refuses with Information, `FamilyClaimError` refuses with the distinct Warning; `ToProviderAccount()` (null refuses); send `IdentifyDeviceQuery`; on `IdentifiedDevice` add `new ClaimsIdentity([deviceId claim, familyId claim], DeviceClaims.IdentityType)`; every refusal calls `context.Fail` with one `private const string InvalidToken = "Invalid device token."`. A `switch` expression over each union with a `null` arm.

- [ ] **Step 4: Run all Identity tests and see them pass**

Run: `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~Identity"`
Expected: all pass.

### Task 6: Endpoint authorization test

**Files:**
- Create test: `src/tests/integration/GameOver.Host.IntegrationTests/Authorization/EndpointAuthorization.cs` (the check)
- Create test: `src/tests/integration/GameOver.Host.IntegrationTests/Authorization/EndpointAuthorizationTests.cs`

**Interfaces:**
- Consumes: `GameOverFactory`, `ParentPolicies`, `DevicePolicies`.
- Produces: `internal static class EndpointAuthorization { static IReadOnlyList<string> Violations(IEnumerable<Endpoint> endpoints); }` returning one text per violation (`"<display name>: no policy"`, `"<display name>: parent and device"`).

Rules of the check, per `RouteEndpoint` in `EndpointDataSource.Endpoints`:
- Allowed without a policy: endpoints with `IAllowAnonymous` metadata, and the allowlist `AnonymousEndpoints` = `/health/live`, `/health/ready`, plus static asset endpoints (identify them by their metadata type from `MapStaticAssets`; confirm the type while implementing and name it in a comment).
- Otherwise at least one `IAuthorizeData` with a non-empty `Policy`, or an `AuthorizationPolicy` metadata item with schemes.
- Parent kind: policy `ParentToken` or `ParentAccount`, or scheme `ParentBearer`; device kind: policy `DeviceToken` or scheme `DeviceBearer`. Both kinds on one endpoint is a violation.

- [ ] **Step 1: Write the failing tests**
  - `Violations_ReturnsNone_WhenProductionHostIsBuilt`: a plain `GameOverFactory` (no probe filters), endpoints from `factory.Services.GetRequiredService<EndpointDataSource>()` after `CreateClient()`.
  - `Violations_ReportsBoth_WhenPlantedEndpointsAreMapped`: a separate `GameOverFactory` instance with an `IStartupFilter` that maps `/planted/no-policy` with `RequireAuthorization()` and `/planted/both` with `RequireAuthorization(ParentPolicies.ParentToken, DevicePolicies.DeviceToken)`; asserts exactly those two violations, with their kinds.
  - `Violations_AllowsAnonymous_WhenEndpointAllowsAnonymous`: planted `/planted/anonymous` with `AllowAnonymous()` reports nothing.

- [ ] **Step 2: Run and see them fail** (compile errors first).

- [ ] **Step 3: Implement `EndpointAuthorization.Violations`.**

- [ ] **Step 4: Run and see them pass**

Run: `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~EndpointAuthorization"`

### Task 7: Documentation

**Files:**
- Modify: `docs/backlog/epics/E02-identity.md` (S04 status `Done` once verified; notes: link to spec and plan, observed token shapes, owner decisions of 2026-12-13 including Q1 to Q4 and the security review)
- Modify: `docs/architecture/decisions/0024-external-identity-provider.md` (implementation note for E02-F05-S04: two schemes without default, caller identities, per-request registry check, positive shape in the adapter, observed metadata object versus documented array)
- Modify: `docs/architecture/security-and-privacy.md` section 4 (device token validation, `act`/`may_act` refused for both kinds) and the residual risks from the spec
- Modify: `docs/operations/test-scenarios/e2e/server/device-identities.md` (new scenario `SRV-DID-04` A device token is accepted until unpairing, Status Manual, Source E02-F05-S04, runnable once E04 endpoints exist; observes the metadata shape on Zitadel upgrades)
- Modify: `.agents/rules/backend.md` (one line: every endpoint names a policy or is on the anonymous allowlist of the endpoint authorization test; no endpoint combines parent and device policies) only if the owner agrees in review, since it is a new rule line

- [ ] **Step 1: Edit the files as listed.** OpenAPI document and Bruno: no change expected; confirm the host build leaves `src/server/host/openapi/gameover-api-v1.json` unchanged (`git status`).

### Task 8: Definition of done

- [ ] `dotnet csharpier format <changed paths>` then `dotnet csharpier check .` from `src/`: no changes reported.
- [ ] `dotnet build GameOver.slnx`: 0 warnings, 0 errors.
- [ ] `dotnet test --solution server.slnf`: all pass.
- [ ] `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`: all pass.
- [ ] `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`: no warnings or errors.
- [ ] `git status`: only the intended files; no `.scratch` file, no OpenAPI change.

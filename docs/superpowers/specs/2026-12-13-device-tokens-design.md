# API accepts device tokens: design

Story: [E02-F05-S04](../../backlog/epics/E02-identity.md#e02-f05-s04-api-accepts-device-tokens). Architecture: [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md), [ADR-0013](../../architecture/decisions/0013-expected-errors-as-unions.md), [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md), [security-and-privacy](../../architecture/security-and-privacy.md) section 4. Builds on [E02-F05-S06](2026-12-10-parent-tokens-design.md) and [E02-F05-S03](2026-12-12-device-machine-identities-design.md).

Revised on 2026-12-13 after the owner's security review (findings M1, M2, L1 to L6; see "Security review" at the end) and the owner's corrections and decisions on it (Q1 to Q4).

## Intent

A paired PC calls the API with the access token it got from the provider through the JWT profile grant. The API validates the token, maps it to our device ID and family ID through Identity, and refuses it at once when the device identity is deactivated, even while the token is still valid at the provider. Later device endpoints (E04, E06) only name a policy and read our IDs from the principal.

## Goals

- Validate device access tokens like parent tokens: issuer, audience, lifetime, asymmetric signature with keys from discovery.
- Accept only tokens of the shape the provider issues to a PC through the JWT profile grant, checked positively, not by deny rules.
- Map issuer and subject to an active device identity in `identity.device_identities`; refuse (401) an unknown subject, a deactivated identity, and a token whose family differs from the stored family, with identical responses.
- Keep parent and device tokens apart, also when an endpoint combines policies or schemes.
- Read provider-specific claims only in the Zitadel adapter.
- Expose our device ID and family ID to later endpoints through Identity `Contracts`.

## Non-goals

- Device endpoints (`GET /api/v1/devices/me` is E04-F01-S01). Tests use a probe endpoint mapped only in the test host.
- The request context with the caller's family and the EF Core query filters (E03-F01-S02).
- SignalR authentication for devices (E06-F07, E11).
- Key rotation, rate limiting per device, sender-constrained tokens (residual risks below).
- Metrics and alerting (no metrics pipeline exists yet; owner decision Q3).

## Anti-goals

- Any cache of the device lookup: it would let a deactivated device through until the entry expires.
- Provider claim names or provider token shapes outside the Zitadel adapter.
- Trusting the token's family without the registry check, or the registry without the token's family.
- Values read from token claims in our own log lines (token, subject, family, client). The JwtBearer handler's own validation-failure logs can contain the token's issuer or audience (for example the IDX10205 and IDX10206 messages); that is an observation about the library's messages, not verified here. An own log line may carry only our device ID taken from the registry row. In Zitadel that value equals the token's `sub`; this is accepted, because the rule against provider subjects outside Identity exists for portability (ADR-0024), not secrecy, and the device ID is pseudonymous.

## Constraints

- Real Zitadel v4.22.0 tokens, recorded on 2026-12-13 against the dev compose (manual harness in the git-ignored `.scratch/`), from one JWT profile grant with the scopes of `DeviceIdentityModel`:
  - Access token: `iss` = authority, `sub` = `client_id` = our device ID, no `azp`, `aud` = `[project ID]`, `exp - iat` = 900 s, no `at_hash`, no `auth_time`, `"urn:zitadel:iam:user:metadata": {"family_id": "<base64 of the family ID in D format>"}`.
  - ID token (returned because of scope `openid`): same `iss`, `sub`, `client_id`, and metadata; `azp` = device ID; `aud` = `[project ID, device ID]`; `at_hash` and `auth_time` present; `exp - iat` = 0 s. It passes audience validation (project ID in `aud`) and the lifetime check within the 1 minute clock skew, so it must be refused by shape: `at_hash` is an ID-token-only claim, and `azp` present is outside the access token shape.
  - No refresh token.
  - Zitadel's [claims page](https://zitadel.com/docs/apis/openidoauth/claims) shows the metadata claim as an array; the observed tokens have an object, and the adapter follows the observed shape.
- Same `IdentityProvider` options as parents: device tokens carry the project ID as audience, so no new setting.
- ASP.NET Core merges the principals of every scheme of an endpoint's combined policies and checks the union of requirements ([limiting identity by scheme](https://learn.microsoft.com/en-us/aspnet/core/security/authorization/limitingidentitybyscheme)). A policy that only requires an authenticated user is therefore satisfied by any scheme on the same endpoint.
- `ClaimsIdentity.FindFirst` and `RequireClaim` compare claim types case-insensitively ([ClaimsIdentity source](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Security.Claims/src/System/Security/Claims/ClaimsIdentity.cs)).

## Approaches

Owner decision of 2026-12-13 (chat): approach 1.

1. A second JWT bearer scheme `DeviceBearer` with its own events and a policy `DeviceToken` bound to that scheme (chosen). Separation rests on two things: each policy names one scheme, and each policy requires the caller identity that only its own events add (M1), so combining policies or schemes on one endpoint cannot let one token kind through as the other.
2. One bearer scheme that branches on the token kind and adds either parent or device claims. Rejected: every parent policy would then need to check the token kind.
3. A forwarding policy scheme that picks the scheme from the unvalidated `client_id`. Rejected: parsing before validation for no gain over 1.

## Design

### Authentication

- Identity's Api bootstrap adds `AddJwtBearer(DevicePolicies.Scheme)` with the same validation parameters as the parent scheme (shared builder: authority metadata, audience, lifetime with 1 minute skew, signed tokens, asymmetric algorithms only, `MapInboundClaims = false`) and `EventsType = typeof(DeviceTokenEvents)`.
- No default scheme (architect's call, accepted by the review). Every policy names its scheme, so the authorization middleware authenticates with exactly that scheme and the schemes never run for each other. Consequences, intended (L3):
  - An endpoint with `RequireAuthorization()` and no named policy, or `[Authorize]` without a policy, fails with `InvalidOperationException` (no scheme to challenge), so a 500, not a 401. The endpoint authorization test below catches such an endpoint before it ships.
  - `HttpContext.User` is empty in every middleware before authorization. A later feature that needs the caller earlier (per-device rate limiting, log enrichment, SignalR) authenticates with a named scheme itself.
- `DeviceTokenEvents.MessageReceived`: the same provider availability check as parents (an unavailable provider is a 500, not a 401). Shared with `ParentTokenEvents` through a small helper.
- `DeviceTokenEvents.TokenValidated`:
  1. Remove internal claims (parent and device claim names, case-insensitive) from the token identity.
  2. Refuse standard markers that never belong to a device access token: `act` or `may_act` ([RFC 8693 section 4](https://www.rfc-editor.org/rfc/rfc8693#section-4)), and the ID-token-only claims `nonce`, `at_hash`, `c_hash`. The `act` and `may_act` check lives in the shared helper and `ParentTokenEvents` applies it too (Q4, in scope): impersonating a parent has more impact than impersonating a device.
  3. Ask the port `IDeviceTokens` (below) to read the token. The Zitadel adapter checks the provider's device token shape positively and returns the family, or an error for a foreign shape or a missing or malformed family.
  4. Send `IdentifyDeviceQuery(ProviderAccount Account, Guid FamilyId)`.
  5. On `IdentifiedDevice(DeviceId, FamilyId)` add a separate API identity (below); on any error `context.Fail` with one constant message (401).
- All registry refusals (unknown subject, deactivated, family mismatch) and shape refusals produce the same 401: same status, same `WWW-Authenticate` value (`Bearer error="invalid_token"`), empty body (L4). Validation failures of the JWT handler itself (expired, bad signature) keep the handler's standard `error_description`, which reveals nothing about the registry.

### Caller identities (M1, L1)

- Each events class adds its claims in a separate `ClaimsIdentity` whose `AuthenticationType` names the caller kind: `ParentClaims.IdentityType = "GameOver.Parent"`, `DeviceClaims.IdentityType = "GameOver.Device"`. The token's own identity gets its type from `TokenValidationParameters.AuthenticationType`, which the API leaves unset (the handler then uses its default, `AuthenticationTypes.Federation`, the observed value is the literal string `AuthenticationTypes.Federation`, pinned by `TokenIdentity_HasNoCallerIdentityType_WhenTokenIsValidated`). Either way no claim in the token can influence it.
- A requirement `CallerIdentityRequirement(identityType)` passes only when the principal has an identity whose `AuthenticationType` equals that type (`StringComparison.Ordinal`). `ParentToken` = scheme `ParentBearer` + `CallerIdentityRequirement(GameOver.Parent)`; `ParentAccount` = that + `RequireClaim(gameover_parent_id)` (kept for `ParentAuthorizationResultHandler`); `DeviceToken` = scheme `DeviceBearer` + `CallerIdentityRequirement(GameOver.Device)`. A device token on an endpoint that also names a parent policy still lacks the parent identity, so it is refused; the same holds the other way.
- The `Contracts` extensions (`ParentId`, `IsEmailVerified`, `VerifiedEmail`, `DeviceId`, `DeviceFamilyId`) read only from the identity of their caller kind, never through `principal.FindFirst`. A claim in the token identity, in any letter case, is never seen through them, even if stripping missed it.
- `ParentClaims.All` and `DeviceClaims.All` use `StringComparer.OrdinalIgnoreCase`; both events classes strip both sets.
- This changes S06 code (the parent identity, its policies, and its extensions); parent behavior stays the same and the existing parent tests run unchanged.

### Sequence

```mermaid
sequenceDiagram
    autonumber
    participant PC as PC (Windows service)
    participant Z as Zitadel
    participant AZ as Authorization middleware<br/>(policy DeviceToken)
    participant JB as JwtBearer handler<br/>(scheme DeviceBearer)
    participant EV as DeviceTokenEvents
    participant AD as IDeviceTokens<br/>(Zitadel adapter)
    participant H as IdentifyDeviceHandler
    participant DB as identity.device_identities
    participant EP as Device endpoint

    PC->>Z: POST /oauth/v2/token (JWT profile grant, assertion signed by PC key)
    Z-->>PC: access token (sub = client_id = device ID, family_id metadata, 15 min)
    PC->>AZ: GET /api/v1/devices/... Authorization: Bearer token
    Note over AZ: No default scheme: the policy names DeviceBearer, so only it runs
    AZ->>JB: authenticate
    JB->>EV: MessageReceived
    EV->>Z: discovery and keys (cached, needed for validation)
    alt provider unavailable
        EV-->>PC: 500
    end
    JB->>JB: validate issuer, audience, lifetime, signature, algorithm
    alt token invalid
        JB-->>AZ: fail
        AZ-->>PC: 401
    end
    JB->>EV: TokenValidated
    EV->>EV: strip internal claims, refuse act, may_act, ID-token claims
    EV->>AD: Read(claims)
    AD->>AD: positive shape: client_id = sub, no azp, metadata object
    AD-->>EV: family ID, or foreign shape, or family missing
    EV->>H: IdentifyDeviceQuery(issuer, subject, token family)
    H->>DB: row by (issuer, subject)
    DB-->>H: device ID, family ID, status, or none
    alt no row or deactivated
        H-->>EV: NotFoundError
        EV-->>AZ: fail (same 401)
        AZ-->>PC: 401
    else family different
        H-->>EV: FamilyMismatchError
        EV-->>AZ: fail (same 401)
        AZ-->>PC: 401
    else match
        H-->>EV: IdentifiedDevice(device ID, family ID)
        EV->>EV: add identity GameOver.Device with gameover_device_id, gameover_device_family_id
        EV-->>AZ: authenticated
        AZ->>AZ: policy requires identity GameOver.Device
        AZ->>EP: invoke
        EP-->>PC: 200 (reads principal.DeviceId, DeviceFamilyId)
    end
```

A parent token on a device endpoint fails the positive shape check (its `azp` is `web-panel`, and `client_id` is not `sub`), and even without that check its subject has no device row. A device token on a parent endpoint runs only `ParentBearer`, which refuses it because its client is not `web-panel`. On an endpoint that combines both policies, each token lacks the other kind's caller identity.

### Identity application

- Port `IDeviceTokens` in `Identity.Application/IdentityProvider/`: `ReadDeviceTokenResult Read(IEnumerable<Claim> claims)`, `union ReadDeviceTokenResult(DeviceTokenFamily, ForeignTokenShapeError, FamilyClaimError)`. Takes BCL `Claim`s so the application layer needs no ASP.NET or JWT library. Why the shape check is in the adapter: `client_id = sub` is how Zitadel issues JWT profile grant tokens; another provider issues device tokens differently (for example client credentials with an application client ID), so the shape is provider knowledge (ADR-0024).
- Query `Identity.Application/Devices/IdentifyDevice/`: `IdentifyDeviceQuery`, `IdentifyDeviceHandler`, `union IdentifyDeviceResult(IdentifiedDevice, NotFoundError, FamilyMismatchError)`, spec `DeviceIdentityByProviderAccount` (issuer, subject; projects device ID, family ID, status; backed by the existing unique index). The handler decides: no row or not active gives `NotFoundError`; a different family gives `FamilyMismatchError`. One query per request, no cache, no write.
- Logging of refusals (owner decisions Q2, Q3). Our own log lines carry only the device ID from the registry row, never a value read from token claims. Success logs nothing per request. No sampling: a deactivated user gets no new tokens, so a flood lasts at most one token lifetime.

  | Refusal | Level | Content |
  |---|---|---|
  | `ForeignTokenShapeError` (adapter), `act`/`may_act`/ID-token claims | Information | reason only (a misrouted parent token makes this noisy, so not Warning) |
  | `FamilyClaimError` (adapter) | Warning, distinct message | reason only; needs a validly signed token, so outsiders cannot flood it; an alert can watch it later |
  | Unknown subject (no row) | Information | reason only |
  | Deactivated identity | Information | reason and device ID from the row |
  | Family mismatch | Warning | reason and device ID from the row (integrity event between provider and registry) |

### Zitadel adapter

`ZitadelDeviceTokens` in `Identity.Infrastructure/IdentityProvider/Zitadel/` checks the observed access token shape positively:

- `client_id` present, exactly one, equal to `sub`;
- `azp` absent (the observed access token has none; the ID token has `azp` = `sub` and is refused here too);
- exactly one `urn:zitadel:iam:user:metadata` claim, a JSON object, with a string `family_id` that is base64 of a `D` format GUID.

A failed `client_id` or `azp` check gives `ForeignTokenShapeError`; a failed metadata check gives `FamilyClaimError`. The claim and key names stay in the adapter next to `FamilyMetadataKey`. The unit tests use the recorded Zitadel v4.22.0 access and ID token payloads as fixtures, named with the version (L6).

### Contracts

`GameOver.Identity.Contracts.Devices`:

- `DeviceClaims`: `IdentityType = "GameOver.Device"`, `DeviceId = "gameover_device_id"`, `FamilyId = "gameover_device_family_id"`, `All` (case-insensitive).
- `DevicePolicies`: `Scheme = "DeviceBearer"`, `DeviceToken = "DeviceToken"`.
- `extension(ClaimsPrincipal principal)`: `DeviceId` and `DeviceFamilyId` (`Guid?`), read from the `GameOver.Device` identity only.

`GameOver.Identity.Contracts.Parents` gains `ParentClaims.IdentityType = "GameOver.Parent"`; its extensions read from that identity only.

### Tests

Integration (`GameOver.Host.IntegrationTests`, PostgreSQL in Testcontainers, local test issuer):

- The test issuer gains device access token and device ID token shapes copied from the recorded tokens.
- A probe `GET /test/device-only` with policy `DeviceToken`, and a probe `GET /test/parent-and-device` with both `ParentAccount` and `DeviceToken` (the realistic parent policy), mapped only in the test host. Because `ParentAccount` also requires `gameover_parent_id`, a device token alone fails that claim requirement too; `ParentAuthorizationResultHandler` therefore reports `parent-account-required` only when a `GameOver.Parent` identity is present. The device probe returns the principal's device ID and family ID.
- Device identities are created through `IDeviceIdentities` with the existing fake machine identity provider.
- Accepted: an active identity with the matching family gets `200` and our IDs.
- Refused with `401`:
  - registry: unknown subject; deactivated identity, with the same token that got `200` before deactivation; another family (cross-family);
  - shape: missing family claim; malformed family claim (array, not base64, not a GUID); `client_id` different from `sub`; `client_id` missing; `azp` present (foreign client, and `azp` = `sub`); token issued to the parent client; `act` present; `may_act` present; ID token claims (`at_hash`, `nonce`); the recorded device ID token shape;
  - standard: another issuer; another audience; expired; not yet valid; unsigned; HMAC; unknown key.
- Identical refusals: unknown subject, deactivated identity, and family mismatch give byte-identical status, `WWW-Authenticate`, and body.
- Separation:
  - a parent token (with account) gets `401` on the device probe;
  - a device token gets `401` on `GET /api/v1/parents/me`, `POST /api/v1/parents`, and the parent probe;
  - the combined probe gives `403` to a device token alone and to a parent token alone (the other scheme fails, but the merged principal is authenticated, so the failed `CallerIdentityRequirement` is a forbid), and the response is not the `parent-account-required` problem of `ParentAuthorizationResultHandler`.
- Parent impersonation (Q4): a parent token with `act` and one with `may_act` get `401` on `GET /api/v1/parents/me`.
- Forged internal claims: `gameover_device_id`, `gameover_device_family_id`, and their upper-case variants in a device token are not visible through the extensions (registry values are); the same for the parent claim names in parent tokens (extends the existing S06 forged-claim tests); device claim names in a parent token do not open the device probe.
- Unavailable provider metadata gives `500`.
- Logs: unknown-subject and shape refusals contain no token, subject, or family ID; deactivated and family-mismatch refusals contain the device ID and nothing else from the token; levels as in the logging table.
- Endpoint authorization test (L3, M1; owner decision Q1), in `GameOver.Host.IntegrationTests`:
  - builds the production host with all modules mapped and checks every endpoint in `EndpointDataSource`, not only `/api/v1`, so later hubs and other routes are covered;
  - every endpoint names a policy or is on an explicit allowlist of intentionally anonymous endpoints (today `/health/live`, `/health/ready`, static assets);
  - no endpoint names both a parent and a device policy or scheme;
  - planted violations (no policy, both kinds) run in a separate host instance, so they never appear in the real host's endpoint list, and prove the check reports both.
- Existing parent tests pass unchanged.

Unit: `ZitadelDeviceTokens` shapes with the recorded fixtures; `IdentifyDeviceHandler` cases; `CallerIdentityRequirement` (ordinal: a case variant of the type does not pass); principal extensions with a forged claim in the token identity; the token identity produced by the bearer validation settings has an `AuthenticationType` that is neither `GameOver.Parent` nor `GameOver.Device`.

### Documentation

- Backlog: S04 status and notes (observed token shapes, decisions, review).
- ADR-0024: implementation note for E02-F05-S04 (schemes, caller identities, registry check per request, positive device token shape in the adapter, metadata shape observed versus documented).
- `security-and-privacy.md` section 4: how the API validates device tokens; the residual risks below.
- E2E: a scenario in `docs/operations/test-scenarios/e2e/server/` for a device token on a device endpoint before and after unpairing, runnable once E04 endpoints exist; it also guards the metadata shape on Zitadel upgrades (L6).
- OpenAPI and Bruno: no change (no public endpoint is added).

## Residual risks (recorded in `security-and-privacy.md`)

- Device tokens are bearer tokens, not sender-constrained. The private key is protected with DPAPI (machine scope), so a child with local administrator rights can extract it and get tokens until the device is unpaired; the registry check does not help while the device is active. Options for later: treat device reports as untrusted data (already the principle), a non-exportable TPM key (Microsoft Platform Crypto Provider), DPoP.
- Family query filters (E03-F01-S02) do not isolate devices within one family. Every device endpoint needs a test that device A cannot reach data of device B in the same family.
- Unpairing deactivates the provider user before the registry row; a token is accepted in that window (seconds).
- The registry query runs only after signature validation, so anonymous callers cannot cause database load through it.
- Token exchange with impersonation: if it were enabled in the Zitadel instance, it could issue a token with `sub` = a device or a parent; both schemes refuse `act` and `may_act`, and the device scheme also checks the positive shape. Whether it is enabled is not verified (hypothesis); the dev compose bootstrap does not configure it.

## Owner decisions on the review questions (2026-12-13)

- Q1. The endpoint authorization test lives in `GameOver.Host.IntegrationTests`: endpoint metadata exists only in a built host, while `GameOver.ArchitectureTests` scans assemblies statically. It covers every endpoint of the production host, with an allowlist of intentionally anonymous endpoints; planted violations run in a separate host instance.
- Q2. Refusal log levels as in the logging table; only the device ID from the registry row is logged; no sampling.
- Q3. No metric in S04 (no metrics pipeline exists). A distinct Warning for `FamilyClaimError`, version-pinned fixtures, and the e2e scenario; `ForeignTokenShapeError` stays at Information.
- Q4. Refusing `act` and `may_act` in parent tokens is part of S04: S04 already changes the parent code, and the check is a few lines and two tests.

## Security review

Owner's review of 2026-12-13 and how the design answers it:

| Finding | Answer |
|---|---|
| M1 separation collapses when policies are combined | Caller identities with an ordinal `CallerIdentityRequirement` on every parent and device policy; combined-policy probe test (`403`, not `parent-account-required`); endpoint authorization test over the whole host (Q1) |
| M2 deny rules instead of positive shape | Positive shape in the adapter (`client_id = sub`, no `azp`, metadata object); `act`, `may_act`, ID-token claims refused in the events; `act` and `may_act` also refused for parents (Q4); tests per case |
| L1 case of internal claim names | Case-insensitive sets; extensions read only from the caller identity; upper-case forged claim tests |
| L2 device ID token shape | Recorded (Constraints); refused by `at_hash` and by `azp` present; test with the recorded shape |
| L3 no default scheme | Consequences recorded; endpoint authorization test |
| L4 indistinguishable refusals | One failure message, byte-identical response test |
| L5 logging | Logging table: device ID from the registry row only, never a token value; levels per Q2; narrowed log test |
| L6 metadata shape change | Version-pinned fixtures, e2e scenario, distinct Warning for `FamilyClaimError` (Q3) |
| Residual risks | Recorded above and in `security-and-privacy.md` |

## Left to the builder

- Names of internal types and the shared helper, within the rules files.
- Whether the device probes live in the existing test host or a device test host.

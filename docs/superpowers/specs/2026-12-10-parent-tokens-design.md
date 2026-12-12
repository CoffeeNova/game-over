# API accepts parent tokens: design

Story: [E02-F05-S06](../../backlog/epics/E02-identity.md#e02-f05-s06-api-accepts-parent-tokens). Architecture: [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md), [security-and-privacy](../../architecture/security-and-privacy.md) section 4.

## Intent

The API becomes an OAuth resource server for parents. A parent signs in at the identity provider (Zitadel today), the panel host sends the parent's access token, and the API maps the provider's issuer and subject to our parent ID. Everything after authentication works with our parent ID only, so a provider switch changes configuration and one adapter.

## Goals

- Validate parent access tokens: issuer, audience, lifetime, signature with keys from the provider's discovery document, and the client the token was issued to.
- An explicit, idempotent `POST /api/v1/parents` creates the parent account for the caller's issuer and subject; parallel calls create one account.
- `GET /api/v1/parents/me` returns our parent ID and whether the email is verified, or `404` before the account exists.
- Every other parent endpoint requires an existing account (`403` with a problem type otherwise).
- Know whether the parent's email is verified, from the access token or the provider's userinfo endpoint.
- Give other modules our parent ID and the verified flag through Identity `Contracts`.
- A port for provider account operations (delete the account, end sessions) with a Zitadel adapter, isolated by an architecture test.

## Non-goals

- Device tokens (E02-F05-S04), device identities (E02-F05-S03).
- Switching off the built-in registration (E02-F01-S06).
- Family membership checks (E03-F01-S02). Parent tokens carry no family claim.
- Invite codes (E14-F01) and terms acceptance (E13-F01) at account creation; they extend `POST /api/v1/parents` later.
- Any caller of the provider port (erasure, sign out everywhere): later stories.
- Restricting which Zitadel paths are public (added to E02-F05-S07) and a custom registration page (new backlog story).
- Token validation from the compose `api` container (see Configuration).

## Anti-goals

- Writes in the authentication path. Authentication only reads; only `POST /api/v1/parents` creates an account.
- Storing the parent's email, name, or verified flag. The provider holds them (owner decision of 2026-12-10).
- Provider-specific claim or API names outside the Zitadel adapter.
- Any personal data in logs, including in exception messages.

## Constraints

- ADR-0024: standard OIDC and JWT only; our IDs are ours; ports in `Identity.Application`, adapter in `Identity.Infrastructure`; integration tests never start the provider.
- Backend rules: options from environment variables, validated at start; commands (`migrate`, `cleanup`) validate them too; Api projects use Infrastructure only in `Bootstrap`; Mediator handlers `public sealed`; expected errors as `union`.
- Zitadel access tokens (JWT) carry `iss`, `sub`, `aud`, `azp`, `exp`, `iat`, `nbf`, `jti`, but no `email` or `email_verified`; `aud` holds the project ID and the IDs of all clients of the project ([claims](https://zitadel.com/docs/apis/openidoauth/claims)). So audience alone does not reject a token of another client of the same project.

## Approaches

Owner decisions of 2026-12-10 (chat):

1. Account creation: an explicit, idempotent `POST /api/v1/parents` that the panel calls after the first sign-in (chosen). Rejected: creating the account implicitly at the first valid token on any endpoint (a hidden write on `GET` and `DELETE` against [RFC 9110 9.2.1](https://www.rfc-editor.org/rfc/rfc9110#section-9.2.1), and no way to take the invite code and terms acceptance that E14-F01 and E13-F01 need); creating it when the provider reports a registration (a provider webhook: provider-specific, needs the provider to reach the API, and creates accounts for people who never use the product).
2. Endpoint to read the caller: `GET /api/v1/parents/me`, also needed by the panel host (E09-F11).
3. Email: nothing stored; the verified flag is read per request.
4. Token validation: `Microsoft.AspNetCore.Authentication.JwtBearer` (MIT) versus hand-written validation on `Microsoft.IdentityModel`.
5. Verified flag source: a standard `email_verified` claim in the access token when present, otherwise the userinfo endpoint, cached until the token expires plus the configured clock skew (a token accepted within the skew keeps its cache entry). An ID token presented as an access token is rejected by its ID-token-only claims (`nonce`, `at_hash`, `c_hash`) as defence in depth, because the Zitadel access token audience can include the project ID by default and an ID token then passes the audience check; this is not a complete marker and is to be compared with real Zitadel tokens (E15). Rejected: sending the ID token to the API (its audience is the client, not the API, [OIDC Core 2](https://openid.net/specs/openid-connect-core-1_0.html#IDToken)); a Zitadel Action that adds the claim (provider-specific code; Actions V1 are being replaced by V2, which call an endpoint we would host on every token issuance). An Action can still be added later without API changes.
6. Exposing Zitadel: the public surface is limited at the reverse proxy in E02-F05-S07; registration through our API was rejected because it would bring password handling back into the API against ADR-0024.

## Design

### Authentication

- Identity's Api bootstrap registers authentication with one JWT bearer scheme `Parent` (default scheme). The host calls `UseAuthentication()` and `UseAuthorization()`.
- Validation parameters: `Authority` from configuration; issuer from the discovery document; `ValidAudience` from configuration; lifetime with 1 minute clock skew (architect's call; default is 5 minutes, tokens live 15); `RequireSignedTokens`; `ValidAlgorithms` limited to asymmetric algorithms (`RS256`, `RS384`, `RS512`, `PS256`, `PS384`, `PS512`, `ES256`, `ES384`, `ES512`), so `alg: none` and HMAC tokens fail; `MapInboundClaims = false` so claim names stay as issued.
- Client check in `OnTokenValidated`: `azp` must equal `IdentityProvider:ParentClientId` (the `web-panel` client); a token without `azp` falls back to the RFC 9068 `client_id` claim. A mismatch fails authentication (401). This rejects tokens issued to another client and device tokens (JWT profile grant tokens are not issued to `web-panel`).
- Discovery, JWKS, and userinfo go through one named `HttpClient` (`identity-provider`), used as the JWT bearer backchannel and by the userinfo client. Tests replace its primary handler with an in-memory test issuer.
- `RequireHttpsMetadata` is off only in Development and Testing.

### Request identity (read only)

After the client check, `OnTokenValidated` sends the query `IdentifyParentQuery(Issuer, Subject, AccessToken, ExpiresAt, EmailVerifiedClaim?)` and adds claims to the principal: `gameover_parent_id` when an account exists, and `gameover_email_verified` always. Handler in `Identity.Application/Parents/IdentifyParent/`:

1. Parent ID: one lookup of the login row (`identity.user_logins`, primary key `login_provider` = issuer, `provider_key` = subject). Not cached, so an account created by `POST` is seen by the next request with the same token.
2. Verified flag: the access token's `email_verified` claim when present. Otherwise the provider's userinfo endpoint (from discovery), called with the access token; the answer is cached in memory under the SHA-256 of the token until the token expires, so each token causes at most one userinfo call per API instance. A userinfo `sub` different from the token's subject fails authentication ([OIDC Core 5.3.2](https://openid.net/specs/openid-connect-core-1_0.html#UserInfoResponse)). A provider failure is an infrastructure exception (500 through the global handler).
3. A missing `email_verified` (in the token and in userinfo, for example when the client did not request the `email` scope) counts as `false` (architect's call: gates on verification fail closed). Clients must request the scopes `openid email`; Bruno, local development, and the e2e scenario say so.

### Account creation

`POST /api/v1/parents`, policy `ParentToken`, no body. Command `CreateParentCommand(Issuer, Subject)` in `Identity.Application/Parents/CreateParent/`:

1. A transaction-level advisory lock on the key `external-login:{issuer}|{subject}` (separate from the email key of registration, so the two cannot collide).
2. Find the login row. Found: return the existing parent ID (`200`). Not found: insert a `ParentUser` (no email, no user name, `EmailConfirmed = false`, `CreatedAt` from `TimeProvider`) and the login row; return the new ID (`201`, `Location: /api/v1/parents/me`). The primary key of `user_logins` backs the lock.
3. Logs `Parent {ParentId} created` at Information on creation only.

Response body in both cases: `ParentResponse { parentId, emailVerified }` (`GameOver.Shared.Contracts`), with the flag from the request's claims.

Writes go through `IdentityDbContext`, not `UserManager`: Identity's user validator requires a unique email (`RequireUniqueEmail = true`) and these accounts have none. No migration: the columns exist and are nullable.

Cleanup safety (architect's call): the `cleanup` job deletes accounts with `email_confirmed = false` after 7 days, which every provider account is. This story adds a condition to the cleanup query that skips accounts with a login row, with a test; E02-F01-S06 then only confirms its criterion.

### Authorization

- Policy `ParentToken`: an authenticated principal of the `ParentBearer` scheme (`ParentPolicies.Scheme`). Used by `POST /api/v1/parents` and `GET /api/v1/parents/me`.
- Policy `ParentAccount`: `ParentToken` plus the `gameover_parent_id` claim. Every other parent endpoint uses it. Failing only the claim gives `403` with a problem details body whose `type` names the missing account (`parent-account-required`), so the panel knows to call `POST /api/v1/parents`. Implemented with an `IAuthorizationMiddlewareResultHandler` that recognizes this requirement.
- `GET /api/v1/parents/me`: `200 ParentResponse` with an account, `404` without, `401` without a valid parent token.

### Contracts

`GameOver.Identity.Contracts`:

- `ParentClaims`: claim type constants and the policy names `ParentAccount` and `ParentToken`.
- `extension(ClaimsPrincipal principal)`: `ParentId` (`Guid?`) and `IsEmailVerified` (`bool`).

Nothing in Contracts names the provider, its issuer, or subjects.

### Provider port and Zitadel adapter

- Port `IIdentityProviderAccounts` in `Identity.Application/Parents/Provider/`: `DeleteAccount(ProviderAccount, CancellationToken)` and `EndSessions(ProviderAccount, CancellationToken)`; `ProviderAccount(string Issuer, string Subject)`. Callers come in later stories.
- Adapter in `GameOver.Identity.Infrastructure.IdentityProvider.Zitadel`: gets a management token with the JWT profile grant signed by the service account key (`IdentityProvider:Management:ServiceAccountKey`, Zitadel's JSON key format), then calls Zitadel's user and session APIs. Exact endpoints come from the v4.22 API reference and are recorded in the plan. Covered by unit tests with a fake HTTP handler; end-to-end coverage comes with E15.
- Architecture test: no type outside a `*.Zitadel` namespace (except the module's `Infrastructure.Bootstrap`) depends on a type in a `*.Zitadel` namespace; with planted fixtures that must and must not be reported, like the existing rules.

### Configuration

| Key | Required | Meaning |
|---|---|---|
| `IdentityProvider__Authority` | yes | Issuer URL; discovery at `/.well-known/openid-configuration`. Absolute, `https` outside Development and Testing |
| `IdentityProvider__Audience` | yes | Expected `aud` value (Zitadel: the project ID) |
| `IdentityProvider__ParentClientId` | yes | Client ID of `web-panel`; parent tokens must be issued to it |
| `IdentityProvider__Management__ServiceAccountKey` | no | Secret. Checked for format at start when set; the adapter fails when used without it (architect's call: no caller exists yet, and requiring it would put a private key placeholder into every command and test) |

- The bootstrap script `apply` also writes `IdentityProvider:ParentClientId` into User Secrets `gameover-host`.
- Launch profiles: Authority is set (`http://localhost:8080`); Audience and ParentClientId come from User Secrets.
- Compose `migrate` and `api`: placeholder values so the startup validation passes. The `api` container cannot reach the provider under the issuer `http://localhost:8080`, so parent tokens work only with the API run from the launch profile; recorded in local development. A real route is part of E02-F05-S07.

### Tests

Integration tests (`GameOver.Host.IntegrationTests`, PostgreSQL in Testcontainers) with a local test issuer: an RSA key, discovery and JWKS documents, and a userinfo endpoint served by the replaced `HttpClient` handler.

- Creation: `POST` gives `201` with a parent ID and `Location`; a second `POST` gives `200` with the same ID; parallel `POST`s create one account and one login row; another subject gets another ID.
- Reading: `GET /me` gives `404` before and `200` after `POST`, with the same token; `email_verified` true and false from userinfo reach the response; a missing flag gives `false`; a flag in the access token is used without a userinfo call; one token causes one userinfo call.
- Authorization: an endpoint with policy `Parent` (mapped in the test host only) answers `403` with `parent-account-required` before `POST` and `200` after.
- Rejected with `401` on `GET /me` and `POST`: no token, another issuer, another audience, expired, not yet valid, unsigned (`alg: none`), HMAC-signed, signed by an unknown key, token issued to another client (`azp`), device-like token (machine subject, `azp` of the machine), userinfo `sub` mismatch.
- Logs: creation and reads log neither email, subject, nor token (log capture assertion); the parent ID appears on creation.
- Cleanup: an unverified account with a login row is not deleted; one without is.
- Unit tests: claim extensions, options validation, token cache, Zitadel adapter requests (fake handler).
- Architecture: the adapter rule on real code and fixtures.

### Documentation

- Backlog: S06 criteria rewritten for the explicit creation, status, notes; E02-F05-S02 status to `Done` (its PR is merged); E02-F05-S07 criterion on the public Zitadel surface; a new story for a custom registration page (branding or a fork of Login V2).
- `local-development.md`: settings table, User Secrets table (new key), the compose `api` limitation, scopes `openid email`.
- `security-and-privacy.md` section 4: how the API validates parent tokens (`azp` check, userinfo, nothing stored but the mapping).
- ADR-0014 Enforcement: the new architecture rule.
- OpenAPI document regenerated; Bruno requests for both endpoints with a bearer token variable.
- E2E scenarios for both endpoints against the dev compose in `docs/operations/test-scenarios/e2e/server/`.

## Left to the builder

- Exact Zitadel management endpoints and scopes for the adapter (from the v4.22 reference).
- Names of internal types and folders, within the rules files.
- Whether the test issuer lives in the host test project or a small shared test helper.

# ADR-0008: ASP.NET Core Identity and OpenIddict

Status: Accepted, partly superseded by [ADR-0024](0024-external-identity-provider.md)

Since 2026-12-10 parents and devices authenticate with one external OpenID Connect provider (Zitadel, ADR-0024), and the API issues no tokens. Since 2026-12-11 the API no longer uses ASP.NET Core Identity: our parent accounts and the mapping to the provider live in its own table (ADR-0024). OpenIddict is not used; the parts below about it and about the Identity pages are the plan for a built-in provider, which stays the fallback.

## Context

Everything server-side must run in containers and be portable, so a cloud identity service is not preferred. We need parent login for the web panel now and for mobile apps later, and a pairing flow for PCs where the PC shows a code and a parent confirms it elsewhere.

## Decision

- ASP.NET Core Identity for parent accounts (users, password hashing, lockout, email confirmation, TOTP).
- External login with Google and Microsoft (Identity external providers) in the MVP; Apple and others later.
- OpenIddict ([docs](https://documentation.openiddict.com/)) embedded in the API as the OAuth 2.0 / OpenID Connect server:
  - authorization code with PKCE for the web panel and future mobile apps;
  - device authorization grant (RFC 8628) for PC pairing;
  - refresh tokens with rotation.
- Token signing keys stored as secrets and rotated by procedure.

Support for every required flow in the chosen OpenIddict version must be confirmed by a spike before implementation. Done in E02-F05-S01, see below.

## Spike findings (E02-F05-S01, 2026-12-04)

Prototype and tests: [`spikes/openiddict/`](https://github.com/CoffeeNova/game-over/tree/faa2a9a/spikes/openiddict) (removed from the repository with [ADR-0021](0021-repository-layout.md); the link points to the last commit that has it). 21 tests against PostgreSQL in Testcontainers, plus a manual run with the real clients (Blazor WASM in Edge, the console device client) against the server in the product runtime image.

### Version and license

- OpenIddict 7.10.1, the latest stable release on nuget.org on 2026-12-04 (8.0 exists only as previews). Apache-2.0 ([nuspec](https://www.nuget.org/packages/OpenIddict.Server/7.10.1)). The packages ship `net11.0` assemblies.
- All 129 packages of the spike's dependency graph (OpenIddict, Identity, EF Core 11, Npgsql 11, Blazor authentication) are on the ADR-0011 allowlist: MIT, Apache-2.0, BSD-3-Clause, PostgreSQL.
- Packages for the product: the API references `OpenIddict.Server.AspNetCore`, `OpenIddict.Validation.AspNetCore`, and `OpenIddict.EntityFrameworkCore`, not the `OpenIddict.AspNetCore` metapackage, which also pulls in the client stack including `OpenIddict.Client.WebIntegration`. The Windows service uses `OpenIddict.Client.SystemNetHttp`.

### Confirmed

- **Authorization code with PKCE** from a Blazor WebAssembly client on its own origin (CORS on the API), using the framework's `Microsoft.AspNetCore.Components.WebAssembly.Authentication`. PKCE is required per client. Rejected with tests: wrong code verifier, reused code, unregistered redirect URI, missing code challenge (400 `invalid_request` error page, not a redirect). Silent sign-in (`prompt=none`) gets `login_required` when the endpoint handles it explicitly.
- **Device authorization grant** from a console client built on `OpenIddict.Client`. The builder covers E02-F05-S03 without custom code: 8-character user code from a custom alphabet, display format `XXXX-XXXX`, 10-minute lifetime. Polling returns `authorization_pending` until a signed-in parent confirms; the device then gets its own subject (a new device ID) with the family claim, and the parent is recorded as the approver. A device code cannot be redeemed twice.
- **Refresh token rotation**: every refresh issues a new refresh token (default), with sliding expiration. Per-client lifetimes through application settings work (14 days `web-panel`, 90 days `windows-device`). The Blazor client renews an expired access token with the `refresh_token` grant, not with a hidden iframe. Reuse detection: replaying a redeemed refresh token after the reuse leeway revokes the whole token chain, including the legitimate rotated token. Revoking the authorization stops further refreshes.
- **EF Core stores on PostgreSQL** (EF Core 11, Npgsql 11) in the `identity` schema, in one `DbContext` with Identity.
- **Signing and encryption keys from configuration** (RSA PEM signing key, symmetric encryption key): a token issued by one instance is accepted by another with the same keys. With ephemeral keys, every restart invalidates all tokens.

### Gaps and pitfalls for later stories

1. **Device authorizations have no subject** (E02-F05-S03, E04-F04). OpenIddict creates the ad-hoc authorization at the device request, before anybody is known, and ignores an authorization ID set at the verification step. Unless the verification step writes the device ID into that authorization (as the spike does), unpairing a device by its ID finds nothing to revoke.
2. **Revocation does not end issued access tokens.** By default, validation does not query the database, so an access token stays valid until it expires (15 minutes) after a device is unpaired or a token chain is revoked. `EnableAuthorizationEntryValidation()` closes this with a database query per API request; its cost is not measured. Decision for E02-F05-S04.
3. **Reuse leeway** (E02-F05-S04): the default 30 seconds lets a stolen refresh token be replayed within 30 seconds of its legitimate use. A leeway of 0 detects every replay, but two concurrent refreshes by the same client (for example two browser tabs) then revoke the session.
4. **Web panel refresh token storage**: the framework's Blazor OIDC library keeps the refresh token in `sessionStorage`, readable by any script on the page, against [security-and-privacy](../security-and-privacy.md) section 4. Resolved by [ADR-0016](0016-web-panel-bff.md): a backend for frontend keeps all tokens out of the browser.
5. **Unknown user codes**: for an unknown or expired user code the verification endpoint still returns a principal, only without claims. Check its `client_id` claim, as the OpenIddict samples do; otherwise sign-in fails with a 500.
6. **Only S256**: the discovery document lists `plain` as a code challenge method. E02-F05-S02 removes it (`OpenIddictServerOptions.CodeChallengeMethods`).
7. **Data Protection keys** (Identity cookie, antiforgery) must be persisted outside the container; the container logs a warning otherwise. E02-F05-S02 and the deployment stories.
8. **Identity's default password rules** require digits and symbols; E02-F01-S01 has to switch them to length only. Resolved in E02-F01-S01: the built-in rules are made permissive and the product's own password validator applies the policy in [security-and-privacy](../security-and-privacy.md) section 4 (owner decision: not length only).

### Memory

Rough reading, not the platform measurement (that is E01-F02-S01). The published spike server (Identity, OpenIddict, EF Core; no SignalR, no modules) ran in `aspnet:11.0-resolute-chiseled-extra` on Docker Desktop (x64, not ARM64), with and without a 200 MiB container limit: 72 MiB idle after start, 107 to 109 MiB after a browser session with a token refresh and a device pairing. The product API container used about 32 MiB idle in E01-F04-S05, so Identity and OpenIddict add roughly 40 MiB idle. Both stay inside the 150 to 200 MB API budget that the [cost model](../cost-model.md) section 3 had at the time; since [ADR-0018](0018-azure-container-apps-shared-vm-postgresql.md) the API has 0.5 GiB.

## Alternatives

- Microsoft Entra External ID: 50,000 MAU free ([pricing](https://azure.microsoft.com/en-us/pricing/details/microsoft-entra-external-id/)), less security code to own, but an Azure dependency and harder user migration.
- Keycloak container: full-featured but memory-heavy for a 1 GiB VM.
- Custom token code: rejected, security risk.

## Consequences

- Standard protocols, so clients do not care where the identity server runs.
- We own security-sensitive configuration; it needs focused tests and review.

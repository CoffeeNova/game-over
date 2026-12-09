# ADR-0024: Parent sign-in through an external OIDC provider

Status: Accepted

Owner decision of 2026-12-09: parents sign in with Zitadel, developed locally first; code and design must keep a later switch to a built-in provider or a hosted (cloud) provider simple. The integration design below was written by the architect on the same day. Partly supersedes [ADR-0008](0008-identity-openiddict.md) and narrows [ADR-0023](0023-identity-pages-on-api.md).

## Context

- The owner does not want the project to build and own parent authentication: sign-in and registration pages, password reset, external login, MFA, and the security work around them. [ADR-0008](0008-identity-openiddict.md) planned all of it on ASP.NET Core Identity and OpenIddict inside the API.
- Free tiers of hosted providers were compared on 2026-12-09 for a closed beta of 20 to 50 parents and the budget in [cost-model.md](../cost-model.md):
  - Zitadel Cloud Free: 100 daily active users, EU data region, no custom domain ([pricing](https://zitadel.com/pricing), [details](https://zitadel.com/pricing/detail)).
  - Auth0 Free: 25,000 monthly active users; stronger MFA factors and breached password detection only on paid plans; an EU region on Free was not confirmed ([pricing](https://auth0.com/pricing)).
  - Microsoft Entra External ID: the first 50,000 monthly active users free ([pricing](https://aka.ms/ExternalIDPricing)); custom claims, Google sign-in, and TOTP supported ([features](https://learn.microsoft.com/en-us/entra/external-id/customers/concept-supported-features-customers)).
  - Others were excluded for this use case: AWS Cognito (no device authorization grant, [grants](https://docs.aws.amazon.com/cognito/latest/developerguide/federation-endpoints-oauth-grants.html)), Logto Cloud (custom claims and MFA only on paid plans, [pricing](https://logto.io/pricing)), Ory Network (no production environment on the free plan, [pricing](https://www.ory.com/pricing)), FusionAuth Cloud (no free hosted plan, [pricing](https://fusionauth.io/pricing)).
- A spike (E02-F05-S05) ran Zitadel locally and on the owner's VM. Findings are below.
- Devices are not people. A device authorization grant at a parent provider gives the PC a token of the parent who confirmed the code, with the parent's rights. [Security and privacy](../security-and-privacy.md) section 4 requires a device credential limited to its own family and its own accounts.

## Decision

### Provider

- Parents authenticate with an external OpenID Connect provider. The provider is **Zitadel**, run as containers: the server under AGPL-3.0 ([LICENSE](https://github.com/zitadel/zitadel/blob/main/LICENSE)), Login V2 under MIT ([LICENSE](https://github.com/zitadel/zitadel/blob/main/apps/login/LICENSE)).
- For now Zitadel runs only in local development. Where it runs for the deployed `dev` and `prod` environments is decided in E02-F05-S07, before the first deployment that needs sign-in. Options: Zitadel on the owner's VM, Zitadel in Container Apps, Zitadel Cloud, another hosted provider, a built-in provider.

### Switching stays cheap

A provider switch changes configuration and one adapter, nothing else:

- Only standard protocols cross the boundary. The panel host is an OpenID Connect client (authorization code with PKCE, confidential client `web-panel`, [ADR-0016](0016-web-panel-bff.md)). The API is an OAuth resource server: it validates JWT access tokens by issuer, audience, and the signing keys the provider publishes. Authority, audience, client ID, scopes, and secrets come from configuration.
- The parent ID is ours. The Identity module keeps the parent account (`ParentUser`, a `Guid`) and maps the provider's issuer and subject to it as an external login. The account is created at the first valid token. Other modules know only our parent ID through Identity `Contracts`; no table outside Identity stores a provider subject.
- Family membership is not a token claim. The API resolves it per request from Families (E03-F01-S02).
- Profile facts the product needs (email, email verified, locale) come from standard OIDC claims or the userinfo endpoint.
- Account operations the product starts at the provider (delete the account for erasure, end sessions) go through a port in `Identity.Application`, with one adapter per provider in `Identity.Infrastructure`. Nothing outside the adapter calls a provider API or uses provider-specific claim or scope names.
- API integration tests sign parent tokens with a local test issuer and never start the provider. End-to-end scenarios (E15) run the real provider container.

### Devices stay on OpenIddict

- OpenIddict stays in the API, only for device credentials: device authorization grant (RFC 8628) with the device ID as subject and the family as claim, rotating device refresh tokens, revocation per device. The spike findings of [ADR-0008](0008-identity-openiddict.md) apply.
- The parent confirms the user code in the panel. The API accepts that confirmation with the parent's provider token. Devices never talk to the parent provider, so a provider switch does not touch paired PCs.
- The API accepts two token issuers: the parent provider for parents and its own OpenIddict server for devices. Authorization policies name the caller type.

### Built-in parent accounts are parked

- Registration and email verification of E02-F01-S01 and E02-F01-S02 (`POST /api/v1/registrations`, `/verify-email`, pending registrations, deletion of unverified accounts) stay in the code as the base of a built-in provider. They are switched off while an external provider is configured (E02-F01-S06).
- A later switch to a built-in provider adds the OpenIddict authorization code flow for `web-panel` and the sign-in and reset pages of [ADR-0023](0023-identity-pages-on-api.md) to this parked code.

### Zitadel baseline

Owner decisions of 2026-12-09 and spike findings, applied in every environment:

- Login V2 requires the emailed verification code. This needs `EMAIL_VERIFICATION=true` on the login container: the switch is not documented (found in the Login V2 bundle), so an end-to-end scenario guards it. The API also checks `email_verified` before a family is created.
- Lockout stays off. Zitadel locks a user until an administrator unlocks it ([lockout](https://zitadel.com/docs/guides/manage/console/default-settings#lockout)), which would let anyone lock a parent out by knowing the email. Brute force is slowed by Zitadel's growing delay after failed checks ([tarpit](https://zitadel.com/docs/guides/manage/console/default-settings#response-delay-after-failed-attempts)) and by the reverse proxy: 1 request per 10 seconds per client IP on every password step, that is Login V2 password posts, the Session API, and Login V1 (owner decision).
- Login V1 paths (`/ui/login`) are closed at the proxy. Login V2 is required for the instance, but V1 still answers.
- CPU limits: Zitadel API 0.5 vCPU, Login V2 0.25 vCPU (owner decision, values from the spike).
- Docker healthchecks run every 60 seconds or less often (owner decision): each `zitadel ready` check starts the whole Zitadel binary. Docker runs the first check one interval after the start, so a short start interval is set where the engine supports it (Docker Engine 25.0 and later, [HEALTHCHECK](https://docs.docker.com/reference/dockerfile/#healthcheck)).
- "Ignore unknown usernames" is on. The Zitadel version is pinned and upgraded promptly on security advisories; Zitadel published three user enumeration advisories in 2025 and 2026 ([CVE-2025-31124](https://nvd.nist.gov/vuln/detail/CVE-2025-31124), [CVE-2025-57770](https://nvd.nist.gov/vuln/detail/CVE-2025-57770), [CVE-2026-23511](https://nvd.nist.gov/vuln/detail/CVE-2026-23511)).
- Token lifetimes as before: access tokens 15 minutes, parent refresh tokens rotating with a 14-day idle lifetime (provider settings).
- Password complexity: the closest Zitadel policy. Zitadel offers a minimum length and character classes only ([password complexity](https://zitadel.com/docs/guides/manage/console/default-settings#password-complexity)). The product policy (a letter and a digit below 15 characters, at most 128 characters, not the email, not a common password) cannot be expressed; the owner accepted the deviation.

## Spike findings (E02-F05-S05, 2026-12-09)

Setup: Zitadel v4.22.0 (API and Login V2) behind Traefik, PostgreSQL 17 accepting only TLS 1.3 with password plus client certificate (`clientcert=verify-full`, as planned for the VM), Mailpit. Run on a developer PC and on the owner's VM (Standard_B1ms, 1 vCPU, 1.9 GB RAM). Scripts and raw notes stayed in the git-ignored `.scratch/` ([ADR-0021](0021-repository-layout.md)).

Functional:

- Zitadel connects to PostgreSQL with TLS 1.3 and a client certificate (`sslmode=verify-full`) under a role that owns only its database; without the certificate the server refuses the connection.
- The confidential client gets JWT access tokens with code, PKCE, and its secret; `sub` is the Zitadel user ID. A token request without the secret, a wrong code verifier, and a reused code are rejected. Refresh tokens rotate, and the old one is rejected.
- Discovery lists only `S256`, but `plain` is accepted at the authorize and token endpoints. The panel host sends only `S256`, and the client secret is required anyway.
- The default access token lifetime is 12 hours.
- Login V2 works in Russian (pages and emails). Registration asks for first and last name. Without `EMAIL_VERIFICATION=true` a new user signs in before verifying the email; with it, sign-in continues only after the emailed code.
- Zitadel's password complexity has only a minimum length and character classes; its lockout is permanent until an administrator unlocks it.
- All Zitadel state is in its PostgreSQL database, so a `pg_dump` covers it; the masterkey is needed to read the encrypted secrets.

Resources and load (VM unless noted):

| Measurement | Result |
|---|---|
| Image pull, first start until healthy | 43 s for about 0.9 GB; 45 s |
| Start with 60 s healthchecks and no start interval | 192 s |
| CPU of one password check | 1.6 s (0.8 s on the developer PC) |
| Sign-in, one at a time | 1.6 to 2.3 s |
| 4 parallel workers for 60 s, no limits | 0.54 sign-ins per second, VM CPU 100 %, median latency 7.2 s, no errors |
| Same, Zitadel limited to 0.5 vCPU, straight to Zitadel (like an attack from many IPs) | 0.33 per second, VM CPU 56 % including the load generator, median latency 11.1 s |
| Proxy rate limit, 2 requests per second for 30 s from one IP | 4 passed, 37 got 429 |
| Idle CPU of the VM: without the stack, healthchecks every 10 s, every 60 s | 1.4 %, 16.1 %, 5.2 % of the vCPU |
| CPU of one `zitadel ready` healthcheck | about 0.7 to 0.8 s, the same as `zitadel --help` |
| Memory: Zitadel API, Login V2, Traefik | 98 to 179 MiB, 96 to 130 MiB, 43 to 49 MiB (developer PC: 81 to 135, 76 to 107, 16 to 24 MiB) |

## Alternatives

- Built-in provider, as planned in [ADR-0008](0008-identity-openiddict.md): ASP.NET Core Identity with pages on the API and OpenIddict for the panel. No extra service, patched through CI/CD, no deviations from the product's password, lockout, and enumeration rules. Rejected by the owner for now because the project would own all parent authentication code. It stays the fallback, and the parked code keeps the way back short.
- A hosted provider (Zitadel Cloud, Auth0, Entra External ID) as the parent provider: candidates for the hosting decision in E02-F05-S07, with free-tier limits, EU data residency, a new sub-processor, and the export of password hashes on leaving as the trade-offs.
- Devices at the parent provider (its device grant, or a machine user per device created through its management API): the token would carry the parent's rights, or every pairing would depend on the provider's management API, and a provider switch would mean pairing every PC again.
- Keycloak as the provider: about 1250 MB of memory per instance ([sizing](https://www.keycloak.org/high-availability/single-cluster/concepts-memory-and-cpu-sizing)).

## Consequences

- Less own security code for parents: sign-in, registration, verification, reset, external login, and MFA are Zitadel features. More operations: another service to run, pin, and patch, and a heavier dev compose (about 250 to 350 MiB more).
- GDPR: Zitadel stores parent email, names, password hashes, sessions, and an event history of account changes. Deleting a user changes its state and keeps the event history for audit ([user deletion](https://zitadel.com/docs/guides/manage/user/self-deletion)). Whether personal data in old events can be erased is open and is settled before external users (E13-F03).
- Login V2 asks for first and last name at registration, more personal data than the product needs. E02-F05-S02 checks whether this can be turned off.
- The pre-hijacking and enumeration measures of E02-F01 hold only for the built-in provider. For Zitadel they are checked as scenarios (E02-F02-S01).
- Invite-only registration for the beta (E14-F01) is designed for the provider: either provider sign-up stays open and the API gates product access, or sign-up is closed and accounts are created on invitation.
- Sign-in pages use Zitadel branding (colors, logo, font), not the design tokens of [ADR-0009](0009-design-tokens-theming.md).
- Switching off the built-in registration removes `POST /api/v1/registrations` from the API contract: a breaking change under [ADR-0017](0017-independent-web-panel.md) that needs the owner's approval label. No client uses the endpoint yet.
- For parents, this ADR replaces ADR-0008 (parent accounts, sign-in, authorization code flow, parent refresh tokens). [ADR-0023](0023-identity-pages-on-api.md) applies only to a built-in provider.

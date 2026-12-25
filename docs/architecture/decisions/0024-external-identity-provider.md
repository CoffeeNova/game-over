# ADR-0024: Sign-in through an external OIDC provider

Status: Accepted

Owner decisions of 2026-12-09 and 2026-12-10: parents and devices authenticate with one identity provider, Zitadel, developed locally first; code and design must keep a later switch to a built-in provider or a hosted (cloud) provider simple. The integration design below was written by the architect and accepted by the owner on 2026-12-10. Partly supersedes [ADR-0008](0008-identity-openiddict.md) and narrows [ADR-0023](0023-identity-pages-on-api.md).

## Context

- The owner does not want the project to build and own authentication: sign-in and registration pages, password reset, external login, MFA, token issuance, and the security work around them. [ADR-0008](0008-identity-openiddict.md) planned all of it on ASP.NET Core Identity and OpenIddict inside the API.
- Free tiers of hosted providers were compared on 2026-12-09 for a closed beta of 20 to 50 parents and the budget in [cost-model.md](../cost-model.md):
  - Zitadel Cloud Free: 100 daily active users, EU data region, no custom domain ([pricing](https://zitadel.com/pricing), [details](https://zitadel.com/pricing/detail)).
  - Auth0 Free: 25,000 monthly active users; stronger MFA factors and breached password detection only on paid plans; an EU region on Free was not confirmed ([pricing](https://auth0.com/pricing)).
  - Microsoft Entra External ID: the first 50,000 monthly active users free ([pricing](https://aka.ms/ExternalIDPricing)); custom claims, Google sign-in, and TOTP supported ([features](https://learn.microsoft.com/en-us/entra/external-id/customers/concept-supported-features-customers)).
  - Others were excluded for this use case: AWS Cognito (no device authorization grant, [grants](https://docs.aws.amazon.com/cognito/latest/developerguide/federation-endpoints-oauth-grants.html)), Logto Cloud (custom claims and MFA only on paid plans, [pricing](https://logto.io/pricing)), Ory Network (no production environment on the free plan, [pricing](https://www.ory.com/pricing)), FusionAuth Cloud (no free hosted plan, [pricing](https://fusionauth.io/pricing)).
- A spike (E02-F05-S05) ran Zitadel locally and on the owner's VM. Findings are below.
- Devices are not people. A device authorization grant gives the PC a token of the parent who confirmed the code, with the parent's rights. [Security and privacy](../security-and-privacy.md) section 4 requires a device credential limited to its own family and its own accounts, revocable per device.

## Decision

### One provider

- Parents and devices authenticate with one external OpenID Connect provider: **Zitadel**, run as containers. The server is under AGPL-3.0 ([LICENSE](https://github.com/zitadel/zitadel/blob/main/LICENSE)), Login V2 under MIT ([LICENSE](https://github.com/zitadel/zitadel/blob/main/apps/login/LICENSE)). The API issues no tokens.
- For now Zitadel runs only in local development. Where it runs for the deployed `dev` and `prod` environments is decided in E02-F05-S07, before the first deployment that needs sign-in. Options: Zitadel on the owner's VM, Zitadel in Container Apps, Zitadel Cloud, another hosted provider, a built-in provider.

### Switching stays cheap

A provider switch changes configuration and one adapter, nothing else:

- Only standard protocols cross the boundary. The panel host is an OpenID Connect client (authorization code with PKCE, confidential client `web-panel`, [ADR-0016](0016-web-panel-bff.md)). PCs use the JWT profile grant ([RFC 7523](https://www.rfc-editor.org/rfc/rfc7523)). The API is an OAuth resource server: it validates JWT access tokens by issuer, audience, and the signing keys the provider publishes. Authority, audience, client ID, scopes, and secrets come from configuration.
- Our IDs are ours. The Identity module maps the provider's issuer and subject to our parent ID (`ParentUser`, a `Guid`, created by an explicit `POST /api/v1/parents`) and to our device ID. Authentication only reads the mapping. Other modules know only our IDs through Identity `Contracts`; no table outside Identity stores a provider subject.
- Parent family membership is not a token claim. The API resolves it per request from Families (E03-F01-S02).
- Profile facts the product needs (email, email verified, locale) come from standard OIDC claims or the userinfo endpoint.
- Operations the product starts at the provider (create or deactivate a device identity, delete a parent account for erasure, end sessions) go through ports in `Identity.Application`, with one adapter per provider in `Identity.Infrastructure`. Nothing outside the adapter calls a provider API or uses provider-specific claim or scope names.
- API integration tests sign tokens with a local test issuer and never start the provider. The adapter is covered by end-to-end scenarios (E15) against the real provider container.

### Devices are machine identities at the same provider

- The Windows service generates an RSA key pair on the PC. The private key never leaves the PC and is protected with DPAPI (user scope under the LocalSystem account, [ADR-0030](0030-windows-client-local-storage.md)). Pairing registers the public key for the device's machine user at Zitadel ([AddKey](https://zitadel.com/docs/reference/api/user/zitadel.user.v2.UserService.AddKey) with `publicKey`).
- The PC gets short-lived access tokens with the JWT profile grant: it signs an assertion with its key ([grant types](https://zitadel.com/docs/apis/openidoauth/grant-types#json-web-token-jwt-profile)). No refresh token exists on the PC.
- Pairing is a short flow in the API, shaped like the device authorization grant ([RFC 8628](https://www.rfc-editor.org/rfc/rfc8628)): the PC starts it with its public key and gets an 8-character code; a parent (Owner or Admin) confirms the code in the panel and names the device; the API creates the device and, through the adapter, its machine identity; the PC polls for its identity. The security considerations of RFC 8628 section 5 apply (code brute force, remote phishing). Zitadel's own device grant is not used, because it would give the PC a token of the parent.
- Device tokens carry the machine identity as `sub` and the family as `family_id`, from user metadata set once at pairing (scope `urn:zitadel:iam:user:metadata`, [scopes](https://zitadel.com/docs/apis/openidoauth/scopes)). A device's family never changes, so this claim cannot go stale. The API still checks its device registry on every request.
- Unpairing deactivates the machine identity, so the provider refuses new tokens at once, and marks the device unpaired, so the API refuses tokens already issued until they expire.
- The public keys of all devices are stored with us. A provider switch can re-create the device identities without pairing PCs again, provided the PCs learn their new identity before the old provider stops; the switching story plans this.
- Implementation (E02-F05-S03): Identity `Contracts` offer `IDeviceIdentities` (create, find, deactivate) behind the port `IMachineIdentities`. The Zitadel adapter creates the machine user in the service account's organization with our device ID as its Zitadel user ID and user name, JWT access tokens, and the `family_id` metadata in the same call. A retry cannot create a second machine user. Zitadel refuses a second user with the same ID (`409`), and the adapter then uses that ID and sets the metadata again. This holds even if a lookup does not yet see the user because Zitadel's read side lags ([projections](https://zitadel.com/docs/concepts/eventstore/implementation)). Registering the key first removes all other keys of the user. Zitadel requires a key expiry; the adapter sets 2099-12-31, and key rotation is left to a later story. The PC gets the token endpoint and issuer from discovery, the key ID, and the scopes `openid urn:zitadel:iam:org:project:id:<project ID>:aud urn:zitadel:iam:user:metadata`. `identity.device_identities` is an Identity-owned mapping like `parents`: its `family_id` is data about the identity, not family-scoped data of a request, so it has no family query filter. Callers authorize by the family claim of the device token. Device IDs are never reused for another family, so a machine user left by a failed create is adopted without a family check.

### Built-in parent accounts are removed

- Update of 2026-12-11 (owner decision, E02-F01-S06): registration and email verification of E02-F01-S01 and E02-F01-S02 (`POST /api/v1/registrations`, `/verify-email`, pending registrations, the send log, deletion of unverified accounts) and ASP.NET Core Identity's user store are removed from the code instead of being parked. The project is at its start and nothing is deployed, so keeping unused code had only cost. The code is in git history.
- A later switch to a built-in provider adds an OpenID Connect server to the API (OpenIddict, [ADR-0008](0008-identity-openiddict.md)) with the authorization code flow for `web-panel`, a key-based grant for devices, and the sign-in and reset pages of [ADR-0023](0023-identity-pages-on-api.md).

### Parent accounts and the email copy

Update of 2026-12-11 (owner decision). The Identity module stores each parent in its own table `identity.parents`: our parent ID, the provider issuer and subject (unique together), the creation time, and a copy of the parent's email.

- Why the copy: the provider subject is the only link between our parent and the person. Another provider (Zitadel Cloud, Entra ID, Auth0) issues different subjects, and a provider we leave may not give access to its data. The email is the key that lets a migration match the new provider's accounts to our parents. Copying names or passwords is not needed for that and is not done; passwords move through a reset or the new provider's import.
- Source: the standard OIDC claims `email` and `email_verified`, from the access token when it has them, otherwise from userinfo. Only an email the provider marks verified is stored, so nobody can claim another person's address in our table before a migration.
- Update: `POST /api/v1/parents` creates the parent or, for an existing one, replaces the copy when the verified email changed. The web panel is to call it after every sign-in, so the copy follows email changes. An unverified or missing email keeps the last verified copy. The email index is not unique: the copy lags behind the provider, so two rows may briefly hold the same address.
- Privacy: the email is personal data in our database; [security and privacy](../security-and-privacy.md) section 7 lists it. It is never logged.

Update of 2026-12-13 (owner decision, E02-F01-S08): `identity.parents` also keeps a copy of the parent's login, so family members can be shown by login instead of ID or email (E03-F01-S01).

- Value: until registration asks for a login (E02-F01-S07), the login is the standard OIDC claim `given_name` alone, trimmed and cut to 200 characters. Clients request the `profile` scope.
- Source: only data parent authentication already has. The token's `given_name` wins; otherwise the `given_name` of the userinfo answer that authentication fetched for the email. No provider call is made for the name alone and the raw token is not kept. Zitadel never puts profile claims into a JWT access token ([claims](https://zitadel.com/docs/apis/openidoauth/claims), v4.22), so with Zitadel the name always comes from userinfo. Putting it into the token with a Zitadel Action was rejected: provider-specific configuration against the provider neutrality above. A provider whose token answers the email alone but has no `given_name` leaves the login unchanged.
- Transport: authentication adds the internal claim `gameover_given_name`; `POST /api/v1/parents` stores it. A token's own claim with that name is removed like the other internal claims.
- Update: like the email, a missing login keeps the last copy and a different one replaces it. `GET /api/v1/parents/me` returns the stored login; other modules read login and verified email by parent ID through `IParentProfiles` in Identity `Contracts`.
- Privacy: the login is personal data (for now a first name); section 7 of security and privacy lists it. It is never logged.

Update of 2026-12-14 (owner decision, E02-F01-S07): registration stays on the Zitadel Login V2 page, which requires first and last name and cannot hide them; branding does not change the fields and a fork is rejected. A custom registration page is not built for now. The login copy keeps the `given_name` source above.

### Zitadel baseline

Owner decisions of 2026-12-09 and spike findings, applied in every environment:

- Login V2 requires the emailed verification code. This needs `EMAIL_VERIFICATION=true` on the login container: the switch is not documented (found in the Login V2 bundle), so an end-to-end scenario guards it. The API also checks `email_verified` before a family is created.
- Lockout stays off. Zitadel locks a user until an administrator unlocks it ([lockout](https://zitadel.com/docs/guides/manage/console/default-settings#lockout)), which would let anyone lock a parent out by knowing the email. Brute force is slowed by Zitadel's growing delay after failed checks ([tarpit](https://zitadel.com/docs/guides/manage/console/default-settings#response-delay-after-failed-attempts)) and by the reverse proxy: 1 request per 10 seconds per client IP on every password step, that is Login V2 password posts, the Session API, and Login V1 (owner decision).
- Login V1 paths (`/ui/login`) are closed at the proxy. Login V2 is required for the instance, but V1 still answers.
- CPU limits: Zitadel API 0.5 vCPU, Login V2 0.25 vCPU (owner decision, values from the spike).
- Docker healthchecks run every 60 seconds or less often (owner decision): each `zitadel ready` check starts the whole Zitadel binary. Docker runs the first check one interval after the start, so a short start interval is set where the engine supports it (Docker Engine 25.0 and later, [HEALTHCHECK](https://docs.docker.com/reference/dockerfile/#healthcheck)).
- "Ignore unknown usernames" is on. The Zitadel version is pinned and upgraded promptly on security advisories; Zitadel published three user enumeration advisories in 2025 and 2026 ([CVE-2025-31124](https://nvd.nist.gov/vuln/detail/CVE-2025-31124), [CVE-2025-57770](https://nvd.nist.gov/vuln/detail/CVE-2025-57770), [CVE-2026-23511](https://nvd.nist.gov/vuln/detail/CVE-2026-23511)).
- Token lifetimes: access tokens 15 minutes for parents and devices (Zitadel's default is 12 hours); parent refresh tokens rotate with a 14-day idle lifetime. Devices renew by signing a new assertion.
- Password complexity: the closest Zitadel policy. Zitadel offers a minimum length and character classes only ([password complexity](https://zitadel.com/docs/guides/manage/console/default-settings#password-complexity)). The product policy (a letter and a digit below 15 characters, at most 128 characters, not the email, not a common password) cannot be expressed; the owner accepted the deviation. Zitadel is set to at least 8 characters with a digit (owner decision of 2026-12-10).

## Implementation note: API accepts device tokens (E02-F05-S04, 2026-12-13)

This note records how the decision above was implemented. It does not change it.

- Two bearer schemes without a default: `ParentBearer` and `DeviceBearer`. Every policy names its scheme, so only that scheme runs. An endpoint with no named policy fails with a 500 instead of a 401; an endpoint authorization test over the production host catches it before it ships.
- Caller identities: each scheme's events add the API's claims in a separate identity with `AuthenticationType` `GameOver.Parent` or `GameOver.Device`. Every policy requires its own identity, compared ordinally, so combining parent and device policies on one endpoint cannot let one token kind pass as the other. Internal claim names are stripped case-insensitively, and the `Contracts` extensions read only from the caller's identity.
- Registry check per request, no cache: the API maps issuer and subject to an active row in `identity.device_identities` and compares the token's family with the stored one. An unknown subject, a deactivated identity, and a family mismatch give the same 401, so a token issued before unpairing is refused at once.
- Positive token shape in the adapter: `client_id` equals `sub`, no `azp`, one metadata claim holding a `family_id`. The shape is Zitadel's way of issuing JWT profile grant tokens, so it lives in the Zitadel adapter behind the `IDeviceTokens` port. `act`, `may_act`, and ID-token-only claims are refused in the events for device tokens, and `act` and `may_act` for parent tokens too.
- Metadata shape, observed versus documented: Zitadel v4.22.0 puts `urn:zitadel:iam:user:metadata` into tokens as an object, while its [claims page](https://zitadel.com/docs/apis/openidoauth/claims) shows an array. The adapter follows the observed object and accepts a single-entry array, because the JWT library flattens arrays into one claim per element. Fixtures are named with the version, and an automated scenario (`SRV-DID-01`) observes the shape again on upgrades.

## Spike findings (E02-F05-S05, 2026-12-09 and 2026-12-10)

Setup: Zitadel v4.22.0 (API and Login V2) behind Traefik, PostgreSQL 17 accepting only TLS 1.3 with password plus client certificate (`clientcert=verify-full`, as planned for the VM), Mailpit. Run on a developer PC and on the owner's VM (Standard_B1ms, 1 vCPU, 1.9 GB RAM). Scripts and raw notes stayed in the git-ignored `.scratch/` ([ADR-0021](0021-repository-layout.md)).

Parents:

- Zitadel connects to PostgreSQL with TLS 1.3 and a client certificate (`sslmode=verify-full`) under a role that owns only its database; without the certificate the server refuses the connection.
- The confidential client gets JWT access tokens with code, PKCE, and its secret; `sub` is the Zitadel user ID. A token request without the secret, a wrong code verifier, and a reused code are rejected. Refresh tokens rotate, and the old one is rejected.
- Discovery lists only `S256`, but `plain` is accepted at the authorize and token endpoints. The panel host sends only `S256`, and the client secret is required anyway.
- The default access token lifetime is 12 hours.
- Login V2 works in Russian (pages and emails). Registration asks for first and last name. Without `EMAIL_VERIFICATION=true` a new user signs in before verifying the email; with it, sign-in continues only after the emailed code.
- Zitadel's password complexity has only a minimum length and character classes; its lockout is permanent until an administrator unlocks it.
- All Zitadel state is in its PostgreSQL database, so a `pg_dump` covers it; the masterkey is needed to read the encrypted secrets.

Devices (developer PC):

- A machine user accepts a key built from our own RSA public key; Zitadel returns no key content, so the private key stays where it was generated.
- The JWT profile grant with an assertion signed by that key returns an access token in about 70 ms (no password hash); `sub` is the machine user, the API project is in the audience through the project scope, and no refresh token is issued. An assertion signed with another key is rejected.
- User metadata `family_id` appears in the access token with the metadata scope (base64 value).
- A new key becomes usable about 0.27 s after it is added. Deactivating or deleting the machine user stops new tokens at once; removing only the key stops them after about 1 s.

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

- Built-in provider, as planned in [ADR-0008](0008-identity-openiddict.md): ASP.NET Core Identity with pages on the API and OpenIddict for the panel and the PCs. No extra service, patched through CI/CD, no deviations from the product's password, lockout, and enumeration rules. Rejected by the owner for now because the project would own all authentication code. It stays the fallback; the code of E02-F01-S01 and E02-F01-S02 was removed on 2026-12-11 and is in git history.
- A hosted provider (Zitadel Cloud, Auth0, Entra External ID): candidates for the hosting decision in E02-F05-S07, with free-tier limits, EU data residency, a new sub-processor, and the export of password hashes on leaving as the trade-offs.
- Devices on OpenIddict in the API, next to the external provider for parents (proposed on 2026-12-09): two token issuers; rejected by the owner, who wants one identity provider for everything.
- Zitadel's device authorization grant for PCs: the PC would hold a token of the parent who confirmed the code, with the parent's rights.
- A client secret per device: the secret would be created on the server and travel to the PC; a key pair generated on the PC never exposes its private part.
- Family membership as a claim in parent tokens (Zitadel metadata or Actions): stale for the token lifetime after a membership change, and a second copy of data that Families owns; the API checks membership per request anyway.
- Keycloak as the provider: about 1250 MB of memory per instance ([sizing](https://www.keycloak.org/high-availability/single-cluster/concepts-memory-and-cpu-sizing)).

## Consequences

- Less own security code: sign-in, registration, verification, reset, external login, MFA, and token issuance are Zitadel features; OpenIddict leaves the plan of the API. More operations: another service to run, pin, and patch, and a heavier dev compose (about 250 to 350 MiB more).
- Device pairing stays our code: pairing codes, their rate limits, and the calls that create and deactivate machine identities.
- PCs reach the provider's token endpoint, so the provider must be reachable from the children's PCs wherever it runs (E02-F05-S07). With Zitadel Cloud every PC would probably count as a daily active user, which matters for the free limit of 100; to be checked in E02-F05-S07 (hypothesis).
- GDPR: Zitadel stores parent email, names, password hashes, sessions, and an event history of account changes. Deleting a user changes its state and keeps the event history for audit ([user deletion](https://zitadel.com/docs/guides/manage/user/self-deletion)). Whether personal data in old events can be erased is open and is settled before external users (E13-F03).
- Login V2 asks for first and last name at registration, more personal data than the product needs. E02-F05-S02 found no setting that turns this off in Login V2 v4.22.0 (both fields are required in its [registration form](https://github.com/zitadel/zitadel/blob/v4.22.0/apps/login/src/components/register-form.tsx#L122-L140)).
- The pre-hijacking and enumeration measures of E02-F01 hold only for the built-in provider. Zitadel scenario results and residual risks are recorded in [security and privacy](../security-and-privacy.md) section 4.
- Invite-only registration for the beta (E14-F01) is designed for the provider: either provider sign-up stays open and the API gates product access, or sign-up is closed and accounts are created on invitation.
- Sign-in pages use Zitadel branding (colors, logo, font), not the design tokens of [ADR-0009](0009-design-tokens-theming.md).
- Removing the built-in registration removes `POST /api/v1/registrations` from the API contract: a breaking change under [ADR-0017](0017-independent-web-panel.md) that needs the owner's approval label. No client uses the endpoint yet.
- This ADR replaces ADR-0008 for parents and devices. The API no longer uses ASP.NET Core Identity: our parent accounts and the provider mapping live in `identity.parents` (see "Parent accounts and the email copy"). [ADR-0023](0023-identity-pages-on-api.md) applies only to a built-in provider; its page infrastructure stays without pages.

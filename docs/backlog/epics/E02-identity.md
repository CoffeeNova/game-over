# E02 Identity and access

Goal: parents sign up and sign in securely, with email or a common external provider, and can always recover access. Devices get their own identity at the same provider, bound to a key pair generated on the PC.

Architecture: [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md) (parents and devices through one external OIDC provider, Zitadel), [ADR-0008](../../architecture/decisions/0008-identity-openiddict.md) (the plan for a built-in provider), [security](../../architecture/security-and-privacy.md) section 4, [overview](../../architecture/overview.md) section 8.7.

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E02-F01 | Email registration | Sign up with email and password, email verification. Provided by the parent identity provider; the built-in registration (S01, S02) was removed on 2026-12-11 (S06, ADR-0024) | MVP | Must | E01-F01 |
| E02-F02 | Sign in and protection | Sign in and sign out through the parent identity provider; brute-force protection (provider delay after failures, per-IP rate limit at the proxy); no account enumeration | MVP | Must | E02-F05 |
| E02-F03 | Password reset | Single-use, short-lived email link; all sessions revoked after reset. A provider feature: configure and verify | MVP | Must | E02-F05, E11-F02 |
| E02-F04 | External login | Google and Microsoft sign-in and sign-up in the parent identity provider; safe account linking (verified matching email only); add or remove a provider in settings | MVP | Must | E02-F05 |
| E02-F05 | Tokens and provider integration | Parent identity provider (Zitadel) in local development and the decision where it runs; the API as resource server for parent and device tokens; PCs as machine identities at the provider (key pair generated on the PC, JWT profile grant). Started with spikes on OpenIddict and Zitadel | MVP | Must | E01-F01 |
| E02-F06 | Session management | List active sessions, sign out everywhere (through the provider adapter) | MVP | Should | E02-F05 |
| E02-F07 | MFA (TOTP) | Optional TOTP with recovery codes (provider feature) | MVP | Could | E02-F02 |
| E02-F08 | MFA required | Enforce MFA for all parents (provider setting) | Public | Must | E02-F07 |
| E02-F09 | Apple and other providers | Additional external login providers | Post-MVP | Should | E02-F04 |

Notes on [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md) (owner decisions of 2026-12-09 and 2026-12-10): parents and devices authenticate with Zitadel, developed locally first; the integration stays provider-neutral so a built-in or hosted provider can replace it. Stories that only make sense for the built-in provider are `Blocked` with the reason "built-in provider only" and come back if a built-in provider is used again. The notes below from 2026-12-06 and 2026-12-07 about the verification email limit and E02-F04 linking apply to the built-in provider; the wish for throttling per client and an edge protection stays.

Notes on E02-F02 rate limiting (owner decision of 2026-12-06): stays in M2. Later the owner wants throttling per client (not only per IP), and to evaluate a CDN or edge protection in front of the API; a CDN needs an ADR and a `cost-model.md` update (budget rule in `AGENTS.md`).

Notes on E02-F02 rate limiting (owner decision of 2026-12-07): E02-F01-S02 limits verification emails to 3 per account per 10 minutes, which lets a stranger who keeps registering an email lock its owner out of verification (residual risk in [security-and-privacy](../../architecture/security-and-privacy.md) section 4). E02-F02-S02 must switch that limit to a key of account plus client IP (trusted forwarded header, hashed IP kept only for the window). E02-F02-S02 must ship before any environment is open to external users: until then, the per-account limit and the global email cap of E02-F01-S02 are the only protection against email abuse.

Notes on E02-F03 (owner decision of 2026-12-17): the set-password form's second post gets `429` from the proxy, so a parent sees `Could not verify password` after a successful reset. Adjust the proxy rule for `/password/set`; E02-F02-S03 does not change it or pin the error.

Notes on E02-F04 (from E02-F01-S02): linking an external login to an unverified account must mark the email verified (the provider reports a verified matching email), so the cleanup job never deletes an account that has an external login.

Follow-up blocking E02-F06 and any other caller of `IIdentityProviderAccounts.EndSessions`: investigate and resolve session revocation consistency before shipping a caller. Zitadel's [session search](https://github.com/zitadel/zitadel/blob/v4.22.0/internal/query/session.go) reads a projection, and [projections can lag](https://zitadel.com/docs/concepts/eventstore/implementation); an empty search can therefore miss a recently created session. The search also [filters out sessions the caller may not read](https://github.com/zitadel/zitadel/blob/v4.22.0/internal/query/session.go), so a service account without the needed permission gets an empty result that looks like success; the follow-up must cover how the adapter detects a missing permission. Establish the provider guarantees, agree a design with the owner, and verify it against the real provider. The current adapter has no production callers.

## Stories

### E02-F05-S01 OpenIddict flows spike
Milestone: M0 | Status: Done | Depends on: E01-F01-S02

Confirm before building on it that the current OpenIddict release supports everything ADR-0008 needs.

Acceptance criteria:
- A throwaway prototype in `spikes/openiddict/` demonstrates: authorization code with PKCE from a Blazor WASM client, device authorization grant (RFC 8628) from a console client, refresh token rotation, EF Core stores on PostgreSQL.
- Findings (version, license, gaps, memory impact) written into ADR-0008; ADR status set to Accepted or a replacement proposed to the owner.

Notes:
- OpenIddict 7.10.1 (Apache-2.0) supports all flows; ADR-0008 is Accepted and lists the findings, the gaps for E02-F01-S01, E02-F05-S02 to S04, and E04-F04, and a rough memory reading. Prototype and how to run it: [spikes/openiddict/README.md](https://github.com/CoffeeNova/game-over/blob/faa2a9a/spikes/openiddict/README.md) (removed later by ADR-0021; the link points to the last commit that has it).
- The spike has its own `Directory.Packages.props` and is not in `GameOver.slnx`, so CI, the inspection gate, and the license check do not see it. Its package licenses were checked by hand with the CI's `nuget-license` command and allowlist.
- Verified by the spike's tests (PostgreSQL in Testcontainers) and by a manual run: the Blazor WASM client in headless Edge (sign-in, API call, renewal with the `refresh_token` grant after a 30-second access token expired, sign-out) and the console device client (pairing confirmed in the browser, rotation, replay) against the server in the product runtime image.
- The framework's Blazor library keeps the refresh token in `sessionStorage`, against [security-and-privacy](../../architecture/security-and-privacy.md) section 4. Owner decision: a backend for frontend in the panel's own host ([ADR-0016](../../architecture/decisions/0016-web-panel-bff.md)); `web-panel` becomes a confidential client (E02-F05-S02) and the panel host is E09-F11.
- Since [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md) OpenIddict is not used: `web-panel` is a client of the identity provider, and PCs are machine identities there. The findings stay as the plan for a built-in provider.

### E02-F05-S05 Spike: Zitadel for parent identity
Milestone: M1 | Status: Done | Depends on: E02-F05-S01

Check whether Zitadel can take parent authentication off the project (owner request of 2026-12-09).

Acceptance criteria:
- Zitadel with Login V2 runs locally against PostgreSQL that accepts only TLS with a client certificate, as planned for the VM; a confidential client gets tokens with code and PKCE; negative cases are rejected.
- The same stack runs on the owner's VM; memory, CPU per sign-in, idle CPU, and parallel sign-ins are measured, without and with the owner's mitigations (healthchecks every 60 seconds, CPU limits, per-IP rate limit on password steps).
- Findings and the decision are recorded in an ADR.

Notes:
- Done on 2026-12-09. Findings, the comparison of hosted providers, and the owner's decision: [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md). Scripts and raw notes stayed in the git-ignored `.scratch/` ([ADR-0021](../../architecture/decisions/0021-repository-layout.md)).
- The spike stack is stopped on the owner's VM and stays there until the owner has it removed.

### E02-F01-S01 Register with email and password
Milestone: M1 | Status: Done | Depends on: E01-F03-S02

Acceptance criteria:
- `POST` registration creates an unverified parent account (ASP.NET Core Identity, `identity` schema).
- Password rules: length 8 to 128; below 15 characters at least one letter and one digit; not equal to the email; not on the common-password list. Changed by the owner (was: length 10 to 128, no composition rules).
- Duplicate email returns the same response as success (no account enumeration); tested.
- Email stored normalized; never written to logs (log assertion test).

Notes: breached-password check is a later story (M2). E2E scenarios: `server/registration.md` (removed by E02-F01-S06) (`SRV-REG-01` to `SRV-REG-05`, added by E15-F01-S01).
- Route: `POST /api/v1/registrations` with `{ email, password }`, anonymous. `202` with an empty body for new and existing emails; `400` validation problem otherwise. A body that is not JSON (for example `text/plain`) gets `415` from the framework ([parameter binding](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/parameter-binding)), whether or not an account exists; `415` is not listed in the OpenAPI document.
- Edge validation: built-in minimal API validation, with `services.AddValidation()` in `AddIdentityModule()` ([validation across assemblies](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/validation#register-validation-across-assemblies)); the host calls `AddProblemDetails()` for `application/problem+json`.
- Minimum response time: `Identity__Registration__MinimumResponseTime`, 0 to 5 s, default 0 (disabled), owner decision of 2026-12-06. Until E02-F01-S03 sets a value, response time can reveal whether an account exists ([security](../../architecture/security-and-privacy.md) section 4).
- Local timing, measured with the floor set to 1 ms before the default became 0, 20 requests per path, median / p90 / maximum (WSL2 on an Intel i7-10610U, not Azure hardware): with `docker run --cpus=0.25` new email 532 / 789 / 820 ms, existing email 494 / 963 / 1277 ms; without a CPU limit new email 72 / 91 / 109 ms, existing email 63 / 70 / 92 ms.
- Public types in `GameOver.Shared.Contracts` raise [CA1716](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca1716) (`Shared` is a [Visual Basic keyword](https://learn.microsoft.com/en-us/dotnet/visual-basic/language-reference/keywords/)). Owner decision: the rule is off for `src/shared/**.cs` in `.editorconfig`.
- `ParentUser` is `internal`; the test projects get `InternalsVisibleTo` (owner decision: no code is made `public` only for tests, recorded in `csharp-style.md`).
- Gap, now story E01-F01-S06: the host has no global exception handler, although [csharp-style.md](../../../.agents/rules/csharp-style.md) assumes one. Two concurrent registrations of the same new email give one `500` with ASP.NET Core's default logging. Done in E01-F01-S06: the race now gets a `500` problem response from the global handler.
- Database naming switched to snake_case for all modules ([ADR-0020](../../architecture/decisions/0020-snake-case-database-naming.md)): `EFCore.NamingConventions` applied in `AddModuleDbContext`; each module's migrations were regenerated as a single `Initial` (Identity's `Initial` and `AddParentUsers` merged). Identity's tables drop the `AspNet` prefix (owner decision): users live in `identity.users`, next to `user_claims`, `user_logins`, and `user_tokens`.
- For E02-F02-S01: the Identity user store has `AutoSaveChanges = false`, so every `UserManager` write (including lockout counters) is saved only by the module's unit of work. An error result skips the commit in the transaction behavior, so a failed sign-in must save the counter explicitly.
- Removed by E02-F01-S06 on 2026-12-11 (owner decision, [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)): registration is the parent identity provider's. The code is in git history.

### E02-F01-S02 Email verification
Milestone: M1 | Status: Done | Depends on: E02-F01-S01

Acceptance criteria:
- After registration a verification email with a single-use link (valid 24 hours) is sent through an SMTP abstraction; in dev it appears in the mail catcher. A registration for a verified account sends an "account already exists" notice instead.
- Opening the link shows a confirm page; confirming marks the email verified; reused or expired links are rejected (tests).
- Resend is possible by registering again with the same email and password. Emails are limited to 3 per account per 10 minutes (changed by the owner, was: 3 resends per hour) and by a global cap per environment.
- Emails and the confirm page in `en-US`, `ru-RU`, `es-ES`, `pt-BR`, `zh-Hans`, `it-IT`, `fr-FR` (owner decision).
- Unverified accounts cannot create a family (tested in E03-F01-S01).
- Verification never activates a password the email owner did not set ([account pre-hijacking](https://www.usenix.org/conference/usenixsecurity22/presentation/sudhodanan)): each registration of an unverified account keeps its own password, and a link activates only the password of the registration that sent it, so a later registration cannot replace the owner's password (tested). Met here for a single registration; when several registrations compete, the owner can still confirm a stranger's link, which E02-F01-S04 closes (owner decision, accepted M1 residual risk).
- Unverified accounts are deleted 7 days after creation (owner decision) by a scheduled job outside the API.

Notes: decisions: [ADR-0022](../../architecture/decisions/0022-scheduled-jobs-as-container-jobs.md) (scheduled work as container jobs), [ADR-0023](../../architecture/decisions/0023-identity-pages-on-api.md) (identity pages on the API). E2E scenarios: `server/email-verification.md` (removed by E02-F01-S06) (`SRV-VER-01` to `SRV-VER-05`); `SRV-REG-01` and `SRV-REG-02` updated. Settings and commands: [local development](../../operations/server-development.md).
- Gates passed on 2026-12-08: CSharpier check, `dotnet build GameOver.slnx` (no warnings), `server.slnf` and `windows.slnf` tests, architecture tests, inspection gate (no findings), license check.
- Manual Mailpit run on 2026-12-08 (HTTP level, no browser): registration with `locale: "ru"` answered `202`; Mailpit showed a Russian subject with text and HTML parts and a link on `PublicBaseUrl`; `GET` of the link returned the confirm form with a Russian button and all four security headers, and `/themes/light.css` was served; `POST` showed the success page; the user row had `email_confirmed = true`, `locale = ru-RU`, and a password hash, with no pending registrations left; a second `POST` showed the invalid-link page; `cleanup` exited `0`; host logs contained no email address or token. Not checked manually: visual rendering in a browser, 24-hour expiry, and the 7-day cleanup (all covered by automated tests).
- Translation spot-check: all six non-English locales (`ru-RU`, `es-ES`, `pt-BR`, `zh-Hans`, `it-IT`, `fr-FR`) of both emails and the confirm page were reviewed on 2026-12-08 and corrected (idiomatic wording in `ru-RU`, `it-IT`, `fr-FR`; consistent Spain tense in `es-ES`; `éªŒè¯` instead of `ç¡®è®¤` throughout `zh-Hans`). Open product question from the review: whether the "account already exists" email should advise changing the password; revisit with password reset (E02-F03).
- Decisions made during implementation:
  - Theme CSS (owner decision): `GameOver.Host`, not `GameOver.Identity.Api`, references `GameOver.Shared.Theming` and serves `/themes/light.css` through `MapStaticAssets()`, because the architecture rules forbid a module `Api` project from referencing it. The page also links `/_content/GameOver.Identity.Api/verify-email.css` (layout rules with theme variables only; the Content-Security-Policy forbids inline styles). `GameOver.Shared.Theming.targets` gained `ContentRoot` and `RelativePath` metadata so a host that runs from its build output serves the file.
  - Locale matching: a fixed table plus a fallback to the primary language subtag for `en`, `ru`, `es`, `pt`, `it`, `fr` (`fr-CA` gives `fr-FR`). Chinese matches only `zh`, `zh-CN`, `zh-SG`, and `zh-Hans`; Traditional Chinese (`zh-TW`, `zh-HK`, `zh-Hant`) falls back to `en-US`. Tags must be well formed and length capped before any lookup.
  - Cleanup's delete of unverified accounts takes `pg_try_advisory_xact_lock` on the account key (the same key as registration and confirmation) and skips accounts whose lock is held, so it never deletes an account a registration or confirmation is working on. Without it, a registration racing the job would hit the foreign key of `pending_registrations` and answer `500`, against the spec's goal of identical registration responses. The spec's "no lock needed" holds only for overlapping cleanup runs. Rule recorded in ADR-0022.
  - Email sender: logs kind, message ID, and SMTP status code only; SMTP client timeout 30 seconds; queue capacity 1000, a full queue drops the message with a warning; 3 attempts with waits of 1 s and 5 s.
  - `migrate` and `cleanup` validate all start-validated options, so they need the SMTP and `PublicBaseUrl` settings too. The dev compose file and the launch profiles set them; E01-F05 must do the same for the deployed jobs.
  - `PublicBaseUrl` validation also rejects user information (`https://user@host`), besides requiring an origin (scheme, host, optional port; no path other than `/`), `https` outside Development and Testing, and no query or fragment.
  - `UnitOfWork` commits an explicit transaction that a command opened (used to hold advisory locks until after all writes).
  - The registration handler depends on the public interface `IEmailLimits` (implemented by an internal class), because a public Mediator handler cannot take an internal parameter type and the handler tests substitute it.
  - MailKit 5.0.0 and MimeKit.Core 5.0.0 (MIT), checked with the CI `nuget-license` command on 2026-12-08 and listed in [ADR-0011](../../architecture/decisions/0011-license-agpl.md).
  - Backlog status values are `Todo`, `In progress`, `Blocked`, `Done` ([backlog README](../README.md)); `In progress` stands for "in review".
- Removed by E02-F01-S06 on 2026-12-11 (owner decision, [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)): email verification is the parent identity provider's. The confirm page, pending registrations, send log, and cleanup job are gone; the code is in git history. The Notifications module stays without callers (owner decision).

### E02-F01-S03 Spike: registration minimum response time on Azure
Milestone: M2 | Status: Blocked | Depends on: E01-F06, E02-F01-S01

Blocked: built-in provider only ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)).

Choose the minimum response time that hides whether an account exists on the real hosting.

Acceptance criteria:
- The new-email and existing-email registration paths are measured in the dev Container Apps environment at the configured `api` size with the floor disabled: at least 100 requests per path; median, p90, p99, and maximum recorded.
- A floor value that covers the new-email path with margin is proposed, and the owner decides.
- The value is set in the environment configuration and recorded in [security-and-privacy.md](../../architecture/security-and-privacy.md) and in this story.
- The CPU time of one password hash is recorded, as input for rate limiting (E02-F02-S02).

Notes: local numbers are in the E02-F01-S01 notes. Since E02-F01-S02 the new-email path also writes a pending registration and a send-log row and takes an advisory lock, while the verified-email path writes only a send-log row; the floor must cover the difference. Measurement code goes into the git-ignored `.scratch/` and is not committed; only the findings are ([ADR-0021](../../architecture/decisions/0021-repository-layout.md)). The floor must also cover work that only the new-email path does: `UserManager.CreateAsync` runs the password policy again, and Identity's user validator runs two extra `SELECT` queries (by user name and by email) before the `INSERT`.

### E02-F01-S04 Verify competing registrations by code
Milestone: M2 | Status: Blocked | Depends on: E02-F01-S02, E02-F02-S01

Blocked: built-in provider only ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)).

Closes the residual risk of E02-F01-S02: when an email has several pending registrations, the owner can confirm a stranger's link and activate the stranger's password.

Acceptance criteria:
- When an email has more than one pending registration (a conflict), or a registration was dropped by the rate limit, verification works only through a code from the email, typed into the same browser tab where the registration form was submitted. This proves that the person who typed the password also controls the mailbox (tested, including a stranger's code typed into the owner's tab and the owner's code typed into the stranger's tab).
- Fallback for people who closed that tab: the link from the email opens a "Set your password" page instead of activating any pending password. The link proves mailbox control, so this works like a password reset.
- The normal case (one registration, no conflict) stays as in E02-F01-S02: link, Confirm button, done.
- The M1 residual risk entry in [security-and-privacy](../../architecture/security-and-privacy.md) section 4 is removed.

Notes: Deferred.

### E02-F01-S05 JSON endpoint for email verification
Milestone: M2 | Status: Blocked | Depends on: E02-F01-S02, E09-F11 (or the first client that needs to confirm a token without the API page)

Blocked: built-in provider only ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)).

Acceptance criteria:
- First check whether a client needs it. The panel may just link to the API's confirm page; if so, close the story without building anything and record why.
- If needed: `POST /api/v1/email-verifications` with `{ token }`, anonymous, sending the same Mediator command as the confirm page. Added to the committed OpenAPI document and to Bruno (additive change, [ADR-0017](../../architecture/decisions/0017-independent-web-panel.md)).
- It follows the same conflict handling as the confirm page, including what E02-F01-S04 defines, so the endpoint is no way around it (tested).

### E02-F05-S02 Identity provider in local development
Milestone: M1 | Status: Done | Depends on: E02-F05-S05

Zitadel as the identity provider for parents and devices in the dev compose, configured to the baseline of [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md).

Acceptance criteria:
- The dev compose (`deploy/compose/docker-compose.dev.yml`) runs Zitadel (pinned version), Login V2, and a reverse proxy, with Zitadel's own database in the dev PostgreSQL. Published ports listen on `127.0.0.1`; containers run as non-root where the images allow it, and the proxy gets no Docker socket.
- An idempotent bootstrap step creates the project, the API audience, the confidential `web-panel` client (authorization code with PKCE, exact redirect URIs of the panel host), and the API's service account for the management API with only the rights E02-F05-S03 and E02-F05-S06 need, and stores the client ID, client secret, and service account key in .NET User Secrets ([ADR-0019](../../architecture/decisions/0019-local-development-configuration.md)). No secret is committed.
- The bootstrap applies the ADR-0024 baseline: email verification required (`EMAIL_VERIFICATION=true`), lockout off, "Ignore unknown usernames" on, access tokens 15 minutes for parents and machine users, parent refresh tokens with a 14-day idle lifetime, the closest password complexity, SMTP to Mailpit, and the product languages `en-US`, `ru-RU`, `es-ES`, `pt-BR`, `zh-Hans`, `it-IT`, `fr-FR` where Login V2 offers them (missing ones recorded).
- The proxy allows 1 request per 10 seconds per client IP on every password step and closes `/ui/login`; Zitadel and Login V2 have CPU limits (0.5 and 0.25 vCPU); healthchecks run every 60 seconds with a short start interval.
- Server e2e scenarios: sign-in after registration needs the emailed code (guards the undocumented switch); a second password attempt from one IP within 10 seconds gets 429.
- Whether Login V2 registration can do without first and last name is checked and recorded ([security-and-privacy](../../architecture/security-and-privacy.md) section 7).
- [Local development](../../operations/server-development.md) documents starting Zitadel, the bootstrap, and the settings table. Local admin credentials come from User Secrets or an untracked `.env`, never from the repository.

Notes: spike setup and numbers in ADR-0024. A date-time value in a compose `environment` entry must be quoted, or YAML turns it into a timestamp that Zitadel cannot parse (the first-instance PAT expiry in the spike).
- Setup and settings: [local development](../../operations/server-development.md#identity-provider). E2E scenarios: [server/identity-provider.md](../../operations/test-scenarios/e2e/server/identity-provider.md) (`SRV-IDP-01` to `SRV-IDP-04`; 01 to 03 are automated by E02-F02-S01).
- Images: Zitadel and Login V2 v4.22.0, Traefik v3.8.1 (MIT, owner decision of 2026-12-10: the proxy of the spike), all pinned by digest. Zitadel runs as `zitadel` (uid 1000), Login V2 as `nextjs`, Traefik as uid 65532 with a file provider passed as a compose `configs` content (no bind mount, so it works with a remote Docker engine such as Docker in WSL over TCP). A one-shot `zitadel-bootstrap-volume` runs as root with only `CHOWN` and `FOWNER` and no network to hand the token volumes to uid 1000, because the Zitadel image has no directory its user can write. The instance owner's token is in the volume `zitadel-admin`, which Login V2 does not mount.
- Bootstrap: the C# file-based app `deploy/compose/scripts/zitadel-bootstrap.cs` (`init` creates the untracked `deploy/compose/.env` with the masterkey, the console admin password, and the Login V2 cookie secret; `apply` configures the instance through the management and admin APIs v1 with the instance owner's token and changes only what differs). Owner decisions of 2026-12-10: `.env` is required for every compose command; panel host at `http://localhost:5090`; User Secrets keys `IdentityProvider:*` (ID `gameover-host`) and `Oidc:*` (new ID `gameover-web-host`); password complexity at least 8 characters with a digit.
- Service account `gameover-api`: role `ORG_USER_MANAGER` in the organization `GameOver`, which grants `user.write`, `user.delete`, and `session.delete` ([role mapping](https://github.com/zitadel/zitadel/blob/v4.22.0/cmd/defaults.yaml#L2024-L2043)); verified: its token reads the organization's users and projects, and the admin API answers `403`.
- Login V2 registration cannot do without first and last name: both are required in the v4.22.0 [registration form](https://github.com/zitadel/zitadel/blob/v4.22.0/apps/login/src/components/register-form.tsx#L122-L140); recorded in [security-and-privacy](../../architecture/security-and-privacy.md) section 7 and ADR-0024.
- Languages: Login V2 offers all seven product languages, with Zitadel's tags `en`, `ru`, `es`, `pt`, `zh`, `it`, `fr` (`pt` for `pt-BR`, `zh` Simplified for `zh-Hans`); none is missing. The language menu shows exactly these seven.
- Verified on 2026-12-10 against the dev compose (Docker Engine 29.4.2, Compose 5.1.3): `SRV-IDP-01` (code required after registration, a wrong code refused, the right code redirects with `code`), `SRV-IDP-02` (password posts `200`, `429`, then `200` after 10 seconds), `SRV-IDP-03` (`403`), `SRV-IDP-04` (second `apply` all `unchanged`, User Secrets byte-identical; a removed secret or key is regenerated and the old key removed); access tokens of `web-panel` and of machine users live 900 seconds and carry the project ID in `aud`; refresh tokens rotate and the old one is refused; a reused code is refused; userinfo reports `email_verified`; an unknown login name leads to the password page; Zitadel, Login V2, and the proxy are healthy about 70 seconds after Zitadel starts on an empty database and survive `down` and `up` without `-v`.
- Compose 5.1.3: with the slower identity stack, `up --wait` failed whenever `migrate` exited during the wait (exit 1 with `container ... migrate exited (0)`), and `docker compose wait migrate` finds no exited container. `mailpit` now depends on `migrate` completing successfully, so `up --wait` returns 0 after the migrations and fails when `migrate` fails; the docs no longer use `wait migrate`.
- Not covered: the 14-day refresh idle lifetime is set but not observed; Login V2 pages in other languages were not reviewed.

### E02-F05-S06 API accepts parent tokens
Milestone: M1 | Status: Done | Depends on: E02-F05-S02

The API as an OAuth resource server for parents, provider-neutral ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)).

Acceptance criteria:
- The API validates parent access tokens by issuer, audience, lifetime, asymmetric signing keys from discovery, and the configured parent client ID (`azp`, or `client_id` when absent). Tests reject another issuer or audience, expired or not-yet-valid tokens, unsigned, HMAC-signed or unknown-key tokens, another client and device tokens.
- Authentication only reads the mapping. `POST /api/v1/parents` explicitly and idempotently creates the parent account and issuer-subject mapping, returning `201` when created or `200` for the existing account; concurrent requests create one account (test).
- `GET /api/v1/parents/me` returns our parent ID and the current email verification flag, or `404` before creation. Parent endpoints require an account and return `403` with problem type `parent-account-required` when it is missing; creation and current-parent endpoints require only a valid parent token.
- The verification flag comes from the access token or userinfo, defaults to false when absent, and userinfo is cached per token until expiration plus JWT clock skew. No provider email, name, or verification flag is stored. Identity `Contracts` expose our parent ID and the flag, nothing provider-specific.
- A port in `Identity.Application` for provider account operations (delete the account, end sessions) has a Zitadel adapter in `Identity.Infrastructure`. An architecture test confines adapter references to the adapter and module infrastructure bootstrap.
- Integration tests sign parent tokens with a local test issuer and do not start Zitadel.
- Cleanup does not delete accounts with an external login (test). Logs carry the parent ID only, never provider subjects, email, names, or tokens (log assertion tests).

Notes: the owner chose explicit account creation and a userinfo cache lifetime through expiration plus JWT clock skew. Replaces the decision taken for the former E02-F05-S02 (a family claim through a Families contract): parent tokens carry no family claim; the API resolves membership per request (E03-F01-S02). The provider calls were later routed through a shared API client ([ADR-0025](../../architecture/decisions/0025-outbound-http-api-client.md)).

Gates: CSharpier, full solution build, server and Windows tests, architecture tests, inspection, and the CI NuGet license check passed. The owner accepted a runtime warning about the missing host `wwwroot` during OpenAPI generation; MSBuild reported no warnings or errors. Real-provider e2e scenarios remain for E15. The session revocation consistency follow-up above blocks any caller of `EndSessions`.

E02-F01-S06 later changed two criteria: Identity now stores the parent's verified email, and the cleanup of unverified accounts (with its external-login test) was removed.

### E02-F01-S06 Remove the built-in registration and keep a copy of the parent email
Milestone: M1 | Status: Done | Depends on: E02-F05-S06

Removes the built-in registration of E02-F01-S01 and E02-F01-S02 and stores a copy of the parent's verified email, so the product can find its parents again after moving to another identity provider ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md), owner decision of 2026-12-11; this replaces the earlier plan to park the code behind a setting).

Acceptance criteria:
- `POST /api/v1/registrations`, `/verify-email`, pending registrations, the send log, the cleanup of unverified accounts, the password policy, and ASP.NET Core Identity are removed with their tests, settings (`Identity__Registration__*`, `Identity__EmailVerification__*`), Bruno requests, and e2e scenarios (`SRV-REG-*`, `SRV-VER-*`).
- Removing `POST /api/v1/registrations` from the committed OpenAPI document is a breaking change under [ADR-0017](../../architecture/decisions/0017-independent-web-panel.md): the pull request carries the owner's `api-breaking-approved` label. No client uses the endpoint yet.
- A parent is the aggregate `Parent` in table `identity.parents`: ID, provider issuer and subject (unique together), email (nullable, not unique), creation time. Identity's migrations are replaced by one new `Initial` (nothing is deployed; local databases drop the `identity` schema once).
- `POST /api/v1/parents` stores the email when the provider marks it verified, replaces it when the verified email changed, and keeps it when the new email is unverified or missing (tests). The email comes from the access token when it has a Boolean `email_verified` that is false, or true together with `email`, otherwise from userinfo.
- A token that carries the API's internal claim names cannot inject a parent ID, verification flag, or email (test). The email never appears in logs (test).
- The Notifications module and the identity page infrastructure of [ADR-0023](../../architecture/decisions/0023-identity-pages-on-api.md) stay without callers (owner decisions). The `cleanup` command stays and has no job.
- [security and privacy](../../architecture/security-and-privacy.md), ADR-0024, local development, deployment, and the parents e2e scenarios (`SRV-PAR-04`) describe the result.

Notes: shipped in the same pull request as E02-F05-S06 (#23), merged on 2026-12-12 with the `api-breaking-approved` label.

### E02-F01-S07 Custom registration page
Milestone: M2 | Priority: Should | Status: Blocked | Depends on: E02-F05-S02

Provide a registration page consistent with the product design using Zitadel branding or a maintained Login V2 fork.

Notes: owner decision of 2026-12-14: registration stays on the Zitadel Login V2 page, so the login-instead-of-names criterion is blocked. Login V2 requires first and last name, and branding cannot hide them. A fork is rejected. A custom registration page with the login only is the remaining option; it would call Zitadel through a narrow endpoint of the API (the key stays in the API) and needs ADR-0016, ADR-0017, and ADR-0024 updates. Google and Microsoft sign-up gives Zitadel the same names from the provider.

Acceptance criteria:
- The owner chooses between provider branding and a Login V2 fork; document the choice and its upgrade and maintenance costs.
- The page supports the product languages and the provider's registration and email verification flow without moving password handling into the Game Over API.
- The user journey is covered by an end-to-end scenario and complies with the privacy requirements in [security-and-privacy](../../architecture/security-and-privacy.md).
- Registration asks for a login chosen by the parent instead of first and last name (owner decision of 2026-12-13: real names are not needed). The login replaces the first name in the login copy of E02-F01-S08. Blocked by the owner decision of 2026-12-14 (see Notes).

### E02-F01-S08 Keep a copy of the parent login
Milestone: M1 | Status: Done | Depends on: E02-F01-S06

Family members are shown by login, not by ID or email (owner decision of 2026-12-13, raised in E03-F01-S01).

Acceptance criteria:
- `identity.parents` gets a nullable `login` column. `POST /api/v1/parents` writes it on creation and replaces it when it changed, like the email copy.
- Until E02-F01-S07 adds a login to registration, the login is the parent's first name, the standard OIDC claim `given_name` (the panel and Bruno request the `profile` scope). It comes only from data authentication already has (the token, or the userinfo answer it fetched); no extra provider call and no stored token. `GET /api/v1/parents/me` returns the stored login.
- Identity `Contracts` expose the login and the verified email by parent ID for other modules.
- [Security and privacy](../../architecture/security-and-privacy.md) section 7 and [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md) record the copy. The login never appears in logs (test).

Notes:
- Owner decisions of 2026-12-13: the login is `given_name` only (no family name). No stored raw token and no extra userinfo call for the name; no Zitadel Action to put profile claims into access tokens. Zitadel never puts `given_name` into a JWT access token ([claims](https://zitadel.com/docs/apis/openidoauth/claims)), so with Zitadel it comes from the userinfo answer authentication already fetches for the email. Details: ADR-0024 (update of 2026-12-13), [security and privacy](../../architecture/security-and-privacy.md) sections 4 and 7.
- Architect's calls: the login is trimmed and cut to 200 characters; a `given_name` that is not a JSON string counts as missing; `IParentProfiles.List` leaves out unknown IDs; `GET /api/v1/parents/me` reads the login from the database.
- The e2e scenario `SRV-PAR-05` is written and was not run against the dev compose in this story.

### E02-F01-S09 Choose a login after sign-in
Milestone: M2 | Priority: Should | Status: Todo | Depends on: E02-F01-S08, E02-F05-S02

Registration stays on the Zitadel Login V2 page, which asks for first and last name (owner decision of 2026-12-14, see E02-F01-S07). After the first sign-in the parent chooses a login in the panel, and the login becomes the sign-in name in Zitadel.

Acceptance criteria:
- After the first sign-in, a parent without a chosen login sees one field in the panel to choose it. The page is in the product languages and gives the rules for a valid login.
- The login is saved as the Zitadel username through the API. The web host calls a narrow API endpoint; the service account key stays in the API (owner decision of 2026-12-14, the proxy option).
- The login is unique in the instance; a taken login gets a clear error without revealing other accounts.
- Sign-in accepts the chosen login and the email while email sign-in stays enabled (test on the dev compose).
- The login copy of E02-F01-S08 takes the chosen login from then on.
- The endpoint names the parent authorization policy (the caller is signed in) and is rate limited per account and per IP.
- [Security and privacy](../../architecture/security-and-privacy.md) and [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md) describe the result; ADR-0016 and ADR-0017 are updated for the web host call.

Notes:
- Not verified: that `UpdateUser` in the Zitadel User API accepts a new `username` for an existing user. Check on the dev compose before the design.
- Not verified: whether Zitadel lets the user change the username in its own settings.
- The login is visible to family members as the copy from E02-F01-S08, so a login shown in the panel is never the email.
- A login received before the parent's first choice is not trusted: a stranger who registered the email first may have chosen it. E02-F02-S03 records this residual risk.

### E02-F05-S03 Device machine identities
Milestone: M1 | Status: Done | Depends on: E02-F05-S06

Each PC is a machine identity at the identity provider, bound to the public key the PC generated ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)). Pairing codes and their endpoints are E04-F01-S01 and E04-F01-S02.

Acceptance criteria:
- Identity `Contracts` offer creating a device identity (our device ID, family ID, RSA public key) and deactivating it. Identity stores the device ID, family ID, public key, provider issuer and subject, and the status; it never receives or stores a private key.
- A port in `Identity.Application` with a Zitadel adapter: creating makes a machine user for the device ID, sets the `family_id` metadata, and registers the public key; deactivating deactivates the machine user. Only the adapter knows Zitadel's API, metadata, and scope names.
- Creating is idempotent per device ID: a retry after a partial failure finds or completes the existing machine user and creates no second one (test with a fake adapter that fails midway).
- Only an RSA public key of at least 2048 bits in a standard encoding is accepted; anything else is a validation error (tests).
- The pairing response data the PC needs (subject, token endpoint, scopes to request) comes from configuration and the adapter, nothing hard-coded in the client.
- Integration tests use a fake adapter. A server e2e scenario against the dev compose shows that a created identity gets a token with an assertion signed by its key, that a key of another PC is rejected, and that a deactivated identity gets no new token.

Notes: spike numbers in ADR-0024 (a new key becomes usable after about 0.27 s; deactivating stops new tokens at once). The calling order between Devices and Identity, retries, and compensation are designed in E04-F01-S02 (backend rule on flows across modules).
- Owner decisions of 2026-12-12: `IError` and the shared errors moved from `BuildingBlocks.Domain` to `BuildingBlocks.Contracts`, so a module `Contracts` interface can return them (ADR-0013, ADR-0014 update, `csharp-style.md`, reference rule `BuildingBlocks.Domain` to `BuildingBlocks.Contracts`). The e2e criterion is met by scenarios written now ([server/device-identities.md](../../operations/test-scenarios/e2e/server/device-identities.md), `SRV-DID-01` to `SRV-DID-03`, runnable once the pairing endpoints exist) plus a manual run of the real adapter against the dev compose.
- Contract for E04: `IDeviceIdentities` in `GameOver.Identity.Contracts.Devices`. `Create(deviceId, familyId, publicKey)` returns `DeviceIdentityModel` (subject, key ID, token endpoint, assertion audience, scopes), `ValidationError`, or `ConflictError` (the device ID already has another family or key, or is deactivated). It is idempotent: a repeat with the same input returns the stored identity without provider writes, so the key is never rotated under a paired PC. `Find` returns only active identities, so Devices never stores a provider subject. `Deactivate` is idempotent and, when no row exists, also deactivates a machine user left by a create that failed before storing; `NotFoundError` only when neither exists. Each call commits on its own.
- Design: the provider is the record of a half-finished create, and a PostgreSQL advisory lock on the device ID serializes retries. Provider calls run before the row is stored. The Zitadel machine user ID and user name are our device ID, so a retry whose lookup misses the user gets `409` on create instead of a second user. Registering the key removes the user's other keys. Details in ADR-0024 (Implementation) and [security-and-privacy](../../architecture/security-and-privacy.md) sections 4 and 7. Mapping to `DeviceIdentityModel` uses Mapperly (`DeviceIdentityMapper`).
- Keys: PEM SubjectPublicKeyInfo, RSA 2048 to 4096 bits, input at most 2048 characters (the upper limits are the architect's call). Zitadel requires a key expiry; the adapter sets 2099-12-31. Key rotation is a follow-up.
- Manual run on 2026-12-12 against the dev compose (Zitadel v4.22.0, Docker Engine 29.10.1 in Docker Desktop), through `IDeviceIdentities` in the host's container with the real adapter and PostgreSQL. The harness stays in the git-ignored `.scratch/`. Results: create returned the sign-in data, and a repeat returned the same key ID. The JWT profile grant with the PC's key answered `200` after about 2 s on a cold Zitadel, with `sub` = the device ID, the project ID in `aud`, metadata `family_id` = the family ID, a 900 s lifetime, and no refresh token. An assertion signed by another key got `400 invalid_grant`. A create with another family got `ConflictError`. After deactivation the grant got `400` (`Errors.User.NotActive`). Deactivating with no row found and deactivated the machine user. A retry after a lost row reused the machine user with a new key, and its token worked. Deactivating a user that Zitadel had already deactivated got `400` from Zitadel and succeeded through the state check.

### E02-F05-S04 API accepts device tokens
Milestone: M1 | Status: Done | Depends on: E02-F05-S03

Acceptance criteria:
- The API validates device access tokens like parent tokens (issuer, audience, lifetime, signing keys from discovery) and maps the subject to our device ID through Identity.
- A device token is refused (401, tests) when its subject is unknown, its device identity is deactivated (including a token issued before deactivation and still within its 15 minutes), or its `family_id` differs from the family stored for the device.
- A device token never reaches parent endpoints, and a parent token never reaches device endpoints (tests).
- The family claim is read by the provider adapter (Zitadel puts metadata in the token as base64); the rest of the code sees only our device ID and family ID.
- Integration tests sign device tokens with the local test issuer.

Notes: no refresh token exists on the PC; it renews by signing a new assertion (E04-F01-S03). Device token lifetime is a provider setting (E02-F05-S02).
- See the implementation note in [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md), [security and privacy](../../architecture/security-and-privacy.md) section 4 (validation and residual risks).
- Observed Zitadel v4.22.0 tokens from one JWT profile grant (recorded on 2026-12-13 against the dev compose). Access token: `sub` = `client_id` = our device ID, no `azp`, `aud` = `[project ID]`, 900 s lifetime, no `at_hash`, no `auth_time`. ID token (returned because of scope `openid`): same `sub` and `client_id`, `azp` = device ID, `aud` = `[project ID, device ID]`, `at_hash` and `auth_time` present, `exp - iat` = 0 s; it passes audience and lifetime checks, so the API refuses it by shape. Metadata: Zitadel's [claims page](https://zitadel.com/docs/apis/openidoauth/claims) documents `urn:zitadel:iam:user:metadata` as an array, the observed tokens carry an object (`{"family_id": "<base64>"}`), and the adapter follows the observed shape. The adapter also accepts a single-entry array, because the JWT library flattens arrays into one claim per element; only arrays of two or more entries are refused. No refresh token.
- Fixtures: the unit test fixtures (`ZitadelV422Tokens`) use synthetic values for volatile claims (IDs, times, hashes), because no recording file was available when they were written; the claim names and shapes are the observed ones.
- Owner decisions of 2026-12-13: approach 1 (a second bearer scheme `DeviceBearer` and policy `DeviceToken`, no default scheme). Q1: the endpoint authorization test lives in `GameOver.Host.IntegrationTests` and checks every endpoint of the production host against an allowlist of anonymous endpoints. Q2: refusal log levels per the design's table, only the device ID from the registry row is logged, no sampling. Q3: no metric (no pipeline exists), a distinct Warning for a bad family claim, version-pinned fixtures, and the e2e scenario `SRV-DID-04`. Q4: `act` and `may_act` are refused for parent tokens too.
- Security review of 2026-12-13 (M1, M2, L1 to L6): separation through caller identities (`GameOver.Parent`, `GameOver.Device`) checked by an ordinal requirement on every policy, so combining policies cannot let one token kind through as the other; positive token shape in the adapter instead of deny rules; case-insensitive internal claim names; no default scheme (consequences recorded); identical 401 responses for registry refusals; logs without token values; version-pinned fixtures and a scenario for the metadata shape. Residual risks are recorded in security and privacy section 4.
- Implementation facts: the default `AuthenticationType` of a validated token identity is `AuthenticationTypes.Federation` (confirmed by a unit test). The endpoint authorization test allowlists the development-only `Fallback {**path:file}` static asset endpoint narrowly (route pattern, display name, GET and HEAD only, no authorization data); source: [StaticAssetDevelopmentRuntimeHandler](https://github.com/dotnet/aspnetcore/blob/main/src/StaticAssets/src/Development/StaticAssetDevelopmentRuntimeHandler.cs). No endpoint was added, so the OpenAPI document and the Bruno collection are unchanged.

### E02-F02-S01 Identity provider e2e test infrastructure
Milestone: M1 | Status: Done | Depends on: E02-F05-S02, E02-F05-S06

Reusable browser and HTTP tests exercise the parent identity provider's pages and endpoints against the dev compose ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)).

Acceptance criteria:
- Scenario tests report inconclusive with a clear message when required settings or services are unavailable, without downloading Chromium.
- Registration requires the emailed code before an authorization code is returned; the exchanged code yields an access token (`SRV-IDP-01`).
- A second password attempt within 10 seconds from one IP gets 429, and sign-in continues after the wait (`SRV-IDP-02`).
- Login V1 is closed with 403 (`SRV-IDP-03`).
- `SRV-SIG-01` to `06` are in the scenario catalog for E02-F02-S03.

Notes:
- Owner decisions of 2026-12-16: Playwright drives the real Login V2 pages; HTTP-only tests would bypass those pages and their email verification switch, while manual-only tests would not automate the story. Playwright for .NET 1.66.0 is MIT; its driver is Apache-2.0.
- The scope was split so this story delivers the infrastructure and `SRV-IDP-01` to `03`, while E02-F02-S03 covers the original sign-in protection checks.
- On 2026-12-16, the suite passed against Zitadel v4.22.0 in 1 minute 23 seconds. With the provider proxy and Mailpit stopped, helper tests passed and all three scenarios were inconclusive without downloading Chromium. Two separate runs encountered a three-second service probe timeout even though a separate HTTP check succeeded; the cause was not established.

### E02-F02-S03 Sign-in protection scenarios
Milestone: M1 | Status: Done | Depends on: E02-F02-S01

Sign-in and sign-out pages are the parent identity provider's ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)). The scenarios use the identity provider e2e infrastructure against the dev compose.

Acceptance criteria:
- A wrong password and an unknown email get the same response. Registration with an email that already exists does not reveal the account, or the difference is recorded as a residual risk for the owner.
- A parent with an unverified email cannot finish sign-in; the API refuses family creation for an unverified email (with E03-F01-S01).
- Password attempts beyond 1 per 10 seconds from one IP get 429. Zitadel's lockout is off, so nobody can lock a parent out (owner decision).
- Pre-hijacking ([Sudhodanan and Paverd](https://www.usenix.org/conference/usenixsecurity22/presentation/sudhodanan)): the case "a stranger registers the parent's email first" is run, and what the real owner sees and whether the stranger's password survives the owner's password reset is recorded; gaps go to the owner as residual risks in [security-and-privacy](../../architecture/security-and-privacy.md) section 4.
- Sign-out ends the provider session, so the next sign-in asks for the password again (with E09-F11-S01).

Notes:
- Throttling per client beyond per IP and an edge protection stay owner ideas (notes above).
- At the provider level, first confirm a second authorization reuses the session without a password, then follow the end-session endpoint with `id_token_hint` and confirm the next authorization asks for a password. Sign-out through `/auth/logout` is E09-F11-S01.
- Existing-email registration reveals an account; the owner accepted this residual risk on 2026-12-17. The test checks the refusal, unchanged email count, and original password, but does not prove that no second account exists. A one-time read of Zitadel v4.22.0 `projections.users14` on 2026-12-17 found exactly one user for the email.
- A stranger can choose the first name when registering the parent's email; after a password reset, the E02-F01-S08 login copy may retain it. This residual risk is in [security and privacy](../../architecture/security-and-privacy.md) section 4; E02-F01-S09 resolves it by requiring the parent's choice.
- The live pre-hijacking check on 2026-12-17 received a reset email, and the owner chose to test that observed recovery path. The stranger's password no longer worked after the reset, and the next sign-in still required email verification.
- On 2026-12-17, the complete suite passed against Zitadel v4.22.0 in 8 minutes 18 seconds.
- The API refusal to create a family for an unverified email is covered by `UnverifiedParentFamilyEndpointsTests.PostFamilies_ReturnsForbidden_WhenEmailIsUnverified` in `GameOver.Host.IntegrationTests`; no e2e test is needed for it.

### E02-F05-S07 Choose where the parent identity provider runs
Milestone: M1 | Status: Todo | Depends on: E02-F05-S02, E01-F05

Decide how `dev` and `prod` get the parent identity provider before the first deployment that needs sign-in (at the latest the M1 end-to-end scenario, E01-F03-S05).

Acceptance criteria:
- Options compared with the spike numbers and current prices: Zitadel on the owner's VM, Zitadel in Container Apps, Zitadel Cloud, another hosted provider, a built-in provider. Criteria: monthly cost against the budget, VM memory and CPU headroom, separation of `dev` and `prod`, patching (VM changes run only by runbook), GDPR (erasure, sub-processors, EU hosting), exit path.
- The owner decides. ADR-0024, `cost-model.md`, `security-and-privacy.md`, and `deployment.md` record the choice, and follow-up stories for the deployment (runbook or Bicep, DNS and TLS, secrets) are added.
- For self-hosted Zitadel: a request from outside shows that the reverse proxy sees the real client IP, which the per-IP rate limit needs.
- Only the required OIDC endpoints and Login V2 are public at the reverse proxy; all other Zitadel paths are closed to external clients and checked from outside.

Notes: numbers and options in [cost-model](../../architecture/cost-model.md) section 1 and ADR-0024.

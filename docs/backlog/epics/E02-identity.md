# E02 Identity and access

Goal: parents sign up and sign in securely, with email or a common external provider, and can always recover access. Devices and clients get tokens through standard OAuth flows.

Architecture: [ADR-0008](../../architecture/decisions/0008-identity-openiddict.md), [security](../../architecture/security-and-privacy.md) section 4, [overview](../../architecture/overview.md) section 8.7.

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E02-F01 | Email registration | Sign up with email and password, email verification, breached-password and length checks | MVP | Must | E01-F01 |
| E02-F02 | Sign in and protection | Sign in, sign out, lockout, rate limiting on auth endpoints | MVP | Must | E02-F01 |
| E02-F03 | Password reset | Single-use, short-lived email link; all sessions revoked after reset | MVP | Must | E02-F01, E11-F02 |
| E02-F04 | External login | Google and Microsoft sign-in and sign-up; safe account linking (verified matching email only); add or remove a provider in settings | MVP | Must | E02-F01 |
| E02-F05 | OAuth server | OpenIddict: authorization code + PKCE for the web panel, device authorization grant for PCs, rotating refresh tokens with reuse detection, signing key management. Starts with a spike confirming all flows | MVP | Must | E01-F01 |
| E02-F06 | Session management | List active sessions, sign out everywhere | MVP | Should | E02-F05 |
| E02-F07 | MFA (TOTP) | Optional TOTP with recovery codes | MVP | Could | E02-F02 |
| E02-F08 | MFA required | Enforce MFA for all parents | Public | Must | E02-F07 |
| E02-F09 | Apple and other providers | Additional external login providers | Post-MVP | Should | E02-F04 |

Notes on E02-F02 rate limiting (owner decision of 2026-12-06): stays in M2. Later the owner wants throttling per client (not only per IP), and to evaluate a CDN or edge protection in front of the API; a CDN needs an ADR and a `cost-model.md` update (budget rule in `AGENTS.md`).

Notes on E02-F02 rate limiting (owner decision of 2026-12-07): E02-F01-S02 limits verification emails to 3 per account per 10 minutes, which lets a stranger who keeps registering an email lock its owner out of verification (residual risk in [security-and-privacy](../../architecture/security-and-privacy.md) section 4). E02-F02-S02 must switch that limit to a key of account plus client IP (trusted forwarded header, hashed IP kept only for the window). E02-F02-S02 must ship before any environment is open to external users: until then, the per-account limit and the global email cap of E02-F01-S02 are the only protection against email abuse.

Notes on E02-F04 (from E02-F01-S02): linking an external login to an unverified account must mark the email verified (the provider reports a verified matching email), so the cleanup job never deletes an account that has an external login. Design: [email verification spec](../../superpowers/specs/2026-12-07-email-verification-design.md).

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

### E02-F01-S01 Register with email and password
Milestone: M1 | Status: Done | Depends on: E01-F03-S02

Acceptance criteria:
- `POST` registration creates an unverified parent account (ASP.NET Core Identity, `identity` schema).
- Password rules: length 8 to 128; below 15 characters at least one letter and one digit; not equal to the email; not on the common-password list. Changed by the owner (was: length 10 to 128, no composition rules).
- Duplicate email returns the same response as success (no account enumeration); tested.
- Email stored normalized; never written to logs (log assertion test).

Notes: breached-password check is a later story (M2). Design: [spec](../../superpowers/specs/2026-12-05-email-registration-design.md). E2E scenarios: [server/registration.md](../../operations/test-scenarios/e2e/server/registration.md) (`SRV-REG-01` to `SRV-REG-05`, added by E15-F01-S01).
- Route: `POST /api/v1/registrations` with `{ email, password }`, anonymous. `202` with an empty body for new and existing emails; `400` validation problem otherwise. A body that is not JSON (for example `text/plain`) gets `415` from the framework ([parameter binding](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/parameter-binding)), whether or not an account exists; `415` is not listed in the OpenAPI document.
- Edge validation: built-in minimal API validation, with `services.AddValidation()` in `AddIdentityModule()` ([validation across assemblies](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/validation#register-validation-across-assemblies)); the host calls `AddProblemDetails()` for `application/problem+json`.
- Minimum response time: `Identity__Registration__MinimumResponseTime`, 0 to 5 s, default 0 (disabled), owner decision of 2026-12-06. Until E02-F01-S03 sets a value, response time can reveal whether an account exists ([security](../../architecture/security-and-privacy.md) section 4).
- Local timing, measured with the floor set to 1 ms before the default became 0, 20 requests per path, median / p90 / maximum (WSL2 on an Intel i7-10610U, not Azure hardware): with `docker run --cpus=0.25` new email 532 / 789 / 820 ms, existing email 494 / 963 / 1277 ms; without a CPU limit new email 72 / 91 / 109 ms, existing email 63 / 70 / 92 ms.
- Public types in `GameOver.Shared.Contracts` raise [CA1716](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca1716) (`Shared` is a [Visual Basic keyword](https://learn.microsoft.com/en-us/dotnet/visual-basic/language-reference/keywords/)). Owner decision: the rule is off for `src/shared/**.cs` in `.editorconfig`.
- `ParentUser` is `internal`; the test projects get `InternalsVisibleTo` (owner decision: no code is made `public` only for tests, recorded in `csharp-style.md`).
- Gap, now story E01-F01-S06: the host has no global exception handler, although [csharp-style.md](../../../.agents/rules/csharp-style.md) assumes one. Two concurrent registrations of the same new email give one `500` with ASP.NET Core's default logging. Done in E01-F01-S06: the race now gets a `500` problem response from the global handler.
- Database naming switched to snake_case for all modules ([ADR-0020](../../architecture/decisions/0020-snake-case-database-naming.md)): `EFCore.NamingConventions` applied in `AddModuleDbContext`; each module's migrations were regenerated as a single `Initial` (Identity's `Initial` and `AddParentUsers` merged). Identity's tables drop the `AspNet` prefix (owner decision): users live in `identity.users`, next to `user_claims`, `user_logins`, and `user_tokens`.
- For E02-F02-S01: the Identity user store has `AutoSaveChanges = false`, so every `UserManager` write (including lockout counters) is saved only by the module's unit of work. An error result skips the commit in the transaction behavior, so a failed sign-in must save the counter explicitly.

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

Notes: design: [spec](../../superpowers/specs/2026-12-07-email-verification-design.md). Decisions: [ADR-0022](../../architecture/decisions/0022-scheduled-jobs-as-container-jobs.md) (scheduled work as container jobs), [ADR-0023](../../architecture/decisions/0023-identity-pages-on-api.md) (identity pages on the API). E2E scenarios: [server/email-verification.md](../../operations/test-scenarios/e2e/server/email-verification.md) (`SRV-VER-01` to `SRV-VER-05`); `SRV-REG-01` and `SRV-REG-02` updated. Settings and commands: [local development](../../operations/local-development.md).
- Gates passed on 2026-12-08: CSharpier check, `dotnet build GameOver.slnx` (no warnings), `server.slnf` and `windows.slnf` tests, architecture tests, inspection gate (no findings), license check.
- Manual Mailpit run on 2026-12-08 (HTTP level, no browser): registration with `locale: "ru"` answered `202`; Mailpit showed a Russian subject with text and HTML parts and a link on `PublicBaseUrl`; `GET` of the link returned the confirm form with a Russian button and all four security headers, and `/themes/light.css` was served; `POST` showed the success page; the user row had `email_confirmed = true`, `locale = ru-RU`, and a password hash, with no pending registrations left; a second `POST` showed the invalid-link page; `cleanup` exited `0`; host logs contained no email address or token. Not checked manually: visual rendering in a browser, 24-hour expiry, and the 7-day cleanup (all covered by automated tests).
- Translation spot-check: all six non-English locales (`ru-RU`, `es-ES`, `pt-BR`, `zh-Hans`, `it-IT`, `fr-FR`) of both emails and the confirm page were reviewed on 2026-12-08 and corrected (idiomatic wording in `ru-RU`, `it-IT`, `fr-FR`; consistent Spain tense in `es-ES`; `验证` instead of `确认` throughout `zh-Hans`). Open product question from the review: whether the "account already exists" email should advise changing the password; revisit with password reset (E02-F03).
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

### E02-F01-S03 Spike: registration minimum response time on Azure
Milestone: M2 | Status: Todo | Depends on: E01-F06, E02-F01-S01

Choose the minimum response time that hides whether an account exists on the real hosting.

Acceptance criteria:
- The new-email and existing-email registration paths are measured in the dev Container Apps environment at the configured `api` size with the floor disabled: at least 100 requests per path; median, p90, p99, and maximum recorded.
- A floor value that covers the new-email path with margin is proposed, and the owner decides.
- The value is set in the environment configuration and recorded in [security-and-privacy.md](../../architecture/security-and-privacy.md) and in this story.
- The CPU time of one password hash is recorded, as input for rate limiting (E02-F02-S02).

Notes: local numbers are in the E02-F01-S01 notes. Since E02-F01-S02 the new-email path also writes a pending registration and a send-log row and takes an advisory lock, while the verified-email path writes only a send-log row; the floor must cover the difference. Measurement code goes into the git-ignored `.scratch/` and is not committed; only the findings are ([ADR-0021](../../architecture/decisions/0021-repository-layout.md)). The floor must also cover work that only the new-email path does: `UserManager.CreateAsync` runs the password policy again, and Identity's user validator runs two extra `SELECT` queries (by user name and by email) before the `INSERT`.

### E02-F01-S04 Verify competing registrations by code
Milestone: M2 | Status: Todo | Depends on: E02-F01-S02, E02-F02-S01

Closes the residual risk of E02-F01-S02: when an email has several pending registrations, the owner can confirm a stranger's link and activate the stranger's password.

Acceptance criteria:
- When an email has more than one pending registration (a conflict), or a registration was dropped by the rate limit, verification works only through a code from the email, typed into the same browser tab where the registration form was submitted. This proves that the person who typed the password also controls the mailbox (tested, including a stranger's code typed into the owner's tab and the owner's code typed into the stranger's tab).
- Fallback for people who closed that tab: the link from the email opens a "Set your password" page instead of activating any pending password. The link proves mailbox control, so this works like a password reset.
- The normal case (one registration, no conflict) stays as in E02-F01-S02: link, Confirm button, done.
- The M1 residual risk entry in [security-and-privacy](../../architecture/security-and-privacy.md) section 4 is removed.

Notes: design context: [email verification spec](../../superpowers/specs/2026-12-07-email-verification-design.md), Deferred.

### E02-F01-S05 JSON endpoint for email verification
Milestone: M2 | Status: Todo | Depends on: E02-F01-S02, E09-F11 (or the first client that needs to confirm a token without the API page)

Acceptance criteria:
- First check whether a client needs it. The panel may just link to the API's confirm page; if so, close the story without building anything and record why.
- If needed: `POST /api/v1/email-verifications` with `{ token }`, anonymous, sending the same Mediator command as the confirm page. Added to the committed OpenAPI document and to Bruno (additive change, [ADR-0017](../../architecture/decisions/0017-independent-web-panel.md)).
- It follows the same conflict handling as the confirm page, including what E02-F01-S04 defines, so the endpoint is no way around it (tested).

### E02-F02-S01 Sign-in and sign-out pages
Milestone: M1 | Status: Todo | Depends on: E02-F05-S02, E10-F01-S01

Acceptance criteria:
- Server-rendered sign-in, sign-out, and registration pages on the API (used by the OAuth authorization endpoint), styled with generated theme CSS, in `en-US`, `ru-RU`, `es-ES`, `pt-BR`, `zh-Hans`, `it-IT`, `fr-FR` (owner decision in E02-F01-S02). Rendered as Razor components through `RazorComponentResult` by the Identity module (ADR-0023).
- Lockout after 5 failed attempts for 15 minutes (Identity lockout); tested.
- Anti-forgery on all forms; cookies Secure, HttpOnly, SameSite=Lax for the auth cookie.

Notes: rate limiting per IP is M2 (E02-F02-S02).

### E02-F05-S02 OpenIddict server setup
Milestone: M1 | Status: Todo | Depends on: E02-F05-S01, E02-F01-S01

Acceptance criteria:
- OpenIddict server in the Identity module with EF Core stores in the `identity` schema.
- Discovery document at `/.well-known/openid-configuration`.
- Signing and encryption keys loaded from configuration; dev generates and persists keys locally; production fails to start without configured keys (test).
- Clients registered by a seeding step: `web-panel` (confidential, code + PKCE, exact redirect URIs of the panel host, secret from configuration, [ADR-0016](../../architecture/decisions/0016-web-panel-bff.md)) and `windows-device` (public, device grant only).
- Only `S256` is accepted as code challenge method; the discovery document does not list `plain`.
- Integration test performs code + PKCE with the client secret and gets an access token with the parent's user ID and family claims; a request without the secret is rejected.

Notes: the pitfalls found in the spike (persisted Data Protection keys, `prompt=none`, per-client token lifetimes) are listed in [ADR-0008](../../architecture/decisions/0008-identity-openiddict.md).

### E02-F05-S03 Device authorization grant
Milestone: M1 | Status: Todo | Depends on: E02-F05-S02

Acceptance criteria:
- `/connect/device` issues a device code and an 8-character user code (unambiguous alphabet), valid 10 minutes.
- A signed-in, verified parent confirms the user code in the panel (API endpoint) and selects the family; only Owners and Admins of that family can confirm (cross-family test).
- The device polls the token endpoint and receives an access token and a refresh token whose subject is a new Device ID, scoped to that family.
- User code entry is rate limited (10 attempts per 10 minutes per parent); tested.

### E02-F05-S04 Refresh token rotation
Milestone: M1 | Status: Todo | Depends on: E02-F05-S03

Acceptance criteria:
- Access tokens live 15 minutes. Parent refresh tokens rotate on every use, sliding lifetime 14 days. Device refresh tokens rotate on every use, sliding lifetime 90 days.
- A revoked device (E04-F04, later) cannot refresh; covered by a test that revokes the authorization directly.

Notes: reuse detection that revokes the whole token family is M2.

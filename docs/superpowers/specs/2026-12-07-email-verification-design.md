# Email verification (E02-F01-S02) design

## Intent

A parent proves they own the email they registered with. Verification gates family creation (E03-F01-S01) and sign-in (E02-F02-S01), and it narrows the account pre-hijacking gap left by E02-F01-S01: a stranger who registers someone else's email with a password they know should not get that password activated ([security-and-privacy.md](../../architecture/security-and-privacy.md) section 4, [Sudhodanan and Paverd, USENIX Security 2022](https://www.usenix.org/conference/usenixsecurity22/presentation/sudhodanan)). The case of several competing registrations is finished by a later story (see Deferred).

It is also the first story that sends email, renders a server-side page, and runs scheduled work, so it sets those conventions.

## Goals

- Every registration sends exactly one email, within the rate limits: a verification link for a new or unverified account, an "account already exists" notice for a verified one.
- A single-use link, valid 24 hours, opens a confirm page; confirming marks the email verified and activates the password of the registration that sent the link.
- Reused, expired, and unknown links are rejected.
- At most 3 emails per account per 10 minutes (owner decision, changed from "3 resends per hour"), plus a global cap per environment.
- Unverified accounts are deleted 7 days after creation (owner decision) by a scheduled job outside the API.
- Emails and the confirm page in seven languages from the start (owner decision): `en-US`, `ru-RU`, `es-ES`, `pt-BR`, `zh-Hans`, `it-IT`, `fr-FR`.
- In dev, emails appear in Mailpit.

## Non-goals

- Choosing the production email provider (E11-F02). This story needs only SMTP settings.
- Sign-in, and blocking unverified accounts from signing in (E02-F02-S01). Family creation check (E03-F01-S01).
- Password reset (E02-F03). The "account already exists" email mentions signing in; it links to reset once E02-F03 exists.
- Rate limiting per IP (E02-F02-S02, M2).
- A persistent email outbox. ADR-0014 names it as the upgrade path.
- The Azure resource for the scheduled job (Bicep is E01-F05). This story documents it and makes the command work.
- Everything under Deferred.

## Anti-goals

- A registration response, or response time, that differs between new, unverified, and verified emails beyond what E02-F01-S01 already accepts.
- A token, a verification URL, or an email address in a log record, including framework request logs and SMTP errors.
- Links or form targets built from the request's `Host` header (host header injection would send parents to another domain).
- Work that silently stops when the API scales to zero (dev `api` has min 0 replicas, [ADR-0018](../../architecture/decisions/0018-azure-container-apps-shared-vm-postgresql.md)).
- A way for anyone to make the server send unbounded email.

## Constraints

- [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md): Identity reaches Notifications only through `GameOver.Notifications.Contracts`. Domain and Application stay free of ASP.NET Core and EF. A cross-module call is not atomic with the caller's commit; domain events are dispatched after the commit.
- [ADR-0017](../../architecture/decisions/0017-independent-web-panel.md): the new optional `locale` request field is an additive change to the committed OpenAPI document.
- [backend.md](../../../.agents/rules/backend.md): options from environment variables, secrets in User Secrets locally and Key Vault in Azure; `TimeProvider`; expand/contract migrations (new columns nullable or with a default, no logic in migrations); no personal data in logs; background work idempotent and safe with several instances.
- [ADR-0011](../../architecture/decisions/0011-license-agpl.md): every new package must be on the allowlist (check MailKit and MimeKit before adding).
- AGENTS.md: no paid resource or cloud-proprietary runtime without an ADR and owner approval.

## Decisions

### Verification link and confirm page

- The email links to `GET /verify-email?token=<token>` on the API: a small server-rendered page with the generated theme CSS and a "Confirm" button. `GET` changes nothing and does not check the token, so mail scanners that prefetch links cannot consume it.
- The button posts a form (`POST /verify-email`, field `token`). The page then shows "Email verified" or "This link has expired or was already used. Sign up again to get a new link."
- No anti-forgery token on this form (agent's call, accepted by the owner). Anti-forgery protects actions that ride on ambient credentials such as a sign-in cookie; this form has none, and the token in the form is itself the secret. Anti-forgery would also need a persisted Data Protection key ring, which the API does not have yet ([ADR-0008](../../architecture/decisions/0008-identity-openiddict.md), E02-F05-S02). The endpoint disables the framework's antiforgery check explicitly, with this reason in a comment.
- The form `action` is a relative path; links in emails are built from `PublicBaseUrl`, never from the request.
- Both responses send `Content-Security-Policy: default-src 'none'; style-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, and `Cache-Control: no-store`. The page loads no third-party resources.
- Token: at least 128 bits from a cryptographic random generator, URL-safe encoded; only a SHA-256 hash is stored. Valid 24 hours, single use.

Rejected: verify on `GET` (scanners consume it, side effect on `GET`), a 6-digit code (story asks for a link, no place to type it yet).

### Server-rendered pages (owner decision, convention)

- Razor components rendered from minimal API endpoints through [`RazorComponentResult`](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.http.httpresults.razorcomponentresult): static server-side rendering only, no interactivity, no WebAssembly. Translations through `.resx` and `IStringLocalizer`. The generated theme CSS is shared with the panel.
- Identity pages (email confirmation now; sign-in, sign-out, and password reset in E02-F02-S01 and later) are rendered by the Identity module on the API, because they belong to the authorization server ([ADR-0008](../../architecture/decisions/0008-identity-openiddict.md), [ADR-0016](../../architecture/decisions/0016-web-panel-bff.md)), not to the panel. The panel and other clients never collect passwords. If Identity is extracted into its own service (ADR-0014), these pages move with it.
- Recorded in a new ADR-0023 and as a rule in `backend.md`.

### Registration and pending registrations

Every registration of an email that is not verified creates a pending registration: the password hash, the locale, and the token hash of the link sent for it. The account itself holds no password until verification.

| Email state | Effect | Email sent |
|---|---|---|
| New | Create an unverified account without password, plus a pending registration | Verification link |
| Unverified account | Add a pending registration; existing ones stay valid | Verification link for this registration |
| Verified account | Nothing changes; the password is hashed and discarded as today | "Someone tried to create an account with your email. If it was you, sign in instead." |

Confirming a link sets the account's password hash and locale from that link's pending registration, marks the email verified, rotates the security stamp, and deletes all pending registrations of the account.

Resend (owner decision): there is no separate resend endpoint. Resending means registering again with the same email and password; a client's "Resend email" button resubmits the registration. This always sends a link for a password the requester typed.

### Email sending

- The Notifications module owns email: templates, rendering, and SMTP. Identity triggers the email after its unit of work has committed (a domain event handled after the commit, ADR-0014 Events), through an interface in `GameOver.Notifications.Contracts`.
- The call puts the message on a bounded in-memory queue in the API process and returns at once; a hosted background worker sends it with a few retries. When the queue is full, the message is dropped and a warning is logged; the request never waits. On graceful shutdown the worker drains the queue within the host's shutdown timeout. A message still queued at a crash is lost (accepted by the owner; the parent registers again).
- The raw token exists only in memory between the handler and the SMTP send; nothing at rest holds it.
- SMTP client: MailKit (license to be confirmed against the allowlist). `System.Net.Mail.SmtpClient` is not used ([Microsoft: SmtpClient remarks](https://learn.microsoft.com/en-us/dotnet/api/system.net.mail.smtpclient#remarks)).
- Templates are embedded per kind and locale with a subject, a plain-text body, and an HTML body. Values are substituted in one pass (a value that contains a placeholder is not expanded again) and HTML-encoded in the HTML body. Only the link built from `PublicBaseUrl` goes into an `href`.
- Every template and page string is written in English first, run through the humanizer skill, then translated with the same plain tone. The owner or a native speaker spot-checks the translations; the story notes which ones were checked.

### Language

- Registration takes an optional `locale`. Without it, or when it is not supported, the language comes from `Accept-Language`; when nothing matches, `en-US`.
- `locale` and `Accept-Language` are matched against the fixed list of seven before any use (resource lookup, storage). The `Accept-Language` value is read only up to a fixed length cap. Partial tags map to the list: `en` to `en-US`, `pt` to `pt-BR`, `es` to `es-ES`, `zh`, `zh-CN`, `zh-SG`, `zh-Hans` to `zh-Hans`. Traditional Chinese (`zh-TW`, `zh-HK`, `zh-Hant`) falls back to `en-US` (agent's call).
- The locale is stored on the pending registration and copied to the account on verification. Verification emails use their registration's locale; the "account already exists" email uses the account's stored locale (`en-US` when it has none).
- The confirm page uses the `locale` query parameter, then the browser's `Accept-Language`, both with the same matching. The verification link carries its registration's locale (`/verify-email?token=<token>&locale=<locale>`), and the page's form posts to `/verify-email?locale=<page locale>`, so the confirm and result pages are in the language of the email even when the browser prefers another one. (Changed during testing: with `Accept-Language` alone, a Russian email opened an English page.) The locale is not secret.

### Rate limits

- Per account: at most 3 emails per rolling 10 minutes, counting every email this story sends to the account.
- Global: at most N emails per hour and M per day per environment (defaults 50 and 200, agent's call; E11-F02 tunes them to the chosen provider). Protects the provider quota and the sending domain's reputation against registrations of many new addresses before per-IP limiting exists.
- Over either limit, the registration still answers `202` and does the same hashing, but stores nothing (no account, no pending registration) and sends nothing. The global cap logs a warning without personal data.
- Counts come from a send log in the database. The per-account check and the insert run under a PostgreSQL advisory transaction lock keyed by the normalized email, so concurrent registrations on several instances cannot exceed 3 (a row lock cannot cover an email that has no account yet). The global cap may overshoot by a few under concurrency (accepted).
- Residual risk, accepted for M1 by the owner: a stranger who registers the owner's email every few minutes keeps the per-account limit exhausted, so the owner's own registrations are dropped. Planned fix (owner decision): E02-F02-S02 keys this limit by account and client IP, and must ship before any environment is open to external users.

### Concurrency of confirmation

- Confirmation takes the same advisory transaction lock as registration, keyed by the account's normalized email, and re-reads the pending registration under the lock. Two confirms of one token, two links of one account, and a registration racing a confirm are therefore serialized: the second confirm finds no pending registration and gets the "already used" result, and a registration after a confirm sees a verified account. (Changed during planning from `DELETE ... RETURNING` plus the concurrency stamp: one mechanism instead of two, and it also covers a registration racing a confirm, which could otherwise leave a pending password on a verified account.)
- The unit of work commits the explicit transaction that holds the lock, so the lock is released at commit, after all writes.

### Expiry and scheduled jobs

- Cleanup deletes an unverified account, with its pending registrations, when it is older than 7 days and has no unexpired pending registration. This is one condition inside the same `DELETE`, so a valid link always prevents deletion and a confirm racing with cleanup either verifies or finds nothing. It also deletes expired pending registrations and send-log entries older than one day.
- Scheduled work runs as a separate container job, not inside the API: the API image with a host command `cleanup`, like `migrate`. In Azure a Container Apps job on an hourly cron; elsewhere a Kubernetes CronJob or a compose service. Rejected: hosted service in the API (does not run when scaled to zero, repeats on every instance), Azure Functions (cloud-proprietary runtime), a distributed cache for locks (paid; PostgreSQL advisory locks cover locking for free when a job needs it).
- The deletes are by age and idempotent, so overlapping runs are harmless and no lock is needed. `ExecuteDelete` is allowed here (ADR-0014: infrastructure jobs).
- New ADR-0022 records that all scheduled work (this cleanup, later retention jobs of E13-F04) runs as host commands in container jobs, not in API processes. `deployment.md`, ADR-0018's job list, and `cost-model.md` get the `cleanup` job.

### Logging

- The host's base configuration sets the `Microsoft.AspNetCore.Hosting.Diagnostics` category to `Warning`, so request-start lines, which print the URL with its query string, never carry a token. The log assertion test proves it with a `GET /verify-email?token=` request.
- The email sender logs only the template kind, a message ID, and the SMTP status code. It never logs exception messages from MailKit, because SMTP replies often repeat the recipient address. MailKit's protocol logger stays off.
- `ToString()` of new commands, events, and messages that carry a token or an email prints neither.
- Unverified (hypothesis): Container Apps ingress might record full URLs. To be checked in dev after E01-F05 with one `GET`; if it does, the 24-hour token lifetime bounds the damage. Recorded in `security-and-privacy.md`.

## Deferred

- **Competing registrations (new story E02-F01-S04, depends on E02-F02-S01).** With several pending registrations, the owner can confirm a stranger's link and activate the stranger's password (recoverable through password reset, E02-F03). E02-F01-S04 makes such conflicts, and registrations dropped by the rate limit, verify only through a code from the email typed into the same browser tab where the registration was submitted, with a "Set your password" fallback page for the link. Until then the gap is an accepted M1 residual risk in `security-and-privacy.md` section 4. This story's acceptance criterion "Verification never activates a password the email owner did not set" is met for the single-registration case only.
- **JSON confirm endpoint (new story E02-F01-S05, depends on E09-F11 or the first client that needs it).** `POST /api/v1/email-verifications` with `{ token }`, same command as the page, following the same conflict handling as E02-F01-S04. The story first checks whether a client needs it at all.

## Design

### Endpoints

| Route | Auth | Result |
|---|---|---|
| `POST /api/v1/registrations` `{ email, password, locale? }` | anonymous | unchanged: `202` or `400`; unsupported `locale` is ignored, not rejected |
| `GET /verify-email?token=` | anonymous | HTML confirm page; no state change, no token check |
| `POST /verify-email` (form: token) | anonymous | HTML result page |

The pages are outside `/api/v1` and outside OpenAPI.

### Data (Identity schema, additive migration)

- `users`: new columns `locale` (nullable) and `created_at` (not null, default a fixed timestamp of the migration, set explicitly by the code for new rows). Unverified rows left from E02-F01-S01 still hold a password hash; they can never be confirmed (no pending registration) and expire 7 days after the migration.
- `pending_registrations`: id, user id, token hash (unique), password hash, locale, created at, expires at.
- Send log: one row per email sent, with the user ID and the time, indexed for the per-account and global counts.
- Product rules (expiry, single use, activation, limits) live in Domain or Application, not in Infrastructure adapters.

### Configuration

- `Identity__EmailVerification__PublicBaseUrl`: required; validated at startup: absolute, `https` outside Development, no query or fragment. The app does not start with a bad value (tested).
- Global caps per hour and per day, with the defaults above.
- `Notifications__Smtp__*`: host, port, security mode, user name, password (secret), sender address, sender name.
- Each non-secret setting goes into the matching `launchSettings.json` profiles and the settings table in [local-development.md](../../operations/local-development.md). The `cleanup` command gets its own profile.

## Verification

Unit tests:

- Pending registration rules: a link activates its own registration's password; it fails after 24 hours, after use, and after another link of the same account was confirmed.
- Registration handler: new email creates account plus pending registration and raises the verification email event; unverified account adds a pending registration; verified account raises the notice event and changes nothing; over either limit nothing is stored or raised and the password is still hashed.
- Locale resolution: explicit, `Accept-Language` with quality values, partial tags, Traditional Chinese, unsupported and hostile values (`../en-US`, overlong headers), fallback.
- Rate limit window boundaries with `FakeTimeProvider`.
- Template rendering for every kind and locale: subject and both bodies present, link HTML-encoded, a value containing a placeholder is not expanded, no placeholder left.
- Email queue: full queue drops and does not block; shutdown drains.

Integration tests (PostgreSQL in Testcontainers, `WebApplicationFactory`, SMTP replaced by a capturing fake at the Notifications boundary unless stated):

- Register, take the link from the captured email, confirm through the page: account verified with the registration's password and locale. Reuse and expiry (time moved): failure page.
- Two registrations: each link activates its own password; after one confirm the other link fails.
- Verified account: re-registration sends the notice and keeps the password.
- Resend by re-registering sends a new link for that password.
- Per-account limit: the fourth email within 10 minutes is not sent and the response is identical; concurrent registrations of one email never exceed the limit.
- Global cap: registrations of new emails beyond the cap store and send nothing.
- Concurrency: two concurrent confirms of one token give one success; two links of one account confirmed concurrently give one success.
- Confirm page: `GET` does not consume the token; `POST` without an anti-forgery token works; all security headers present.
- Startup fails with an invalid `PublicBaseUrl`.
- Cleanup command: deletes unverified accounts older than 7 days without valid links, expired pending registrations, and old send-log rows; keeps verified accounts, younger ones, and ones with a valid link; a second run deletes nothing.
- Log assertions: no email, token, or link in any record across all new flows, including the `GET` request log and an SMTP rejection whose reply contains the address.
- One test against a real SMTP server (Mailpit in Testcontainers) proves MailKit delivery of the multipart message.
- OpenAPI document regenerated (only the `locale` field changes).

E2E scenarios: new `docs/operations/test-scenarios/e2e/server/email-verification.md`; update `SRV-REG-01` and `SRV-REG-02` (observation through Mailpit; for an unverified account the second password is now stored as its own pending registration).

Gates: architecture tests, inspection gate, CSharpier, license check.

## Docs to update

- Backlog: story acceptance criteria (rate limit 3 per 10 minutes, global cap, resend by registering again, 7-day expiry, seven languages, the partly met pre-hijacking criterion), status, notes. E11-F02 and E02-F02-S01: seven languages. New stories E02-F01-S04 and E02-F01-S05. Notes on E02-F01-S03 (the new-email path now also writes a pending registration and a send-log row; the floor must cover them), E01-F05 (deploy the `cleanup` job), E02-F04 (linking an external login to an unverified account must mark it verified, so cleanup never deletes it), and the E02 rate limit note (account plus IP, release gate).
- New ADR-0022 (scheduled jobs) and ADR-0023 (identity pages on the API), the ADR index; ADR-0018 job list; `deployment.md`; `cost-model.md`.
- `security-and-privacy.md` section 4: pending registrations, token storage, link base URL, rate limits and global cap, both residual risks with their stories, ingress log check; data inventory: pending registrations and send log with retention.
- `overview.md`: Notifications owns email; scheduled jobs; identity pages.
- `local-development.md`: new settings, the `cleanup` command, reading mail in Mailpit.
- `backend.md`: scheduled work as host commands run by container jobs; identity pages rule.
- Bruno: the registration `locale` field.

## Calls made by the agent

- Pending registrations instead of a password on the account before verification, so the first (possibly a stranger's) registration has no special status.
- "Account already exists" notice counts toward the per-account limit.
- Over a limit: store nothing, so stored rows stay bounded.
- One failure message for unknown, expired, and used tokens.
- `es-ES`, `it-IT`, `fr-FR`, `ru-RU` region choices (the owner may switch Spanish to `es-419`); Traditional Chinese falls back to `en-US`.
- Global cap defaults 50 per hour and 200 per day.
- Hourly cron for `cleanup`; send-log rows kept one day.
- `created_at` default is a fixed migration timestamp, not a database function (no logic in migrations).
- Unsupported `locale` in the request is ignored rather than rejected with `400`.

## Left to the builder

- Names of the contract, commands, events, options classes, and tables.
- How the theme CSS reaches the API (ADR-0009 build targets).
- Retry count and backoff of the email worker; queue bound.

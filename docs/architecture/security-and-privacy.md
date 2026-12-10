# Security and Privacy

Status: Draft. Scope: MVP (backend, parent web panel, Windows client).

## 1. Assets

| Asset | Why it matters |
|---|---|
| Parent credentials and sessions | Full control over children's devices |
| Device credentials | A stolen credential lets an attacker impersonate a PC (fake usage, hide tampering) |
| Children's profiles and usage history | Personal data of minors |
| Policies and grants | Integrity: a child must not be able to change them |
| Signing keys (OAuth token signing, code signing, backup encryption) | Compromise breaks trust in the whole system |

## 2. Threat actors

1. **The child** (primary). Standard Windows user, physical access to the PC, time, motivation, internet tutorials. Not an administrator.
2. **External attacker.** Credential stuffing, API abuse, attempts to read other families' data.
3. **Curious or malicious co-member.** A parent in one family trying to access another family.
4. **Infrastructure compromise.** Leaked SSH key, vulnerable container image, stolen backup, leaked database client certificate or connection string, attack on the internet-reachable PostgreSQL port.

Out of scope for the MVP: a child with Windows administrator rights, booting another OS or a live USB, firmware or hardware attacks, nation-state attackers. The product states this openly in onboarding and recommends a firmware password and BitLocker.

## 3. Windows client: anti-tamper

Principle: the **service** is the authority. Everything the child can touch (the agent, the UI) is untrusted.

| Bypass attempt | Mitigation | MVP |
|---|---|---|
| Kill the agent (Task Manager) | Service relaunches it; while use is not allowed and the agent is gone, service logs off the session after a grace period | Yes |
| Stop or delete the service | Standard users cannot stop a LocalSystem service. Service recovery set to restart. Service DACL denies stop to non-admins | Yes |
| Change the system clock | Monotonic clock for accounting; server time from last sync for day boundaries; clock jumps reported as tamper events | Yes |
| Change the time zone | Family time zone from the server is used, device time zone is ignored | Yes |
| Edit local state or config | ACL: SYSTEM and Administrators only. HMAC over state. Server is the source of truth for policy and grants | Yes |
| Impersonate the service over IPC, or send fake commands to it | Named pipe ACL; the service checks the client executable path and signature; commands from the agent are limited to requests (it cannot grant time) | Yes |
| Brute force a local parent PIN | Slow hash, exponential backoff shared across all PINs of the family, lockout, tamper event after repeated failures | Yes |
| Spoof an update | Signed manifest (Ed25519, key never on the server), MSI hash check, signer checked against a trusted signer list shipped in the client, no downgrade | Yes |
| Disconnect the network | Offline enforcement of last known policy | Yes |
| Uninstall the client | Requires admin rights; uninstall reported to the server when possible; "device silent" alert after a configurable period | Yes |
| Safe Mode | Register the service for Safe Mode (`SafeBoot` registry key); report boots into Safe Mode | Yes |
| Create a new Windows account | Requires admin rights. New accounts are reported to the server and shown to parents as unmapped | Yes |
| Another admin account on the PC used by the child | Onboarding checks that mapped child accounts are standard users; the panel shows a persistent warning otherwise | Yes |
| Reverse engineering the client | Release builds obfuscated or Native AOT; no secrets embedded in binaries; server never trusts client claims beyond its own device scope | Partial |
| Kernel-level or driver-based protection | Not in MVP (requires Microsoft-signed driver, high risk of system instability) | No |

## 4. Authentication and authorization

- Parent accounts live in an external OpenID Connect provider, Zitadel ([ADR-0024](decisions/0024-external-identity-provider.md)). The Identity module keeps our parent ID and maps the provider's issuer and subject to it. Email verification is required before a family can be created: Zitadel Login V2 asks for the emailed code only with `EMAIL_VERIFICATION=true` on the login container (not documented, so an end-to-end scenario guards it), and the API checks `email_verified` as well.
- A valid parent access token does not create an account. `POST /api/v1/parents` creates the issuer and subject mapping explicitly and idempotently; `GET /api/v1/parents/me` returns our ID and the current email verification flag, or `404` before creation. Other parent endpoints require an account. No email, name, or verification flag from the provider is stored in the account.
- Brute force and enumeration with Zitadel (owner decisions of 2026-12-09, numbers from the spike in ADR-0024):
  - Zitadel's lockout stays off: it locks a user until an administrator unlocks it, so anyone who knows a parent's email could lock them out.
  - Zitadel delays failed checks: no delay for the first 9 failures, then growing up to 10 seconds ([tarpit](https://zitadel.com/docs/guides/manage/console/default-settings#response-delay-after-failed-attempts)).
  - The reverse proxy in front of Zitadel allows 1 request per 10 seconds per client IP on every password step (Login V2 password posts, Session API, Login V1). Login V1 paths are closed.
  - CPU limits on the Zitadel containers keep CPU for other services on the same host: under an attack from many IPs about 44 % of one vCPU stayed free in the spike, and every sign-in then took about 11 seconds.
  - Per-IP limits need the real client IP at the proxy. Checked once the public route exists (E02-F05-S07).
  - "Ignore unknown usernames" is on. Zitadel published three user enumeration advisories in 2025 and 2026 ([CVE-2025-31124](https://nvd.nist.gov/vuln/detail/CVE-2025-31124), [CVE-2025-57770](https://nvd.nist.gov/vuln/detail/CVE-2025-57770), [CVE-2026-23511](https://nvd.nist.gov/vuln/detail/CVE-2026-23511)), so the pinned version is upgraded promptly on advisories.
  - Registration with an existing email and the linking of external logins are checked as scenarios (E02-F02-S01, E02-F04).
- Password policy with Zitadel: the closest complexity policy (minimum length and character classes, [password complexity](https://zitadel.com/docs/guides/manage/console/default-settings#password-complexity)). The product policy below cannot be expressed there (letter and digit below 15 characters, at most 128, not the email, not a common password); the owner accepted the deviation on 2026-12-09. Zitadel is set to at least 8 characters with a digit, at every length (owner decision of 2026-12-10, E02-F05-S02): stricter than the product for long passphrases, looser because a letter is not required. Mitigations: proxy rate limit and tarpit, MFA required for public launch (E02-F08).
- Built-in provider (E02-F01-S01 and E02-F01-S02, switched off while an external provider is active, ADR-0024): the password policy, enumeration, and pre-hijacking rules in the next three items are implemented in the API and apply again when a built-in provider is used.
- Password policy of the built-in provider (one validator for every flow that sets a password): 8 to 128 Unicode characters (scalar values); below 15 at least one letter and one digit; not equal to the email; not on a list of 10,000 common passwords. Two owner decisions deviate from [NIST SP 800-63B-4](https://pages.nist.gov/800-63-4/sp800-63b.html#passwordver):
  - 8 characters are accepted without MFA (NIST allows 8 only when the password is part of MFA, and requires 15 for single-factor use).
  - Below 15 characters a letter and a digit are required (NIST rules out composition requirements).
  - Mitigations: the common-password list (now), account lockout (E02-F02-S01), a breached-password check (M2), MFA required for public launch (E02-F08).
- Account enumeration on registration (built-in provider):
  - New and existing emails get the same response (`202`, empty body), and a password is hashed on both paths.
  - A minimum response time for accepted registrations is configurable (0 to 5 s) and **disabled by default** until E02-F01-S03 measures the right value on Azure.
  - Residual risk until then: response time can reveal whether an account exists. Hashing on both paths narrows the gap but does not close it. No rate limiting exists today; E02-F02-S02 (M2) adds it to limit enumeration at scale.
  - Residual risk once a floor is set: a request whose work takes longer than the floor can still reveal whether the account exists.
- Account pre-hijacking (built-in provider): someone can register another person's email with a password they know ([Sudhodanan and Paverd, USENIX Security 2022](https://www.usenix.org/conference/usenixsecurity22/presentation/sudhodanan)). E02-F01-S02 narrows the gap with email verification ([design](../superpowers/specs/2026-12-07-email-verification-design.md), [ADR-0022](decisions/0022-scheduled-jobs-as-container-jobs.md), [ADR-0023](decisions/0023-identity-pages-on-api.md)):
  - Pending registrations: every registration of an unverified email stores its own pending registration (password hash, locale, token hash). The account holds no password until verification. A link activates only the password of the registration that sent it, so a later registration cannot replace the owner's password. A registration for a verified email changes nothing and sends an "account already exists" notice.
  - Token: at least 128 bits from a cryptographic random generator, URL-safe; only its SHA-256 hash is stored. Valid 24 hours, single use. The raw token exists only in memory between the handler and the SMTP send. Opening the link (`GET /verify-email`) changes nothing and does not check the token, so mail scanners cannot use it up; the Confirm button posts it. Reused, expired, and unknown tokens give one message.
  - Link base URL: links come from the `Identity__EmailVerification__PublicBaseUrl` setting (an origin only: scheme, host, and optional port, with no path, query, fragment, or user information; `https` outside Development and Testing), never from the `Host` header of the request.
  - Confirm page: Content-Security-Policy `default-src 'none'; style-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Cache-Control: no-store`. No anti-forgery token: the form has no ambient credential, and the token in it is the secret (ADR-0023).
  - Limits: at most 3 emails per account per rolling 10 minutes (defaults, `Identity__EmailVerification__PerAccountCap` and `...PerAccountWindow`; the check and the insert run under a PostgreSQL advisory lock keyed by the normalized email), and global caps per environment (defaults 50 per hour and 200 per day, `Identity__EmailVerification__GlobalHourlyCap` and `...GlobalDailyCap`). Over a limit the registration still answers `202`, does the same hashing, stores nothing, and sends nothing. The global cap logs a warning without personal data. The global cap may overshoot by a few under concurrency.
  - Unverified accounts are deleted 7 days after creation by the `cleanup` job, unless an unexpired pending registration or external login exists. The job skips an account that a registration or confirmation currently holds (same advisory lock, try-lock).
  - Logs: the email sender logs only the template kind, a message ID, and the SMTP status code; never an address, token, link, or MailKit exception message. The host sets the `Microsoft.AspNetCore.Hosting.Diagnostics` category to `Warning`, so request-start lines, which print the query string, never carry a token.
  - Residual risk 1, accepted for M1 (owner decision): with several pending registrations for one email, the owner can confirm a stranger's link and activate the stranger's password (recoverable through password reset, E02-F03). Closed by [E02-F01-S04](../backlog/epics/E02-identity.md): conflicting registrations verify only through a code typed into the browser tab where the registration was submitted.
  - Residual risk 2, accepted for M1 (owner decision): a stranger who registers the owner's email every few minutes keeps the per-account limit exhausted, so the owner's own registrations are dropped. Fix: E02-F02-S02 keys the limit by account and client IP. It is a release gate: it must ship before any environment is open to external users.
  - Ingress logging (hypothesis, not verified): Container Apps ingress might record full request URLs, which would put tokens into platform logs. Check in dev after E01-F05 with one `GET /verify-email?token=...` and a search of the logs; if URLs are recorded, the 24-hour token lifetime bounds the damage.
- External login: Google and Microsoft as identity providers inside the identity provider. Auto-linking to an existing account only when the provider reports a verified, matching email; with Zitadel this is a linking setting verified in E02-F04. Account recovery is mandatory: email reset, external provider, or the second Admin.
- Token issuance: the identity provider issues all tokens, for parents and devices; the API issues none ([ADR-0024](decisions/0024-external-identity-provider.md)). Access tokens live 15 minutes (Zitadel's default of 12 hours is changed). The API validates parent token issuer, audience, lifetime, asymmetric signature and `azp` against the configured parent client ID, falling back to `client_id` when `azp` is absent.
  - The parent email verification flag comes from the access token when present, otherwise from userinfo after checking its subject matches the token. The discovered userinfo endpoint must use HTTPS outside Development and Testing. A missing flag is false. Userinfo results are cached per token until its expiration plus the configured JWT clock skew; tokens and subjects are not logged.
  - The provider session adapter has no production callers. Zitadel's session search reads a projection that can lag, so an empty result does not guarantee every session was found; resolving this is a [blocking follow-up](../backlog/epics/E02-identity.md) before any caller ships.
  - Parents: refresh tokens rotate with a 14-day idle lifetime.
  - Web panel: backend for frontend ([ADR-0016](decisions/0016-web-panel-bff.md)). The panel host signs in as a confidential client with authorization code and PKCE against the identity provider and keeps all tokens in its encrypted HttpOnly, Secure, SameSite=Strict session cookie; no token is ever readable by browser scripts. API and hub calls go through the panel host, which adds the access token. CSRF protection: SameSite=Strict plus a required custom request header.
  - Windows devices: each PC is a machine identity at the identity provider. The service generates an RSA key pair on the PC; the private key never leaves it (DPAPI, machine scope), and only the public key is registered at pairing. The PC gets access tokens with the JWT profile grant ([RFC 7523](https://www.rfc-editor.org/rfc/rfc7523)), so no refresh token exists on the PC. Device tokens carry the family from metadata set once at pairing; the API checks it against its device registry. A device never holds a parent token.
  - Unpairing from the web panel deactivates the machine identity, so the provider refuses new tokens at once, and marks the device unpaired, so the API refuses tokens already issued.
  - Machine identities carry only our device ID and the family ID, never the device name a parent typed, which may contain a child's name.
- Pairing codes (issued by the API, shaped like the device authorization grant): 8 characters from an unambiguous alphabet, valid 10 minutes, single use. Code entry is rate limited per parent (10 attempts per 10 minutes) and starting a pairing per client IP. Before confirming, the panel shows what the PC reported, so a parent can notice a code from a foreign PC ([RFC 8628 section 5](https://www.rfc-editor.org/rfc/rfc8628#section-5): code brute force, remote phishing).
- MFA (TOTP) for parents: a feature of the identity provider; optional in the closed beta, required for public launch.
- Authorization: the caller is our parent ID (resolved from the parent token) or a device ID (from the device token). Every request is scoped to a family. Every query filters by the caller's family membership, enforced centrally (EF Core global query filters plus authorization handlers). A device can only read and write data of its own family and its own mapped accounts. Tests must cover cross-family access attempts for every endpoint.
- Admin roles: Owner and Admin. Both can manage children, devices, policies. Only the Owner can delete the family or remove the other admin.

## 5. Transport and edge

- TLS only (Container Apps ingress, free managed certificates), HSTS, secure headers (CSP for the web panel, no inline scripts).
- SignalR over WebSocket with the same access tokens (for the web panel, added by the panel host); hub methods re-check family scope.
- Request size limits and rate limiting (ASP.NET Core rate limiter) per IP and per account or device.

## 6. Infrastructure

- Hosting per [ADR-0018](decisions/0018-azure-container-apps-shared-vm-postgresql.md): Container Apps for `api` and `web`, PostgreSQL on the owner's VM `Vpn`. Game Over adds no login path to the VM. Changes on the VM and in its resource group `proxy_group` are done only by runbook; no pipeline has rights there or access to the VM.
- PostgreSQL is reachable over the internet (owner decision for the MVP) with these controls: the NSG allows its non-default port only from the service tag `AzureCloud.NorthEurope`; only `hostssl` connections with TLS 1.3 minimum; `scram-sha-256` password plus `clientcert=verify-full` with one client certificate per role whose common name matches the role name, signed by a private CA whose key is kept offline; clients verify the server with `SSL Mode=VerifyFull` and the CA certificate; the `postgres` superuser only over the local socket; each environment's roles can connect only to their own database (`gameover_dev`, `gameover_prod`); failed authentications are logged.
- Identity provider ([ADR-0024](decisions/0024-external-identity-provider.md)): where it runs for `dev` and `prod` is decided in E02-F05-S07; parents' browsers and the children's PCs must reach it. Self-hosted Zitadel holds the parent accounts, the device identities, and a masterkey that encrypts its secrets. The masterkey, the `web-panel` client secret, and the key of the API's service account for the provider's management API (least privilege: create and deactivate device identities, delete parent accounts) are secrets like the others below. On the owner's VM it would add a public HTTPS endpoint next to PostgreSQL; the official compose file runs Zitadel as root and gives Traefik the Docker socket, so a deployment hardens both first. The dev compose (E02-F05-S02) shows the hardened setup: Zitadel, Login V2, and Traefik run as non-root users, Traefik reads its routes from a file instead of the Docker socket, and the instance owner's token is in a volume that Login V2 does not mount.
- Containers run as non-root, read-only file systems where possible, images pinned by digest, image vulnerability scan in CI.
- Secrets (database connection strings, PostgreSQL client certificates and keys, token signing keys, the panel host's client secret, SMTP credentials, the backup encryption public key) live in one Key Vault per environment and reach the apps as environment variables or secret files through Container Apps secret references and the environment's managed identity; never committed. CI workflows have no Azure access; only the CD workflow deploys, through one OpenID Connect federated credential per environment that trusts only jobs in the matching GitHub environment, with owner approval for prod. Signing keys and certificates are rotated by procedure. On developer machines, local secrets live in .NET User Secrets in the user profile, never in the repository ([ADR-0019](decisions/0019-local-development-configuration.md)).
- Disks: Azure managed disks are encrypted at rest by default with server-side encryption ([docs](https://learn.microsoft.com/en-us/azure/virtual-machines/disk-encryption)).
- Backups: nightly `pg_dump` of prod, encrypted client-side before upload to Blob Storage, deleted after 14 days by a lifecycle rule and kept 7 more days by blob soft delete (protection against accidental or malicious deletion), so a backup is fully gone within 21 days; monthly restore test into a temporary database, never into the dev database.

## 7. Privacy

Children's data is the most sensitive part of the system. Target market is the EU (owner decision), so the [GDPR](https://gdpr-info.eu/) applies, including the rules on children's data ([Art. 8](https://gdpr-info.eu/art-8-gdpr/)). Russia is out of scope. Legal review is needed before public launch; this document is not legal advice.

Closed beta minimum (before the first external family):

- All personal data hosted in the EU (Azure North Europe, Ireland). Sub-processors (Azure, email provider, Google and Microsoft as login providers) listed in the privacy notice. Email provider must process data in the EU or under an adequate transfer mechanism.
- Short privacy notice and beta terms, accepted at sign-up. Parents confirm they are the legal guardian of the children they add.
- Data export and deletion available (rights of access and erasure).
- Records of processing kept in `docs/operations/` (owner maintains).

Principles:

- **Data minimization.** Child profile: display name and avatar only. Usage: time intervals per Windows account. No app names, window titles, URLs, screenshots, keystrokes, or location in the MVP.
- **Parents are the account holders.** Children have no accounts and no credentials.
- **Retention.** Usage intervals 90 days, then daily aggregates only; aggregates 1 year; audit log 1 year; tamper events 1 year. Values are defaults, configurable.
- **Identity provider data ([ADR-0024](decisions/0024-external-identity-provider.md)).** For devices, Zitadel stores a machine user with our device ID, the family ID, and the public key: no personal data. For parents, Zitadel stores the parent's email, first and last name (Login V2 requires both at registration, more than the product needs; E02-F05-S02 found no setting that turns this off in Login V2 v4.22.0, whose [registration form](https://github.com/zitadel/zitadel/blob/v4.22.0/apps/login/src/components/register-form.tsx#L122-L140) marks both fields required; parents may enter any value), password hash, sessions, and an event history of account changes. Deleting a user changes its state and keeps the event history for audit ([user deletion](https://zitadel.com/docs/guides/manage/user/self-deletion)); whether personal data in old events can be erased is open and must be settled before the first external family (E13-F03). A hosted provider would be a sub-processor listed in the privacy notice (E13-F01).
- **Email verification data (E02-F01-S02, built-in provider only).**
  - `pending_registrations` (password hash, locale, token hash): kept until the registration is confirmed or its link expires after 24 hours; the `cleanup` job removes expired rows hourly. Confirming a link deletes all pending registrations of the account.
  - `sent_emails` (send log: user ID, email kind, and time; no address, no content): kept 1 day by `cleanup`. It exists to count emails for the limits.
  - Unverified accounts: deleted 7 days after creation unless a valid link exists.
  - Recipient addresses of queued emails are held only in memory until sent; a message still queued at a crash is lost.
- **Deletion.** Deleting a family hard-deletes all its data; backups expire within the retention window (fully gone within 21 days, see section 6). Deleting a parent account removes membership and deletes the account at the identity provider; if the account is the only Owner, the family must be deleted or ownership transferred first.
- **Export.** Parents can export all family data as JSON.
- **No third-party tracking** in the web panel or the client. No analytics SDKs. Operational logs contain no personal data beyond pseudonymous IDs.
- **Transparency to the child.** The agent shows that the PC is managed and how much time is left. No hidden monitoring.
- Privacy policy and terms published before the first external user.

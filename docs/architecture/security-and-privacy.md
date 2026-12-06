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

- Parent accounts: ASP.NET Core Identity. Email verification required before a family can be created. Account lockout and rate limiting on login, registration, password reset.
- Password policy (one validator for every flow that sets a password): 8 to 128 Unicode characters (scalar values); below 15 at least one letter and one digit; not equal to the email; not on a list of 10,000 common passwords. Two owner decisions deviate from [NIST SP 800-63B-4](https://pages.nist.gov/800-63-4/sp800-63b.html#passwordver):
  - 8 characters are accepted without MFA (NIST allows 8 only when the password is part of MFA, and requires 15 for single-factor use).
  - Below 15 characters a letter and a digit are required (NIST rules out composition requirements).
  - Mitigations: the common-password list (now), account lockout (E02-F02-S01), a breached-password check (M2), MFA required for public launch (E02-F08).
- Account enumeration on registration:
  - New and existing emails get the same response (`202`, empty body), and a password is hashed on both paths.
  - A minimum response time for accepted registrations is configurable (0 to 5 s) and **disabled by default** until E02-F01-S03 measures the right value on Azure.
  - Residual risk until then: response time can reveal whether an account exists. Hashing on both paths narrows the gap but does not close it. No rate limiting exists today; E02-F02-S02 (M2) adds it to limit enumeration at scale.
  - Residual risk once a floor is set: a request whose work takes longer than the floor can still reveal whether the account exists.
- Account pre-hijacking: someone can register another person's email with a password they know, and the owner's later registration gets the same `202` while the owner's password is discarded. E02-F01-S02 (email verification) must make sure such a password is never activated ([Sudhodanan and Paverd, USENIX Security 2022](https://www.usenix.org/conference/usenixsecurity22/presentation/sudhodanan)).
- External login: Google and Microsoft through ASP.NET Core Identity external providers. Auto-linking to an existing account only when the provider reports a verified, matching email. Account recovery is mandatory: email reset, external provider, or the second Admin.
- Token issuance: OpenIddict inside the API. Short-lived access tokens, rotating refresh tokens with reuse detection.
  - Web panel: backend for frontend ([ADR-0016](decisions/0016-web-panel-bff.md)). The panel host signs in as a confidential client with authorization code and PKCE and keeps all tokens in its encrypted HttpOnly, Secure, SameSite=Strict session cookie; no token is ever readable by browser scripts. API and hub calls go through the panel host, which adds the access token. CSRF protection: SameSite=Strict plus a required custom request header.
  - Windows devices: device authorization grant at pairing, then a device-bound refresh token. Each device credential is individually revocable from the web panel ("unpair").
- MFA (TOTP) for parents: optional in the closed beta, required for public launch.
- Authorization: every request is scoped to a family. Every query filters by the caller's family membership, enforced centrally (EF Core global query filters plus authorization handlers). A device can only read and write data of its own family and its own mapped accounts. Tests must cover cross-family access attempts for every endpoint.
- Admin roles: Owner and Admin. Both can manage children, devices, policies. Only the Owner can delete the family or remove the other admin.

## 5. Transport and edge

- TLS only (Container Apps ingress, free managed certificates), HSTS, secure headers (CSP for the web panel, no inline scripts).
- SignalR over WebSocket with the same access tokens (for the web panel, added by the panel host); hub methods re-check family scope.
- Request size limits and rate limiting (ASP.NET Core rate limiter) per IP and per account or device.

## 6. Infrastructure

- Hosting per [ADR-0018](decisions/0018-azure-container-apps-shared-vm-postgresql.md): Container Apps for `api` and `web`, PostgreSQL on the owner's VM `Vpn`. Game Over adds no login path to the VM. Changes on the VM and in its resource group `proxy_group` are done only by runbook; no pipeline has rights there or access to the VM.
- PostgreSQL is reachable over the internet (owner decision for the MVP) with these controls: the NSG allows its non-default port only from the service tag `AzureCloud.NorthEurope`; only `hostssl` connections with TLS 1.3 minimum; `scram-sha-256` password plus `clientcert=verify-full` with one client certificate per role whose common name matches the role name, signed by a private CA whose key is kept offline; clients verify the server with `SSL Mode=VerifyFull` and the CA certificate; the `postgres` superuser only over the local socket; each environment's roles can connect only to their own database (`gameover_dev`, `gameover_prod`); failed authentications are logged.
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
- **Deletion.** Deleting a family hard-deletes all its data; backups expire within the retention window (fully gone within 21 days, see section 6). Deleting a parent account removes membership; if the account is the only Owner, the family must be deleted or ownership transferred first.
- **Export.** Parents can export all family data as JSON.
- **No third-party tracking** in the web panel or the client. No analytics SDKs. Operational logs contain no personal data beyond pseudonymous IDs.
- **Transparency to the child.** The agent shows that the PC is managed and how much time is left. No hidden monitoring.
- Privacy policy and terms published before the first external user.

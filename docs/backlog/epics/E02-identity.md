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

## Stories

### E02-F05-S01 OpenIddict flows spike
Milestone: M0 | Status: Done | Depends on: E01-F01-S02

Confirm before building on it that the current OpenIddict release supports everything ADR-0008 needs.

Acceptance criteria:
- A throwaway prototype in `spikes/openiddict/` demonstrates: authorization code with PKCE from a Blazor WASM client, device authorization grant (RFC 8628) from a console client, refresh token rotation, EF Core stores on PostgreSQL.
- Findings (version, license, gaps, memory impact) written into ADR-0008; ADR status set to Accepted or a replacement proposed to the owner.

Notes:
- OpenIddict 7.10.1 (Apache-2.0) supports all flows; ADR-0008 is Accepted and lists the findings, the gaps for E02-F01-S01, E02-F05-S02 to S04, and E04-F04, and a rough memory reading. Prototype and how to run it: [spikes/openiddict/README.md](../../../spikes/openiddict/README.md).
- The spike has its own `Directory.Packages.props` and is not in `GameOver.slnx`, so CI, the inspection gate, and the license check do not see it. Its package licenses were checked by hand with the CI's `nuget-license` command and allowlist.
- Verified by the spike's tests (PostgreSQL in Testcontainers) and by a manual run: the Blazor WASM client in headless Edge (sign-in, API call, renewal with the `refresh_token` grant after a 30-second access token expired, sign-out) and the console device client (pairing confirmed in the browser, rotation, replay) against the server in the product runtime image.
- The framework's Blazor library keeps the refresh token in `sessionStorage`, against [security-and-privacy](../../architecture/security-and-privacy.md) section 4. Owner decision: a backend for frontend in the panel's own host ([ADR-0016](../../architecture/decisions/0016-web-panel-bff.md)); `web-panel` becomes a confidential client (E02-F05-S02) and the panel host is E09-F11.

### E02-F01-S01 Register with email and password
Milestone: M1 | Status: Todo | Depends on: E01-F03-S02

Acceptance criteria:
- `POST` registration creates an unverified parent account (ASP.NET Core Identity, `identity` schema).
- Password rules: length 10 to 128, no composition rules, password must not equal the email.
- Duplicate email returns the same response as success (no account enumeration); tested.
- Email stored normalized; never written to logs (log assertion test).

Notes: breached-password check is a later story (M2).

### E02-F01-S02 Email verification
Milestone: M1 | Status: Todo | Depends on: E02-F01-S01

Acceptance criteria:
- After registration a verification email with a single-use link (valid 24 hours) is sent through an SMTP abstraction; in dev it appears in the mail catcher.
- Opening the link marks the email verified; reused or expired links are rejected (tests).
- Resend is possible, rate limited to 3 per hour per account.
- Unverified accounts cannot create a family (tested in E03-F01-S01).

### E02-F02-S01 Sign-in and sign-out pages
Milestone: M1 | Status: Todo | Depends on: E02-F05-S02, E10-F01-S01

Acceptance criteria:
- Server-rendered sign-in, sign-out, and registration pages on the API (used by the OAuth authorization endpoint), styled with generated theme CSS, English and Russian.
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

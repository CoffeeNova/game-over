# E09 Parent web panel

Goal: everything a parent does, from any device, phone first.

Architecture: [ADR-0007](../../architecture/decisions/0007-blazor-wasm-web-panel.md), [ADR-0016](../../architecture/decisions/0016-web-panel-bff.md), [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md) (sign-in through an external OIDC provider), [ADR-0032](../../architecture/decisions/0032-web-panel-structure.md) (folders and dependency rules of the panel).

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E09-F01 | Panel shell | Blazor WASM app, sign-in through the panel host, navigation, responsive layout, localization (English, Russian), CSP | MVP | Must | E09-F11, E10-F02 |
| E09-F02 | Dashboard | Per child: time left today, active device, live updates | MVP | Must | E09-F01, E11-F01 |
| E09-F03 | Policy editor | Device and shared limits, allowed windows, grants, lock now | MVP | Must | E05-F02 |
| E09-F04 | Usage reports | Per child per day for 7 and 30 days, per device breakdown | MVP | Must | E09-F01 |
| E09-F05 | Time request inbox | Live list of requests, approve or decline | MVP | Should | E05-F06 |
| E09-F06 | Devices screens | Pairing (enter code), account mapping, status, unpair, admin warning | MVP | Must | E04-F01 |
| E09-F07 | Family screens | Children, members, invitations, PINs, audit log | MVP | Must | E03-F01 |
| E09-F08 | Account settings | Profile, language, theme, external logins, sessions, export and deletion | MVP | Must | E02-F04 |
| E09-F09 | Alerts view | Tamper events and silent devices | MVP | Must | E08-F04 |
| E09-F10 | PWA and web push | Installable panel, web push notifications to parents | Post-MVP | Should | E09-F01 |
| E09-F11 | Panel host (BFF) | ASP.NET Core host in its own container: serves the SPA, signs parents in as a confidential OAuth client of the identity provider, keeps tokens in an encrypted HttpOnly cookie, forwards `/api` and `/hubs` to the API with YARP, CSRF protection ([ADR-0016](../../architecture/decisions/0016-web-panel-bff.md)) | MVP | Must | E02-F05 |

## Stories

### E09-F11-S01 Panel host with BFF sign-in
Milestone: M1 | Status: Done | Depends on: E02-F05-S02, E02-F05-S06

Acceptance criteria:
- A `GameOver.Web.Host` project serves the Blazor WASM panel and offers `/auth/login`, `/auth/logout`, and `/auth/user` (the signed-in parent's first name, never tokens).
- Sign-in uses the `OpenIdConnect` handler against the identity provider (Zitadel in the dev compose, [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)) as the confidential `web-panel` client with code + PKCE (`S256`); provider-specific values (authority, the scope that puts the API audience into the access token) come only from configuration. Tokens are saved in the encrypted authentication cookie (HttpOnly, Secure, SameSite=Strict, host-only). No server-side session store.
- `/api/*` and `/hubs/*` (including WebSocket) are forwarded to the API with YARP and carry the access token as a bearer header; requests without a session get 401, never a redirect.
- The access token is refreshed before expiry and the rotated refresh token is written back into the cookie; concurrent requests do not revoke the session (test with parallel requests).
- Requests to `/auth/*`, `/api/*`, and `/hubs/*` without the CSRF header are rejected (test). Exceptions: `GET /auth/login` has no check, and `POST /auth/logout` and WebSocket connections are checked by `Origin` ([ADR-0016](../../architecture/decisions/0016-web-panel-bff.md), HTTP contract).
- Integration tests cover sign-in, forwarding, refresh, sign-out (end session at the provider and cookie deleted), and the CSRF check; the cookie size after sign-in is recorded in the notes.

- Architecture tests classify the host as a web project and fail when the panel or the host references a server project or `GameOver.Shared.Policy` ([ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md) Enforcement); the panel's existing `GameOver.Shared.Policy` reference is removed.
- Solution filter `web.slnf` (panel, host, their tests, and the shared projects they reference) builds on Linux ([ADR-0017](../../architecture/decisions/0017-independent-web-panel.md)).

Notes: YARP is MIT; check the license job.
- Request the scopes `openid profile email offline_access` plus the project audience scope: without `offline_access` there is no refresh token, and without `profile` the API cannot copy the parent's login (E02-F01-S08, [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)).
- Sign-out through `/auth/logout` must end the provider session; check the next authorization as in `SRV-SIG-06`.
- Verified manually on 2026-12-24 with the published host, the API, and Zitadel v4.22.0 from the dev compose, in headless Microsoft Edge 159: `/` and `/family/children` load the panel (the second shows its "Not found" page until the screen exists), and [`WEB-SIG-01` to `WEB-SIG-04`](../../operations/test-scenarios/e2e/web/sign-in.md) behave as described. For `WEB-SIG-03`, two rounds of 20 parallel requests after the renewal time all answered `200` and the cookie was rewritten.
- The session cookie takes 3439 bytes (name and value, one cookie, no extra chunks) after the sign-in and after a renewal.
- Zitadel v4.22.0 answers `invalid_request` with status 400 for a refresh token that was already used; the host treats it like `invalid_grant`.

### E09-F11-S02 Panel host container
Milestone: M1 | Status: Todo | Depends on: E09-F11-S01, E01-F04-S05

Acceptance criteria:
- `deploy/docker/web.Dockerfile` builds a non-root image for `linux/amd64` and `linux/arm64` from pinned base images; the images workflow builds, scans, and (on `main`) pushes it like the API image.
- Dev compose runs `web` next to `api`; the panel works end to end through it.
- The Data Protection key ring survives container restarts and deploys; where it is stored and how it is protected is recorded in ADR-0016.
- Behind the ingress, the host sends the API the parent's address, not the ingress's: it accepts `X-Forwarded-For` only from configured trusted networks, like the API host's `Proxy` setting.
- [Local development](../../operations/server-development.md) documents the frontend loop: API from dev compose, panel host with hot reload against it, no backend build needed.

### E09-F01-S01 Panel shell and sign-in
Milestone: M1 | Status: Todo | Depends on: E09-F11-S01, E10-F01-S01

Acceptance criteria:
- Blazor WebAssembly app served by the panel host; sign-in and sign-out through its `/auth` endpoints; no token in browser storage or JavaScript-readable memory; API calls send the CSRF header.
- Responsive layout usable at 360 px width; navigation: Family, Devices, Rules.
- All strings from resource files (English, Russian); language follows the browser.
- CSP without `unsafe-inline` for scripts.
- Footer shows a "Source code" link to the repository at the deployed commit SHA (AGPL section 13); the API exposes the commit SHA at `/api/v1/version`.
- `.razor` coverage of the inspection gate is checked (a planted violation in a component is reported) and the result is recorded in [ADR-0015](../../architecture/decisions/0015-code-inspection.md) (moved from E01-F04-S06).
- The panel has the folders of [ADR-0032](../../architecture/decisions/0032-web-panel-structure.md); `Pages/` and `Layout/` are gone.
- `401` and `503` are handled as in ADR-0032: only `Session` starts a sign-in, and a test shows that `503` starts none.
- Component tests with bUnit cover the shell and the messages for a failed sign-in and an incomplete sign-out.
- Architecture tests check the folder dependencies of the panel (ADR-0032) and of the host ([ADR-0016](../../architecture/decisions/0016-web-panel-bff.md), Host structure). A planted violation is reported for each, including a component used in the markup of another feature. ADR-0014 (Enforcement) and ADR-0016 are updated.

Notes (from E09-F11-S01, contract in [ADR-0016](../../architecture/decisions/0016-web-panel-bff.md)):
- Show a message for `/?signIn=failed` and for `/?signOut=incomplete` (the parent may still be signed in at the provider). On `503` show an error and do not start a sign-in.
- Sign-out is a plain HTML form post to `/auth/logout`, not a script call.
- Call `POST /api/v1/parents` after a sign-in; the host does not.
- The CSP needs the provider's origin in `form-action`, because the sign-out form is redirected there. Do not use `Referrer-Policy: no-referrer`: it would turn the `Origin` of the form post into `null`, and the host would refuse the sign-out. Verify both.
- The host already sends `Content-Security-Policy: frame-ancestors 'none'`. Extend that header with the panel's policy instead of adding a second one.
- The .NET SignalR client in the browser cannot set headers on a WebSocket; the host checks `Origin` there. Its negotiate request needs the CSRF header.

### E09-F07-S01 Family setup screens
Milestone: M1 | Status: Todo | Depends on: E09-F01-S01, E03-F02-S01

Acceptance criteria:
- A parent without a family is guided to create one (name, time zone preselected from the browser).
- Children list with add, rename, avatar choice, remove (with confirmation).

### E09-F06-S01 Add a device
Milestone: M1 | Status: Todo | Depends on: E09-F01-S01, E04-F01-S02

Acceptance criteria:
- "Add PC" page: short install instructions, user code entry (accepts lowercase and spaces), device name; success shows the new device.
- The verification URL shown on the PC opens this page directly with the code prefilled.
- Before confirming, the page asks the parent to check that the PC is in front of them and that it shows the same code, also when the code came prefilled. It warns not to confirm a code that someone else sent ([RFC 8628, section 5.4](https://www.rfc-editor.org/rfc/rfc8628#section-5.4)).

Notes (from E04-F01-S02):
- Preview is its own step: after the code is entered, call `POST /api/v1/devices/pairings/preview` and show the start time, OS version, and client version before asking for the name. Only the start time is reliable; the PC chooses the other two. Show them as unverified.
- Never retry a confirmation automatically: each `503` uses one of 3 attempts, so a short provider outage would use them all. Show `remainingAttempts` and let the parent retry by hand; at 0 the PC shows a new code.
- Apply the device name rules (no control, format, or separator characters) in the form before sending.
- The API has no per-network limit for preview and confirm because it sees the panel host's address. Once the panel host forwards the client address through a trusted proxy, bring the per-network limit back (see E01-F05).

### E09-F06-S02 Device list and account mapping
Milestone: M1 | Status: Todo | Depends on: E09-F06-S01, E04-F02-S01

Acceptance criteria:
- Device list with name and last sync time; device page lists Windows accounts with a child selector or "Not managed".
- Accounts with admin rights show an "admin" badge (full warning flow is M2).

Notes: use `GET /api/v1/families/{familyId}/devices`, `GET /api/v1/devices/{deviceId}/accounts`, and `PUT /api/v1/devices/{deviceId}/accounts/{accountId}` (E04-F02-S01). `childId: null` unmaps, and the property is required. Show a placeholder when `displayName` is `null`.

### E09-F03-S01 Daily limit editor
Milestone: M1 | Status: Todo | Depends on: E09-F07-S01, E05-F02-S01, E05-F02-S02

Acceptance criteria:
- Per child: a limit per weekday (hours and minutes, or unlimited), "same every day" shortcut, save with validation messages.
- Shows today's usage and time left as returned by the child status endpoint; the panel computes nothing itself ([ADR-0017](../../architecture/decisions/0017-independent-web-panel.md)).

Notes: `PUT /api/v1/children/{id}/policy` needs the `ETag` of the last read in `If-Match` (E05-F02-S01). On `412`, load the policy again and tell the parent that the data changed.

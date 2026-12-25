# Sign-in through the panel host (web)

A parent signs in at the identity provider through the panel host and uses the API without the browser's scripts seeing a token ([ADR-0016](../../../../architecture/decisions/0016-web-panel-bff.md)). Source story: [E09-F11-S01](../../../../backlog/epics/E09-web-panel.md). Format: [catalog README](../README.md). Setup: the dev compose, the bootstrap, the API, and the panel host ([local development](../../../server-development.md#run-the-panel-host)).

The panel has no sign-in or sign-out button until E09-F01-S01. Until then open the addresses below directly, and send requests from the browser's developer console on a page of the panel, for example `await fetch('/auth/user', { headers: { 'X-CSRF': '1' } })`.

Each scenario uses a verified parent with the first name `E2E`. Wait at least 10 seconds between two password steps from the same machine: the proxy in front of the provider allows one per 10 seconds per client IP.

### WEB-SIG-01 Sign in and call the API through the host

Status: Planned: E15-F03-S01
Source: E09-F11-S01

Preconditions:
- The browser has no session at the panel or the provider.

Steps:
- When the browser requests `GET /auth/user` with the header `X-CSRF: 1`
- Then the answer is `401`
- When the browser opens `/auth/login?returnUrl=%2Ffamily%2Fchildren` and the parent signs in with email and password
- Then the browser is at `/family/children` of the panel
- And `GET /auth/user` with the header answers `200` with exactly `{"name":"E2E"}`
- And `POST /api/v1/parents` with the header answers with a success status
- And `document.cookie`, the local storage, and the session storage hold no token

Observation: the browser's address, the answers, and the browser's cookie list: every cookie whose name starts with `__Host-Http-gameover` is HttpOnly, Secure, and SameSite=Strict, and expires in 14 days.

### WEB-SIG-02 The session survives a browser restart

Status: Planned: E15-F03-S01
Source: E09-F11-S01

Preconditions:
- The parent is signed in (`WEB-SIG-01`).

Steps:
- When the browser is closed completely and started again with the same profile
- And it opens the panel
- Then `GET /auth/user` with the header answers `200` without a new sign-in

Observation: the answer.

### WEB-SIG-03 Parallel requests around a renewal keep the session

Status: Planned: E15-F03-S01
Source: E09-F11-S01

Preconditions:
- The parent signed in more than 10 minutes ago, so the access token (15 minutes) has less than 5 minutes left, and sent no request in the last 5 minutes.

Steps:
- When the browser sends 20 requests at the same time, half to `/auth/user` and half to `/api/v1/parents`
- Then every answer has a success status
- When the browser sends the same 20 requests again
- Then every answer has a success status
- And the session cookie has a new value and expires in 14 days

Observation: the answers and the browser's cookie list. The panel host's log shows one request to the provider's token endpoint for the renewal.

### WEB-SIG-04 After sign-out the next sign-in asks for the password

Status: Planned: E15-F03-S01
Source: E09-F11-S01

Preconditions:
- The parent is signed in (`WEB-SIG-01`).
- The browser was not restarted after the sign-in: the provider keeps its account list in a cookie that ends with the browser session, and without it the username page appears instead of the list.

Steps:
- When a page of the panel submits an empty form with the method `post` to `/auth/logout`
- Then the browser ends at `/` of the panel
- And it has no cookie whose name starts with `__Host-Http-gameover`
- And `GET /auth/user` with the header answers `401`
- When the browser opens `/auth/login`
- Then the provider shows its account list instead of returning to the panel
- And choosing the account opens the password page, as in `SRV-SIG-06`

Observation: the browser's address, cookie list, and the provider's pages.

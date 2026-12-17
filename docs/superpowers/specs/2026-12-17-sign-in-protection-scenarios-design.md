# Sign-in protection scenarios design

Story: E02-F02-S03
Communication: branch `comm/e02-f02-s03`, file `communication.md`, script `.agents/scripts/story-comm.sh`

## Intent

Sign-in, registration, password reset, and sign-out are pages of the parent identity provider, Zitadel Login V2 ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)). The product relies on their protections (no enumeration on sign-in, email verification, no lockout, recovery from a squatted email, real sign-out) but builds none of them, so they can only be proven by driving the real pages. This story automates the scenarios `SRV-SIG-01` to `06` on the e2e infrastructure of E02-F02-S01 and records the gaps the runs show as residual risks.

## Goals

- `SRV-SIG-01` to `06` automated in `GameOver.IdentityProvider.E2ETests` against the dev compose.
- Every gap found is in [security and privacy](../../architecture/security-and-privacy.md) section 4 as a residual risk, and the tests pin the observed behavior so a Zitadel upgrade that changes it fails a test.
- The shared helpers grow to cover password reset, repeated authorizations, sign-out, and server-side redirects.

## Non-goals

- No production code, no API, OpenAPI, or Bruno change. No Zitadel or proxy configuration change.
- No fix for the reset-page 429 found below (owner decision 1): it goes to E02-F03 as a note.
- Sign-out through the panel host (`/bff/logout`) is E09-F11-S01.
- No CI run (E15-F02).

## Anti-goals

- Tests that bypass Login V2 (Session API, management API) for behavior a parent sees on the pages.
- A test that pins a bug as expected behavior (the reset-page 429).
- Asserting translated texts. Compare two pages with each other, or assert paths, `data-testid` presence, redirects, mail counts, and token claims.
- Flaky failures from the proxy rate limit hitting the tests themselves.

## Observed behavior (spike on 2026-12-17)

A throwaway Playwright script (outside the repository) ran the flows against the dev compose: Zitadel v4.22.0, Login V2, Traefik proxy, Mailpit, bootstrap applied. These are observations, not documented guarantees.

| Scenario | Observation |
|---|---|
| SIG-01 | Wrong password for a verified account and any password for an unknown email: both password posts answered `200`, both end on path `/ui/v2/login/password` with the same error text (`Failed to authenticate.` in English) and the same visible `data-testid` set (`password-text-input`, `reset-button`, `error`, `submit-button`). The unknown email reaches the password page ("Ignore unknown usernames"). |
| SIG-02 | Registration with an existing email: after the password step the page stays on `/ui/v2/login/register/password` and shows `Could not create user`; that text is **not** in an element with `data-testid="error"` (selector to find). No second user exists (checked once in Zitadel's `projections.users14`; the test must not read the database). No email is sent to the address. A fresh email goes to `/ui/v2/login/verify` instead, so registration reveals that an account exists. Source: [register.ts](https://github.com/zitadel/zitadel/blob/v4.22.0/apps/login/src/lib/actions/register.ts#L91-L104) maps any `addHumanUser` failure to this message; Login V2 sets the username to the email ([zitadel.ts](https://github.com/zitadel/zitadel/blob/v4.22.0/apps/login/src/lib/server/zitadel.ts#L466-L478)). |
| SIG-03 | An account registered without entering the code, signed in from a fresh context with the correct password, lands on `/ui/v2/login/verify`; no redirect with `code`. |
| SIG-05 | The stranger's registration sends a `Verify email` message to the owner's address. On the password page, `reset-button` posts to `/ui/v2/login/password` (a password step for the proxy) and opens `/ui/v2/login/password/set` with `code-text-input` (empty), `password-set-text-input`, `password-set-confirm-text-input`, `submit-button`. A `Reset password` email arrives for the unverified account; its text holds the 6-character code as `code=<code>` in the link, which `Mailpit.ExtractCode` reads. Submitting the form sends two posts to `/ui/v2/login/password/set` about 2 s apart: the first sets the password (`200`, then a `Password of user has changed` email), the second signs in with it and gets `429` from the proxy, so the page shows `Could not verify password`. A later sign-in with the new password from a fresh context lands on `/verify`, a new `Verify email` message arrives, and its code completes the sign-in. Userinfo then has `email_verified` = `true` and `given_name` = `Squatter`. The stranger's password then gets the wrong-password result. Reset does not verify the email by itself ([user_human_password.go](https://github.com/zitadel/zitadel/blob/v4.22.0/internal/command/user_human_password.go#L253)). |
| SIG-06 | A second authorization in the same context redirects with `code` without any page. The end-session endpoint with `id_token_hint` and the registered post-logout URI redirects straight to `http://localhost:5090/signout-callback-oidc`. A third authorization shows `/ui/v2/login/accounts` (account list, no `data-testid`, the login name is visible text); choosing the account opens `/ui/v2/login/password`; no redirect with `code` before a password. |

Infrastructure findings:

- When Zitadel answers an authorization with a server-side redirect to `http://localhost:5090/...` (existing session, end session), `IBrowserContext.RouteAsync` did not intercept it in the spike: the navigation failed with `net::ERR_CONNECTION_REFUSED` and `GotoAsync` threw. Redirects done by Login V2 in the browser (after a password or code) were intercepted. Why the route misses them is not established (hypothesis: Playwright does not route requests that are part of an HTTP redirect chain; to confirm, check Playwright's routing docs or a minimal repro). A `Request` event on the context saw the URL in both cases.
- Every post to a Login V2 path containing `password` counts against the proxy limit of 1 per 10 s per IP, including the reset request (`reset-button`) and both posts of the set-password form.

## Owner decisions (2026-12-17)

1. **Reset-page 429 (option A).** The set-password form's second post gets `429`, so a parent sees an error although the password changed. This story does not pin that: SIG-05 sets the password, then signs in again from a fresh context. The issue is recorded as a note on E02-F03 (password reset) to adjust the proxy rule for `/password/set`. Rejected: changing the proxy rule here (changes brute-force protection outside the story's scope); asserting the `429` (would pin a bug).
2. **Registration reveals an existing account (option A).** Accepted as a residual risk in security-and-privacy section 4. SIG-02 pins the observed behavior (error on the registration password page, no code page, no email, no second account, the owner's password still works). Mitigations to name: the proxy limit (registration is a password step) and prompt Zitadel upgrades on advisories. No extra backlog story.
3. **Live check before the spec.** The owner chose to run SIG-02 and SIG-05 on the dev compose during design, so the developer does not stop mid-implementation for the branches the backlog notes left open. The "no reset email" branch of SIG-05 did not happen and is removed from the scenario.
4. Earlier decisions (E02-F02-S03 backlog notes) still hold: sign-out is checked at the provider level; registration with an existing email and pre-hijacking are characterized as observed; the squatter's first name in the login copy is a residual risk resolved by E02-F01-S09; the API's family refusal for an unverified email is covered by `UnverifiedParentFamilyEndpointsTests.PostFamilies_ReturnsForbidden_WhenEmailIsUnverified`.

## Acceptance criteria and tests

| Criterion (E02-F02-S03) | Test |
|---|---|
| A wrong password and an unknown email get the same response | `SRV_SIG_01`: for a verified parent with a wrong password and for a fresh unknown email, the page state after the password post is equal: path without query, error text, visible `data-testid` set; both posts not `429`; no redirect in either context |
| Registration with an existing email does not reveal the account, or the difference is recorded | `SRV_SIG_02`: registering a verified parent's email again stays on the registration password page with a visible error and no code input, Mailpit count for the address unchanged after the attempt, no redirect; then the owner's original password completes a sign-in (redirect with `code`). The difference to a fresh email (code page) is shown by `SRV-IDP-01` and recorded as a residual risk (decision 2) |
| An unverified email cannot finish sign-in | `SRV_SIG_03`: register without entering the code; in a fresh context, sign in with the correct password: the code input is shown and no redirect follows within the wait |
| The API refuses family creation for an unverified email | Existing `UnverifiedParentFamilyEndpointsTests.PostFamilies_ReturnsForbidden_WhenEmailIsUnverified`; no new test |
| Password attempts beyond 1 per 10 s from one IP get 429 | Existing `SRV_IDP_02_SubmitPassword_ReturnsTooManyRequests_WhenSecondAttemptIsWithinTenSeconds`; no new test |
| No lockout | `SRV_SIG_04`: 10 paced wrong passwords, each post not `429` and showing the error, then the correct password redirects with `code` |
| Pre-hijacking run and recorded | `SRV_SIG_05`: stranger registers the email with first name `Squatter` and `Stranger9pass` and stops at the code page; owner (fresh context) requests a reset and gets a reset email; sets `Maple7tree` with the emailed code (the result page of the form is not asserted, decision 1); in a fresh context the owner signs in with `Maple7tree`, is asked for a code, a new verification email arrives, its code completes the sign-in; userinfo `email_verified` is true and `given_name` is `Squatter` (pinned residual risk); in a fresh context `Stranger9pass` gets the wrong-password page and no redirect |
| Sign-out ends the provider session | `SRV_SIG_06`: sign in and exchange the code (keep `id_token`); a second authorization in the same context redirects with `code` and no password step (control); following the end-session URL redirects to the post-logout URI; a third authorization does not redirect, shows the account list, and choosing the account shows the password input |

Test names follow the E02-F02-S01 convention: scenario ID, then `Method_Outcome_WhenCondition` with the user action as method (for example `SRV_SIG_01_SubmitPassword_ShowsSamePage_WhenPasswordIsWrongOrEmailIsUnknown`). Exact names are the developer's.

A run of the whole suite against the dev compose is recorded in the story notes (date, Zitadel version, run time). Expected extra time: about 4 to 5 minutes, most of it SIG-04 and the pacing.

## Approach

All code is in `src/tests/e2e/GameOver.IdentityProvider.E2ETests/`. Extend the existing helpers; do not write parallel copies.

### Redirect capture

- `RedirectCapture` also records requests to `http://localhost:5090/` seen through the context's `Request` event, so server-side redirects count. Each URL is recorded once whichever path sees it.
- It holds several redirects per context: waiting for an authorization code takes the redirect whose `state` matches the request (other redirects stay queued); waiting for the post-logout redirect takes the first redirect to `E2ESettings.PostLogoutRedirectUri`. A check "no redirect for this state within a wait" replaces the single `HasRedirect` flag where a test needs it; keep `HasRedirect` if existing tests still use it.
- `ReadCode` and its unit tests stay; add unit tests for the new matching logic where it is pure.

### Login V2

- `Open` (and any navigation that can end at the capture host) tolerates the navigation failing because the final URL is `http://localhost:5090/...`; any other navigation error still fails.
- New actions: request a password reset from the password page (a paced password step); set a new password on the set-password page with a code (paced; returns after the form's second post has answered or a timeout, does not assert the page result); choose an account on the account list by its login name (text, no `data-testid` there); a page state snapshot (path without query, error text or none, visible `data-testid` values) for SIG-01; registration with a chosen first name; registration that expects a refusal (returns when the error is visible, without waiting for the code page). The registration error selector is the developer's (not `data-testid="error"` in v4.22.0; prefer a role or a stable attribute over text).
- Every post to a Login V2 path containing `password` goes through `PasswordPacer`: sign-in password, registration password, reset request, set-password submit. After the set-password submit, record the pacer step after the second post's response (or after the timeout when it never comes), so the next password step waits a full interval from it.

### Mail

- `Mailpit` gets a wait for a message beyond a known count for an address (the owner's address already holds the stranger's verification email when the reset email is awaited, and later a third verification email). Use `ExtractCode` for both verification and reset emails (observed format `code=<6 characters>` in the link).

### Accounts

- `Accounts.CreateVerifiedParent` keeps its contract; add what SIG-05 and SIG-03 need (an unverified registration with a chosen first name and password) either there or in `LoginV2`, without duplicating the register flow.

### Tests

- New classes under `Scenarios/` deriving from `IdentityProviderTest`, grouped by journey (developer's choice of grouping). Fresh email per test (`NewEmail()`), fresh browser contexts where the scenario says "fresh context".

## Documentation changes

- `docs/operations/test-scenarios/e2e/server/sign-in-protection.md`: `SRV-SIG-01` to `06` status `Automated: <test name>`; SIG-02 steps and observation per the table above (refusal on the registration password page, no email, no second account; the hypothesis sentence removed); SIG-05 steps per the table (reset with the emailed code, fresh sign-in asks for a code, `given_name` stays `Squatter`, stranger's password refused; the "no reset email" branch removed); SIG-06 third authorization shows the account list, then the password page.
- `docs/architecture/security-and-privacy.md` section 4, the enumeration bullet list: replace "checked as scenarios (E02-F02-S03, E02-F04)" with the results and these residual risks: registration reveals that an email has an account (decision 2, with mitigations); a stranger who registers a parent's email first sends the parent a verification email and chooses the first name, which survives the owner's reset and reaches the login copy until E02-F01-S09; the owner recovers through password reset, which ends the stranger's password and requires the emailed code at the next sign-in. Keep "E02-F04" for external login linking.
- `docs/architecture/decisions/0024-external-identity-provider.md` Consequences: the "checked as scenarios (E02-F02-S03)" line points to the results in security-and-privacy section 4.
- `docs/backlog/epics/E02-identity.md`: E02-F02-S03 status `Done`, notes with the owner decisions above and the run result; a "Notes on E02-F03" paragraph near the other feature notes: the set-password form's second post gets `429` from the proxy, so a parent sees `Could not verify password` after a successful reset; adjust the proxy rule for `/password/set` (owner decision of 2026-12-17).
- `.agents/rules/tests.md`: update the E2E entries for `RedirectCapture`, `LoginV2`, `Mailpit`, `Accounts`.
- `docs/operations/local-development.md` "Run the identity provider e2e tests": the new run time; and in "Use", that the reset request and the set-password form are password steps for the proxy.

## Approvals and open items

- No new dependency, ADR, rule change, hosting cost, or kind of child data.
- Residual risk of registration enumeration: accepted (decision 2).
- Open: nothing.

## Left to the developer

- Selectors not listed above (registration error, account list entry), preferring roles and stable attributes over text.
- Grouping of test classes and exact test names.
- How `RedirectCapture` deduplicates URLs seen by both the route and the request event.
- Wait durations, within what the pacer and Zitadel's delay need.

# Identity provider e2e test infrastructure design

Story: E02-F02-S01

## Intent

Sign-in, sign-out, registration, and password reset are pages of the parent identity provider, Zitadel Login V2 ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)). The product builds none of them, so the protections the product relies on can only be proven by driving those pages against the real provider. This story builds the infrastructure for such browser tests against the dev compose and proves it with the three scenarios that already exist (`SRV-IDP-01` to `03`). The remaining protection checks become a new story, E02-F02-S03, which writes its tests on this infrastructure.

The owner's priority (2026-12-16): the infrastructure is the main deliverable; scenarios and tests are added later, at least a few tests now.

## Goals

- A new e2e test project with reusable helpers for Login V2, OIDC, Mailpit, and the proxy rate limit.
- `SRV-IDP-01` to `SRV-IDP-03` automated on it.
- Scenarios `SRV-SIG-01` to `06` written into the catalog with status `Planned: E02-F02-S03`, and story E02-F02-S03 added to the backlog with the owner's decisions, so nothing decided here is lost when this spec is removed.

## Non-goals

- No production code, no API change, no OpenAPI or Bruno change.
- No CI run of the new tests (E15-F02 adds Zitadel to its stack and runs them).
- No change to Zitadel's configuration or the bootstrap. If a test finds the ADR-0024 baseline not applied, stop and ask the owner.
- The `SRV-SIG` tests and the residual risk entries in security-and-privacy section 4: E02-F02-S03.

## Anti-goals

- Tests that bypass Login V2 (for example calling Zitadel's Session API directly) for behavior a parent sees on the pages.
- A suite that fails `dotnet test --solution linux.slnf` on a machine without the dev compose.
- Flaky failures caused by the proxy rate limit hitting the tests themselves.

## Owner decisions (2026-12-16)

1. **Browser tests with Playwright (approach A).** Alternatives: B, HTTP only against OIDC and the Zitadel Session API (rejected: bypasses Login V2 and the login container's `EMAIL_VERIFICATION` switch, so the checks would test the wrong layer); C, manual runs only (rejected: contradicts the story). Playwright for .NET is approved as a new test dependency (MIT, runs the Apache-2.0 driver; both on the [ADR-0011](../../architecture/decisions/0011-license-agpl.md) allowlist; already planned for E15-F03).
2. **Scope split.** This story: infrastructure plus `SRV-IDP-01` to `03`. New story E02-F02-S03 "Sign-in protection scenarios" (M1, Todo, depends on E02-F02-S01) takes the story's original criteria: same response for a wrong password and an unknown email, registration with an existing email, an unverified account cannot finish a later sign-in, no lockout, pre-hijacking, sign-out. E02-F02-S01 is renamed "Identity provider e2e test infrastructure" and its criteria are rewritten.
3. Decisions for E02-F02-S03, recorded in its backlog notes by this story:
   - **Sign-out at the provider level.** The test follows the provider's end-session endpoint with `id_token_hint` and checks that the next authorization asks for the password again, after a control step showing that without sign-out the session skips the password. Sign-out through the panel host (`/bff/logout`) is E09-F11-S01's (note added there).
   - **Characterization where Zitadel falls short.** For registration with an existing email and the pre-hijacking run, the test asserts the observed behavior, so a Zitadel upgrade that changes it fails the test; the gap is written as a residual risk in security-and-privacy section 4. Exception: if registration with an existing email creates a second account, stop and ask the owner (that is a pre-hijacking path).
   - **Login copy from a squatter's name is a residual risk.** A stranger who registers the parent's email chooses the first name; after the owner's password reset the account may still have it, and the login copy of E02-F01-S08 (`given_name`) takes it, so family members would see a name the attacker chose. Recorded as a residual risk; E02-F01-S09 resolves it (note added there: a login received before the parent's first choice is not trusted).
   - **No reset email for a squatted account.** Untested whether "forgot password" sends a reset email for an account a stranger registered and never verified. If none arrives, the test pins that outcome (no email, the stranger's password still works) and the developer asks the owner through the questions file whether to accept "email squatted until an administrator deletes the account" as a risk or to add a protection story.
   - The API's refusal to create a family for an unverified email is already covered by `UnverifiedParentFamilyEndpointsTests.PostFamilies_ReturnsForbidden_WhenEmailIsUnverified` (`GameOver.Host.IntegrationTests`, E03-F01-S01); no e2e test.

## Approach

### Project

- `src/tests/e2e/GameOver.IdentityProvider.E2ETests/GameOver.IdentityProvider.E2ETests.csproj`. Inherits `src/tests/Directory.Build.props` (NUnit, Shouldly, MTP runner). Adds `Microsoft.Playwright` and the configuration packages it needs (`Microsoft.Extensions.Configuration.UserSecrets`, `Microsoft.Extensions.Configuration.EnvironmentVariables`), versions in `src/Directory.Packages.props`. No reference to any product project: the tests see only what a browser and an HTTP client see (catalog observation rule).
- Added to `GameOver.slnx` (folder `/tests/e2e/`), `linux.slnf`, and `server.slnf`, so it builds on Linux and in CI. CI runs tests by module glob (`tests/unit/*`, `tests/integration/*`), so it is built but not run there.
- Test names start with the scenario ID and follow `Method_Outcome_WhenCondition`, where the method is the user action: `SRV_IDP_01_SignIn_AsksForEmailedCode_WhenAccountIsNew`. Architect's call.

### Running

- Against a running dev compose with the bootstrap applied ([local development](../../operations/local-development.md#identity-provider)).
- Settings, environment variables first, then User Secrets ID `gameover-web-host`: `E2E__IdentityProvider__Authority` (default `http://localhost:8080`), `E2E__Mailpit__BaseUrl` (default `http://localhost:8025`); client ID, client secret, and project ID from `Oidc:ClientId`, `Oidc:ClientSecret`, `Oidc:Audience` (written by the bootstrap). Redirect URI `http://localhost:5090/signin-oidc` and post-logout URI `http://localhost:5090/signout-callback-oidc` (registered by the bootstrap).
- A `[OneTimeSetUp]` probes discovery (`/.well-known/openid-configuration`) and Mailpit with a short timeout. If either is unreachable or the client settings are missing, every test ends `Inconclusive` with a message naming what is missing and pointing to local development. Only then, when the stack is reachable, it installs Chromium (`Microsoft.Playwright.Program.Main(["install", "chromium"])`), so a plain `dotnet test --solution linux.slnf` never downloads a browser.
- Each test gets a fresh browser context. Nothing listens on `localhost:5090`: the test routes `http://localhost:5090/**` in Playwright, records the URL, and fulfills with an empty `200`, so the authorization `code` or a post-logout redirect is captured without a panel host.
- Tests run sequentially (assembly-level `[NonParallelizable]`). A run-wide password pacer waits until at least 11 seconds have passed since the last password step before the next one (proxy: 1 per 10 seconds per client IP). Password steps: submitting a password on sign-in, registering with a password, setting a new password after reset.
- Each test uses a fresh email `e2e-<guid>@example.com` and the password `Maple7tree` (as in the existing scenarios).

### Shared helpers (reusable; listed in `.agents/rules/tests.md`)

- `E2ESettings`: reads the settings above; reports what is missing.
- `StackProbe`: the reachability check and the `Inconclusive` message.
- `LoginV2`: page actions on Login V2 by its `data-testid` attributes where present (`email-text-input`, `firstname-text-input`, `lastname-text-input`, `submit-button` in v4.22.0 `register-form.tsx`): open an authorization, enter the login name, enter a password, register with a password, enter a code, read the visible error text, and the capture of the redirect with `code`. "Forgot password" and "set a new password" are E02-F02-S03's, added there.
- `OidcClient`: builds authorization URLs (PKCE `S256`, `state`, `nonce`, scopes `openid profile email urn:zitadel:iam:org:project:id:<project ID>:aud`), exchanges a captured `code` at the token endpoint (client secret by HTTP Basic plus the PKCE verifier), calls userinfo, builds the end-session URL. Endpoints come from discovery.
- `Mailpit`: finds the newest message to an address through the Mailpit HTTP API (`/api/v1/search?query=to:"<address>"`, `/api/v1/message/{ID}`), waits with a bounded poll, extracts the code from the plain-text part with a regex.
- `PasswordPacer`: the run-wide wait described above.
- `Accounts`: creates a verified parent account through the pages (register, read the code from Mailpit, enter it) for tests that need one.

## Acceptance criteria and tests

| Criterion (rewritten E02-F02-S01) | Test |
|---|---|
| The suite ends `Inconclusive` with a clear message when the dev compose is not running, and never downloads a browser then | Run `dotnet test --project tests/e2e/GameOver.IdentityProvider.E2ETests/...` with the stack stopped: all tests `Inconclusive`, exit code not a failure, no Chromium download (manual check, recorded in the story notes) |
| Registration requires the emailed code before the client gets a `code` (guards `EMAIL_VERIFICATION=true`) | `SRV_IDP_01_...`: registration with a password leads to the code page, not to the redirect; Mailpit holds one message with a code; a wrong code is refused and the code page stays; the right code redirects to the redirect URI with `code`; the code exchange at the token endpoint returns an access token (proves `OidcClient`) |
| A second password attempt within 10 seconds from one IP gets 429 | `SRV_IDP_02_...`: verified account (`Accounts`); a wrong password gives Login V2's wrong-password result; a second submit within 10 seconds gets `429` on the password post (Playwright response event); after the pacer wait the correct password continues the sign-in. The test bypasses the pacer once on purpose |
| Login V1 is closed | `SRV_IDP_03_...`: `GET /ui/login/login` answers `403` (HTTP client, no browser) |
| Scenarios of E02-F02-S03 are in the catalog | `docs/operations/test-scenarios/e2e/server/sign-in-protection.md` with `SRV-SIG-01` to `06`, status `Planned: E02-F02-S03` |

Runs of the three tests against the dev compose are recorded in the story notes (date, Zitadel version, run time).

## The SRV-SIG scenarios to write (content for the catalog)

- `SRV-SIG-01` Wrong password and unknown email get the same page: for a verified account with a wrong password and for an unknown email, the page path after the password step (query values excluded), the visible error text, and the visible inputs and buttons are equal; the unknown email reaches the password page ("Ignore unknown usernames").
- `SRV-SIG-02` Registration with an existing email: pin what Login V2 shows (hypothesis from v4.22.0 `apps/login/src/lib/actions/register.ts`: `addHumanUser` fails and the form shows its "could not create user" error, while a new email leads to the code page, so registration reveals the account); the owner's password still signs in. A second account means stop and ask the owner.
- `SRV-SIG-03` An unverified account cannot finish a later sign-in: register, do not enter the code, start a new authorization in a fresh context, enter the login name and correct password: the code page appears again and no redirect with `code` follows.
- `SRV-SIG-04` No lockout: 10 wrong passwords, paced (about two minutes with Zitadel's delay after the ninth failure), then the correct password continues the sign-in.
- `SRV-SIG-05` Pre-hijacking: a stranger registers the owner's email with first name `Squatter` and password `Stranger9pass` and stops at the code page. The owner uses "forgot password". If a reset email arrives: the owner sets `Maple7tree`; the stranger's password now gets the wrong-password result; the owner completes sign-in (entering the emailed code if asked; record whether reset verifies the email); the owner's userinfo `given_name` is recorded (expected `Squatter`). If no reset email arrives: pin that, check the stranger's password still works, and ask the owner (decision above).
- `SRV-SIG-06` Sign-out ends the provider session: sign in and keep the `id_token`; a second authorization in the same context redirects with `code` without the password (control); follow the end-session endpoint with `id_token_hint` and the registered post-logout URI; a third authorization shows a Login V2 page and no redirect with `code` until a password is entered.

## Documentation changes

- `docs/operations/test-scenarios/e2e/server/identity-provider.md`: `SRV-IDP-01` to `03` status `Automated: <test name>`.
- `docs/operations/test-scenarios/e2e/server/sign-in-protection.md`: new, as above.
- `docs/backlog/epics/E02-identity.md`: E02-F02-S01 renamed, criteria rewritten (table above), notes (decisions 1 and 2, run results), status `Done` when finished; new story E02-F02-S03 with the original criteria and the decisions of item 3; `docs/backlog/README.md` server order gets E02-F02-S03 after E02-F02-S01; E02-F02 feature row unchanged. Note on E02-F01-S09 (decision on the squatter's name).
- `docs/backlog/epics/E09-web-panel.md`: note on E09-F11-S01: sign-out through `/bff/logout` must end the provider session, checked like `SRV-SIG-06`.
- `docs/backlog/epics/E15-e2e-scenarios.md`: note on E15-F02-S01: `GameOver.IdentityProvider.E2ETests` exists, needs Zitadel with the bootstrap in the e2e stack and a Chromium install in CI, and is not run by CI yet.
- `docs/architecture/security-and-privacy.md` section 4 and [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md) Consequences: the references to "checked as scenarios (E02-F02-S01)" point to E02-F02-S03.
- `docs/operations/local-development.md`: how to run the suite (stack up, bootstrap applied, the command from `src/`, run time, `E2E__*` settings table).
- `docs/architecture/decisions/0011-license-agpl.md`: Microsoft.Playwright with the license verified by the CI `nuget-license` command.
- `.agents/rules/tests.md`: the new helpers.
- `AGENTS.md` Commands: the e2e test command.

## Approvals and open items

- New dependency `Microsoft.Playwright`: approved (decision 1). `Microsoft.Extensions.Configuration.EnvironmentVariables` and `Microsoft.Extensions.Configuration.UserSecrets`: approved by the owner on 2026-12-16 (questions file Q1). Licenses verified during implementation.
- Only missing settings, an unreachable discovery endpoint, and an unreachable Mailpit make tests `Inconclusive`; any later setup failure fails the run (questions file Q3).
- New kind of child data: none. Hosting cost: none (local only). No new ADR; ADR-0011 and ADR-0024 get small updates.
- Open: nothing for this story. Developer questions go to `docs/superpowers/notes/e02-f02-s01-questions.md`.

## Left to the builder

- Exact Login V2 selectors in v4.22.0 (prefer `data-testid`, then roles and labels; never assert translated texts other than comparing two pages with each other).
- The code extraction regex from Zitadel's email templates.
- How the 429 is observed (a Playwright response event on the password post is the expected way).

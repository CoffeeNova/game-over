# Identity provider e2e test infrastructure Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

Story: E02-F02-S01

**Goal:** A browser e2e test project against the dev compose's Zitadel, with reusable helpers, proven by automating `SRV-IDP-01` to `SRV-IDP-03`.

**Architecture:** A new test project `src/tests/e2e/GameOver.IdentityProvider.E2ETests` drives Zitadel Login V2 in headless Chromium through Playwright for .NET, reads codes from Mailpit's HTTP API, and talks OIDC to the provider. An NUnit `[SetUpFixture]` probes the stack once; without it, scenario tests end `Inconclusive`. A run-wide pacer keeps password steps 11 seconds apart because the proxy allows 1 per 10 seconds per IP.

**Tech Stack:** .NET 11, C# 15, NUnit 5 (MTP runner), Shouldly, Microsoft.Playwright, Microsoft.Extensions.Configuration (environment variables, User Secrets), Microsoft.Extensions.TimeProvider.Testing.

**Spec:** `docs/superpowers/specs/2026-12-16-idp-e2e-infrastructure-design.md`

## Global Constraints

- Read `.agents/rules/csharp.md`, `.agents/rules/csharp-style.md`, `.agents/rules/tests.md`, and `src/.editorconfig` before writing C#. Methods about 10 lines, at most 15; no `Async` suffix; `CancellationToken cancellationToken` last on every async method and passed where accepted; `string.Empty`; `record` for data; no XML docs on internal members; test names `Method_Outcome_WhenCondition`, scenario tests prefixed with the scenario ID (`SRV_IDP_01_...`); `// Arrange`, `// Act`, `// Assert`.
- No reference to any product project. Observe only what a browser and an HTTP client see.
- Settings: environment variables first, then User Secrets ID `gameover-web-host`. Configuration keys (environment variables use `__` for `:`, for example `E2E__IdentityProvider__Authority`): `E2E:IdentityProvider:Authority` (default `http://localhost:8080`), `E2E:Mailpit:BaseUrl` (default `http://localhost:8025`), `Oidc:ClientId`, `Oidc:ClientSecret`, `Oidc:Audience` (project ID).
- Redirect URI `http://localhost:5090/signin-oidc`; post-logout URI `http://localhost:5090/signout-callback-oidc`. Scopes `openid profile email urn:zitadel:iam:org:project:id:<project ID>:aud`. PKCE `S256` only. Client secret by HTTP Basic.
- Password pacing: at least 11 seconds between two password steps of the whole run. Tests run sequentially.
- Test data: fresh email `e2e-<guid N format>@example.com` per test; password `Maple7tree`; first name `E2E`, last name `Parent`.
- Chromium is installed only when the stack is reachable. A run without the stack never downloads a browser and never fails.
- Do not change Zitadel config, the bootstrap, or compose files. If the ADR-0024 baseline looks unapplied, stop and write a question to `docs/superpowers/notes/e02-f02-s01-questions.md`.
- Docs: English, no em-dashes, no hard-wrapped Markdown paragraphs. Nothing outside `docs/superpowers/` may link to or mention the spec or this plan.
- Do not commit unless the owner asks or you work in a dedicated worktree.

## Review Focus

- Stack down or half up (Zitadel up, Mailpit down; User Secrets missing): every scenario test is `Inconclusive` with a message naming the missing piece, and helper unit tests still run. Pinned in Task 5.
- Two password steps from different tests within 10 seconds: the pacer must hold across test classes, not per instance. Pinned in Task 2 (shared instance) and Task 5 (one instance on the setup fixture).
- Mailpit holds an older message for another test's address, or the email arrives late: the helper searches by exact recipient and polls with a bound. Pinned in Task 4.
- The redirect to `localhost:5090` carries `error=...` instead of `code`: the capture must surface it as a failure with the error text, not as a missing code. Pinned in Task 5.
- A plain `dotnet test --solution linux.slnf` on a machine without the stack: exit code success, no browser download. Pinned in Task 8.

---

### Task 1: Project, packages, and settings

**Files:**
- Create: `src/tests/e2e/GameOver.IdentityProvider.E2ETests/GameOver.IdentityProvider.E2ETests.csproj`
- Create: `src/tests/e2e/GameOver.IdentityProvider.E2ETests/Settings/E2ESettings.cs`
- Test: `src/tests/e2e/GameOver.IdentityProvider.E2ETests/Settings/E2ESettingsTests.cs`
- Modify: `src/Directory.Packages.props` (Tests item group), `src/GameOver.slnx` (new folder `/tests/e2e/`), `src/linux.slnf`, `src/server.slnf`

**Interfaces:**
- Produces: `internal sealed record E2ESettings(Uri Authority, Uri MailpitBaseUrl, string ClientId, string ClientSecret, string ProjectId)`; `static IReadOnlyList<string> E2ESettings.FindMissingKeys(IConfiguration configuration)` (required keys without a value, in the order `Oidc:ClientId`, `Oidc:ClientSecret`, `Oidc:Audience`); `static E2ESettings E2ESettings.Read(IConfiguration configuration)` (throws `InvalidOperationException` naming the missing keys when any is missing; callers check `FindMissingKeys` first; questions file Q2); `static IConfiguration E2ESettings.LoadConfiguration()` (environment variables over User Secrets ID `gameover-web-host`). Constants for the redirect URIs and scopes live on `E2ESettings` (`RedirectUri`, `PostLogoutRedirectUri`).

- [ ] **Step 1: Create the project.** `Sdk="Microsoft.NET.Sdk"`, package references `Microsoft.Playwright`, `Microsoft.Extensions.Configuration.EnvironmentVariables`, `Microsoft.Extensions.Configuration.UserSecrets`, `Microsoft.Extensions.TimeProvider.Testing`. Add `PackageVersion` entries: the latest stable `Microsoft.Playwright` from nuget.org, and the 11.0.x Microsoft.Extensions.Configuration packages matching the other 11.0.x entries. Add the project to `GameOver.slnx`, `linux.slnf`, `server.slnf` in sorted position.
- [ ] **Step 2: Write failing tests** in `E2ESettingsTests` with an in-memory configuration:
  - `Read_ReturnsDefaults_WhenOnlyClientSettingsAreSet`: `Authority` is `http://localhost:8080/`, `MailpitBaseUrl` is `http://localhost:8025/`.
  - `FindMissingKeys_ReturnsClientSecret_WhenClientSecretIsMissing`: result is `["Oidc:ClientSecret"]`.
  - `FindMissingKeys_ReturnsAllClientKeys_WhenNothingIsSet`: result is `["Oidc:ClientId", "Oidc:ClientSecret", "Oidc:Audience"]`.
  - `FindMissingKeys_ReturnsEmpty_WhenClientSettingsAreSet`.
  - `Read_Throws_WhenClientIdIsMissing`: `InvalidOperationException` whose message contains `Oidc:ClientId`.
  - `Read_UsesOverrides_WhenAuthorityAndMailpitAreSet`.
- [ ] **Step 3: Run and see them fail.** From `src/`: `dotnet test --project tests/e2e/GameOver.IdentityProvider.E2ETests/GameOver.IdentityProvider.E2ETests.csproj`. Expected: compile errors for `E2ESettings`.
- [ ] **Step 4: Implement `E2ESettings`.**
- [ ] **Step 5: Run the tests.** Expected: all pass.
- [ ] **Step 6: Check licenses** with the CI `nuget-license` command ([local development](../../operations/local-development.md#check-dependency-licenses)). Expected: no package outside `build/license-allowlist.json`. Record the Playwright version and license for Task 8.

### Task 2: Password pacer

**Files:**
- Create: `src/tests/e2e/GameOver.IdentityProvider.E2ETests/Login/PasswordPacer.cs`
- Test: `src/tests/e2e/GameOver.IdentityProvider.E2ETests/Login/PasswordPacerTests.cs`

**Interfaces:**
- Produces: `internal sealed class PasswordPacer(TimeProvider)`, using an explicit constructor and a `private readonly Lock`; `static readonly TimeSpan Interval = 11 s`; `Task WaitTurn(CancellationToken cancellationToken)` waits until `Interval` has passed since the last recorded step, then records now; `void Record()` records now without waiting (for the deliberate burst in `SRV-IDP-02`).

- [ ] **Step 1: Write failing tests** with `FakeTimeProvider`:
  - `WaitTurn_CompletesImmediately_WhenNoStepWasRecorded`.
  - `WaitTurn_WaitsForRemainingInterval_WhenLastStepWasRecently`: record, advance 4 s, `WaitTurn` is not completed; advance 7 s, it completes.
  - `WaitTurn_CompletesImmediately_WhenIntervalHasPassed`.
  - `Record_PostponesNextTurn_WhenCalledAfterWaitTurn`.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement** with `Task.Delay(remaining, timeProvider, cancellationToken)`.
- [ ] **Step 4: Run the tests.** Expected: pass.

### Task 3: OIDC client

**Files:**
- Create: `src/tests/e2e/GameOver.IdentityProvider.E2ETests/Oidc/OidcClient.cs`, `Oidc/AuthorizationRequest.cs`, `Oidc/TokenResponse.cs`
- Test: `src/tests/e2e/GameOver.IdentityProvider.E2ETests/Oidc/OidcClientTests.cs`

**Interfaces:**
- Consumes: `E2ESettings` (Task 1).
- Produces:
  - `internal sealed record AuthorizationRequest(Uri Url, string State, string CodeVerifier)`
  - `internal sealed record TokenResponse(string AccessToken, string IdToken)`
  - `internal sealed class OidcClient`: `static Task<OidcClient> Discover(HttpClient http, E2ESettings settings, CancellationToken cancellationToken)` reads `/.well-known/openid-configuration` (authorization, token, userinfo, end-session endpoints); `AuthorizationRequest CreateAuthorization()`; `Task<TokenResponse> ExchangeCode(string code, AuthorizationRequest request, CancellationToken cancellationToken)`; `Task<JsonElement> GetUserInfo(string accessToken, CancellationToken cancellationToken)`; `Uri CreateEndSession(string idToken)` (with `id_token_hint` and `post_logout_redirect_uri`). A constructor taking the endpoints, so unit tests build it without discovery.

- [ ] **Step 1: Write failing tests** (no network):
  - `CreateAuthorization_ReturnsUrlWithPkceS256_WhenCalled`: query has `response_type=code`, `client_id`, `redirect_uri=http://localhost:5090/signin-oidc`, `code_challenge_method=S256`, `code_challenge` equal to base64url(SHA-256(`CodeVerifier`)) without padding, `state` equal to `State`, a `nonce`, and `scope` equal to `openid profile email urn:zitadel:iam:org:project:id:<project ID>:aud`.
  - `CreateAuthorization_ReturnsNewStateAndVerifier_WhenCalledTwice`.
  - `CreateEndSession_ReturnsUrlWithHintAndPostLogoutUri_WhenIdTokenIsGiven`.
  - `ExchangeCode_SendsBasicAuthAndVerifier_WhenCodeIsGiven`: using `StubHandler`-style local handler in the test project (the existing one lives in `GameOver.BuildingBlocks.UnitTests`; this project references no product or other test project, so write a minimal private handler in the test file).
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement `OidcClient`.** Random values from `RandomNumberGenerator`, 32 bytes, base64url.
- [ ] **Step 4: Run the tests.** Expected: pass.

### Task 4: Mailpit client

**Files:**
- Create: `src/tests/e2e/GameOver.IdentityProvider.E2ETests/Mail/Mailpit.cs`, `Mail/MailMessage.cs`
- Test: `src/tests/e2e/GameOver.IdentityProvider.E2ETests/Mail/MailpitTests.cs`

**Interfaces:**
- Produces: `internal sealed record MailMessage(string Id, string Text)`; `internal sealed class Mailpit(HttpClient http, Uri baseUrl)` with explicit constructor; `Task<int> Count(string address, CancellationToken cancellationToken)`; `Task<MailMessage> WaitForMessage(string address, CancellationToken cancellationToken)` polls `GET /api/v1/search?query=to:"<address>"` every second for at most 30 seconds, takes the newest, reads `GET /api/v1/message/{ID}` (`Text` field); fails with the address in the message on timeout; `static string ExtractCode(string text)`.

- [ ] **Step 1: Capture one real verification email.** With the dev compose running, register by hand at `http://localhost:8080/ui/v2/login`, copy the plain-text part from Mailpit. Keep only the code line pattern for the test (no real address).
- [ ] **Step 2: Write failing tests:**
  - `ExtractCode_ReturnsCode_WhenTextIsZitadelVerificationEmail` with the captured pattern.
  - `ExtractCode_Throws_WhenTextHasNoCode`.
  - `WaitForMessage_ReturnsNewestMessageToAddress_WhenSearchFindsTwo` (stub handler; asserts the search query is exactly `to:"<address>"`).
  - `WaitForMessage_Throws_WhenNoMessageArrivesInTime` (stub handler returning an empty list; pass a cancellation or a short configurable bound through an internal constructor overload).
- [ ] **Step 3: Run and see them fail.**
- [ ] **Step 4: Implement `Mailpit`.** Verify the search and message response shapes against the running Mailpit before relying on them.
- [ ] **Step 5: Run the tests.** Expected: pass.

### Task 5: Stack setup, redirect capture, and SRV-IDP-03

**Files:**
- Create: `src/tests/e2e/GameOver.IdentityProvider.E2ETests/Scenarios/E2EStack.cs` (`[SetUpFixture]` for namespace `...Scenarios`)
- Create: `Scenarios/IdentityProviderTest.cs` (abstract base for scenario fixtures)
- Create: `Login/RedirectCapture.cs`
- Create: `Scenarios/StackProbe.cs`
- Create: `Scenarios/LoginV1Tests.cs`
- Create: `Properties/AssemblyInfo.cs` or an attribute in `E2EStack.cs`: assembly-level `[NonParallelizable]`

**Interfaces:**
- Consumes: Tasks 1 to 4.
- Produces:
  - `internal static class StackProbe`: `Task<string?> FindUnavailableReason(IConfiguration configuration, HttpClient http, CancellationToken cancellationToken)` calls `E2ESettings.FindMissingKeys` first, then probes with the settings from `E2ESettings.Read`; returns `null` when the stack is usable, otherwise a message naming the missing settings keys, the unreachable discovery URL, or the unreachable Mailpit URL, and pointing to `docs/operations/local-development.md`. Probes discovery and Mailpit `GET /api/v1/info` with a 3-second timeout each.
  - `E2EStack` statics set in `[OneTimeSetUp]`: `string? UnavailableReason`, `E2ESettings Settings`, `PasswordPacer Pacer` (one instance for the run, `TimeProvider.System`), `HttpClient Http`, `OidcClient Oidc`, `Mailpit Mail`, `IBrowser Browser`. Order: read settings; `StackProbe.FindUnavailableReason`; only if it returns `null`, run `Microsoft.Playwright.Program.Main(["install", "chromium"])`, create Playwright and a headless Chromium. Only the probe's result sets `UnavailableReason`. Any failure after a successful probe (discovery parsing in `OidcClient.Discover`, Chromium install with a non-zero exit code, browser start) is not caught: it fails `[OneTimeSetUp]` and so the run (questions file Q3). `[OneTimeTearDown]` disposes.
  - `IdentityProviderTest`: `[SetUp]` calls `Assert.Inconclusive(E2EStack.UnavailableReason)` when set; otherwise creates a fresh `IBrowserContext` and `IPage`, and a `RedirectCapture` on the context; `[TearDown]` closes the context. Protected members: `Page`, `Redirects`, `NewEmail()` returning `e2e-<guid N>@example.com`.
  - `RedirectCapture`: routes `http://localhost:5090/**`, records each URL, fulfills `200` with an empty body. `Task<string> WaitForCode(string expectedState, TimeSpan timeout)` returns the `code`; fails with the `error` and `error_description` when present, and on a `state` mismatch. `bool HasRedirect`.

- [ ] **Step 1: Write the scenario test** `LoginV1Tests.SRV_IDP_03_GetLoginV1_ReturnsForbidden_WhenProxyIsConfigured`: `GET {Authority}ui/login/login` with `E2EStack.Http` answers `403`.
- [ ] **Step 2: Run with the stack stopped.** Expected: the test is `Inconclusive` with a message that names the unreachable authority; no Chromium download in the output.
- [ ] **Step 3: Implement `E2EStack`, `IdentityProviderTest`, `RedirectCapture`.**
- [ ] **Step 4: Run with the stack stopped** again: `Inconclusive`, and the Task 1 to 4 unit tests still pass (they are outside the `Scenarios` namespace).
- [ ] **Step 5: Run with the stack up** (dev compose, `apply` done). Expected: `SRV_IDP_03_...` passes.
- [ ] **Step 6: Run with Mailpit stopped** (`docker compose -f deploy/compose/docker-compose.dev.yml stop mailpit`, from the repository root): `Inconclusive` naming Mailpit. Start it again.

### Task 6: Login V2 driver, accounts, and SRV-IDP-01

**Files:**
- Create: `src/tests/e2e/GameOver.IdentityProvider.E2ETests/Login/LoginV2.cs`, `Login/Accounts.cs`
- Create: `Scenarios/RegistrationTests.cs`

**Interfaces:**
- Consumes: `IPage`, `PasswordPacer`, `Mailpit`, `OidcClient`, `RedirectCapture`.
- Produces:
  - `internal sealed class LoginV2(IPage page, PasswordPacer pacer)`, explicit constructor: `Task Open(AuthorizationRequest request, CancellationToken cancellationToken)`; `Task EnterLoginName(string email, CancellationToken cancellationToken)`; `Task<IResponse?> SubmitPassword(string password, CancellationToken cancellationToken)` (paced; returns the response of the password post); `Task<IResponse?> SubmitPasswordUnpaced(string password, CancellationToken cancellationToken)` (records on the pacer, does not wait); `Task Register(string email, string password, CancellationToken cancellationToken)` (from the login page to the registration form, first name `E2E`, last name `Parent`, accept legal checkboxes if shown, password and confirmation; paced); `Task<bool> IsOnCodePage(CancellationToken cancellationToken)`; `Task EnterCode(string code, CancellationToken cancellationToken)`; `Task<string?> ErrorText(CancellationToken cancellationToken)`. Playwright calls take no token, so each method calls `cancellationToken.ThrowIfCancellationRequested()` before its steps; scenario tests pass `TestContext.CurrentContext.CancellationToken`. Selectors: `data-testid` from Login V2 v4.22.0 first (`email-text-input`, `firstname-text-input`, `lastname-text-input`, `submit-button`), otherwise roles and labels; confirm each on the running pages. No assertion on translated text.
  - `internal static class Accounts`: `Task<string> CreateVerifiedParent(IPage page, LoginV2 login, CancellationToken cancellationToken)` registers a fresh email through a new authorization, enters the code from Mailpit, waits for the redirect with `code`, returns the email.

- [ ] **Step 1: Write the scenario test** `RegistrationTests.SRV_IDP_01_SignIn_AsksForEmailedCode_WhenAccountIsNew`:
  - Arrange: `request = Oidc.CreateAuthorization()`, a fresh email.
  - Act and Assert, in order: `Register` leads to `IsOnCodePage() == true` and `Redirects.HasRedirect == false`; `Mail.Count(email) == 1`; `EnterCode("WRONG1")` keeps `IsOnCodePage() == true` and no redirect; `EnterCode(ExtractCode(message.Text))` gives `WaitForCode(request.State)` a non-empty code; `ExchangeCode` returns a non-empty access token; `GetUserInfo` has `email_verified == true` and `email == <the fresh email>`.
- [ ] **Step 2: Run with the stack up.** Expected: fails at the missing `LoginV2`.
- [ ] **Step 3: Implement `LoginV2` and `Accounts`.**
- [ ] **Step 4: Run.** Expected: `SRV_IDP_01_...` passes. Run it three times in a row to check for flakiness.

### Task 7: SRV-IDP-02

**Files:**
- Create: `Scenarios/PasswordRateLimitTests.cs`

**Interfaces:**
- Consumes: `Accounts.CreateVerifiedParent`, `LoginV2.SubmitPassword`, `LoginV2.SubmitPasswordUnpaced`.

- [ ] **Step 1: Write the scenario test** `SRV_IDP_02_SubmitPassword_ReturnsTooManyRequests_WhenSecondAttemptIsWithinTenSeconds`:
  - Arrange: a verified account; a new context and authorization; `EnterLoginName`.
  - Act and Assert: `SubmitPassword("Wrong7pass")` response status is not `429` and `ErrorText()` is not empty; immediately `SubmitPasswordUnpaced("Wrong8pass")` response status is `429`; then `SubmitPassword("Maple7tree")` (paced) continues to a redirect with `code` (the account is verified).
- [ ] **Step 2: Run with the stack up.** Expected: pass. If the 429 is not on the response Playwright returns for the password post, find the request that carries it in the network log and adjust `SubmitPassword*` to return that response; do not loosen the assertion.
- [ ] **Step 3: Run the whole project** with the stack up. Expected: all tests pass, run time recorded for Task 8.

### Task 8: Documentation, catalog, and backlog

**Files:**
- Modify: `docs/operations/test-scenarios/e2e/server/identity-provider.md`: `SRV-IDP-01` to `03` status `Automated: <full test name>`.
- Create: `docs/operations/test-scenarios/e2e/server/sign-in-protection.md`: header like `identity-provider.md` (source story E02-F02-S03), `SRV-SIG-01` to `06` in catalog format (Status `Planned: E02-F02-S03`, Source `E02-F02-S03`), content from the spec section "The SRV-SIG scenarios to write".
- Modify: `docs/backlog/epics/E02-identity.md`:
  - E02-F02-S01 renamed "Identity provider e2e test infrastructure", criteria replaced by the spec's acceptance table (in words), notes: owner decisions 1 and 2 with reasons, the Playwright version and license, the run results (date, Zitadel v4.22.0, run time, the stopped-stack check), status `Done`.
  - New E02-F02-S03 "Sign-in protection scenarios" (Milestone M1, Status Todo, Depends on E02-F02-S01) after E02-F02-S01: the original five criteria of E02-F02-S01, and notes with every decision of spec item 3, including the reference to `UnverifiedParentFamilyEndpointsTests.PostFamilies_ReturnsForbidden_WhenEmailIsUnverified`.
  - E02-F01-S09 note: a login received before the parent's first choice is not trusted; a stranger who registered the email first may have chosen it (residual risk to be recorded by E02-F02-S03).
  - Line "01 to 03 are automated by E02-F02-S01" stays true; check it.
- Modify: `docs/backlog/README.md`: insert E02-F02-S03 after E02-F02-S01 in the server order.
- Modify: `docs/backlog/epics/E09-web-panel.md`: E09-F11-S01 note: sign-out through `/bff/logout` must end the provider session; checked like `SRV-SIG-06`.
- Modify: `docs/backlog/epics/E15-e2e-scenarios.md`: E15-F02-S01 note: `GameOver.IdentityProvider.E2ETests` exists; the e2e stack needs Zitadel with the bootstrap and CI needs a Chromium install; not run by CI yet.
- Modify: `docs/architecture/security-and-privacy.md` section 4 and `docs/architecture/decisions/0024-external-identity-provider.md` Consequences: "E02-F02-S01" in the "checked as scenarios" lines becomes "E02-F02-S03".
- Modify: `docs/architecture/decisions/0011-license-agpl.md`: a line "E2E tests (E02-F02-S01, verified <date> with the CI `nuget-license` command): Microsoft.Playwright <version> (<license>), Microsoft.Extensions.Configuration.EnvironmentVariables and Microsoft.Extensions.Configuration.UserSecrets <version> (<license>)".
- Modify: `docs/operations/local-development.md`: new section "Run the identity provider e2e tests": prerequisites (stack up, `apply` done), the command from `src/`, that tests are `Inconclusive` without the stack, the first run downloads Chromium, the expected run time, and a settings table (`E2E__IdentityProvider__Authority`, `E2E__Mailpit__BaseUrl`, and the User Secrets keys read from `gameover-web-host`).
- Modify: `.agents/rules/tests.md`: a section "E2E tests (`e2e/GameOver.IdentityProvider.E2ETests/`)" listing `E2EStack`, `StackProbe`, `IdentityProviderTest`, `RedirectCapture`, `LoginV2`, `Accounts`, `OidcClient`, `Mailpit`, `PasswordPacer`, `E2ESettings`, one line each.
- Modify: `AGENTS.md` Commands: `dotnet test --project tests/e2e/GameOver.IdentityProvider.E2ETests/GameOver.IdentityProvider.E2ETests.csproj    # needs the dev compose with Zitadel, see local development`.

- [ ] **Step 1: Make the edits above.**
- [ ] **Step 2: Check** that no file outside `docs/superpowers/` mentions `docs/superpowers`, that no em-dash was added (`grep` for `—` in changed files), and that links resolve.

### Task 9: Gates

- [ ] **Step 1:** From `src/`: `dotnet csharpier format tests/e2e` then `dotnet csharpier check .`. Expected: no changes reported by the check.
- [ ] **Step 2:** `dotnet build linux.slnf`. Expected: 0 warnings, 0 errors.
- [ ] **Step 3:** With the dev compose stopped: `dotnet test --solution linux.slnf`. Expected: exit code 0; the scenario tests `Inconclusive`/skipped; no Chromium download in the output. If the runner returns a failing exit code for inconclusive tests, stop and write a question to the questions file instead of changing the root test settings.
- [ ] **Step 4:** `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: pass.
- [ ] **Step 5:** `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings or errors.
- [ ] **Step 6:** With the dev compose up and `apply` done: `dotnet test --project tests/e2e/GameOver.IdentityProvider.E2ETests/GameOver.IdentityProvider.E2ETests.csproj`. Expected: all pass. Record date and run time in the E02-F02-S01 notes.

# Sign-in protection scenarios Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

Story: E02-F02-S03
Communication: branch `comm/e02-f02-s03`, file `communication.md`, script `.agents/scripts/story-comm.sh`

**Goal:** Automate `SRV-SIG-01` to `06` against Zitadel Login V2 in the dev compose and record the gaps as residual risks.

**Architecture:** Extend the Playwright helpers of `GameOver.IdentityProvider.E2ETests` (redirect capture, Login V2 actions, Mailpit) and add one scenario test per `SRV-SIG` ID. No production code.

**Tech Stack:** .NET 11, NUnit, Shouldly, NSubstitute, Microsoft.Playwright 1.66.0, Mailpit HTTP API.

**Spec:** `docs/superpowers/specs/2026-12-17-sign-in-protection-scenarios-design.md` (read its "Observed behavior" table first: paths, `data-testid` values, and mail subjects come from there).

## Global Constraints

- All paths below are relative to `src/tests/e2e/GameOver.IdentityProvider.E2ETests/` unless they start with `docs/`, `.agents/`, or `src/`. Run every `dotnet` command from `src/`.
- Follow `.agents/rules/csharp.md`, `csharp-style.md`, `tests.md`, and `.editorconfig`. Methods about 10 lines, at most 15; `Method_Outcome_WhenCondition` names; `// Arrange`, `// Act`, `// Assert`; no `Async` suffix; `CancellationToken` last.
- Scenario test names start with the scenario ID: `SRV_SIG_0N_<Action>_<Outcome>_<Condition>`.
- Passwords: owner `Maple7tree`, stranger `Stranger9pass`, wrong passwords `Wrong<digit>pass`. Stranger's first name `Squatter`. Fresh emails from `NewEmail()`.
- Every post to a Login V2 path containing `password` goes through `PasswordPacer` (sign-in password, registration password, reset request, set-password submit). `SubmitPasswordUnpaced` stays the only deliberate bypass.
- Never assert translated text, except comparing two pages with each other. Never read the Zitadel database in tests.
- Do not pin the set-password `429` (spec decision 1): no assertion on the set-password result page.
- No production code, Zitadel, proxy, OpenAPI, or Bruno change. No new package.
- Before finishing: `dotnet csharpier format` on changed files, the inspection gate (`dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`) with no warnings, and one full run of this project against the dev compose with the bootstrap applied.

## Review Focus

- A redirect seen both by the route and by the `Request` event: recorded once, so a later "no redirect" check is not fooled by a duplicate. Test in Task 1.
- A code redirect for an earlier authorization still queued when a later one is awaited: `WaitForCode` must pick by `state`, never return the old one. Test in Task 1.
- A real outage (Zitadel down) during `Navigate`: must still fail, only a failed request to the client origin is tolerated. Test in Task 2.
- The set-password form's second post: the pacer must count from it, or the next password step gets `429`. Test in Task 3.
- A mail that arrived before the wait (the stranger's verification email): `WaitForMessageAfter` must not return it. Test in Task 4.

---

### Task 1: Redirect capture for server-side and repeated redirects

**Files:**
- Modify: `Settings/E2ESettings.cs` (add `ClientOrigin`)
- Modify: `Login/RedirectCapture.cs`
- Test: `Checks/RedirectCaptureTests.cs`

**Interfaces:**
- Produces:
  - `E2ESettings.ClientOrigin` = `"http://localhost:5090"` (`public const string`); `RedirectUri` and `PostLogoutRedirectUri` are built from it by interpolation.
  - `RedirectCapture.Create(IBrowserContext context, CancellationToken cancellationToken)`: unchanged signature; routes `$"{E2ESettings.ClientOrigin}/**"` (fulfil `200`, empty body) and subscribes to `context.Request` for URLs starting with `$"{E2ESettings.ClientOrigin}/"`.
  - `internal void Record(Uri uri)`: adds the URL unless the same absolute URL was recorded before.
  - `Task<string> WaitForCode(string expectedState, TimeSpan timeout, CancellationToken cancellationToken)`: waits for a recorded redirect to `E2ESettings.RedirectUri` whose `state` equals `expectedState`, removes it, returns `ReadCode(uri, expectedState)`; other redirects stay recorded. Throws `TimeoutException` as today.
  - `Task<bool> ReceivesCode(string expectedState, TimeSpan wait, CancellationToken cancellationToken)`: `true` when such a redirect is recorded within `wait`, else `false` (no throw).
  - `Task<Uri> WaitForPostLogout(TimeSpan timeout, CancellationToken cancellationToken)`: the first recorded redirect whose URL without query equals `E2ESettings.PostLogoutRedirectUri`; removes it.
  - `bool HasRedirect`: kept, unchanged meaning (true once any redirect was recorded).

- [ ] **Step 1: Write the failing tests** in `Checks/RedirectCaptureTests.cs` (construct through an `internal` constructor or factory that needs no browser):
  - `WaitForCode_ReturnsMatchingCode_WhenOtherStateArrivedFirst`: record `.../signin-oidc?code=old&state=first`, then `...?code=new&state=second`; `WaitForCode("second", 1 s)` returns `"new"`; `ReceivesCode("first", 0 s)` is `true`.
  - `Record_IgnoresDuplicate_WhenSameUrlIsSeenTwice`: record the same code URL twice; first `WaitForCode("s", 1 s)` returns the code; `ReceivesCode("s", 50 ms)` is `false`.
  - `WaitForPostLogout_ReturnsRedirect_WhenCodeRedirectIsQueued`: record a code URL, then `http://localhost:5090/signout-callback-oidc`; `WaitForPostLogout(1 s)` returns the latter.
  - `ReceivesCode_ReturnsFalse_WhenNoRedirectArrives`: empty capture, `ReceivesCode("s", 50 ms)` is `false`.
  - Keep the three `ReadCode_*` tests.
- [ ] **Step 2: Run** `dotnet test --project tests/e2e/GameOver.IdentityProvider.E2ETests/GameOver.IdentityProvider.E2ETests.csproj --filter RedirectCaptureTests`. Expected: build fails (members missing).
- [ ] **Step 3: Implement** the members above. Shared state under `System.Threading.Lock`; a `SemaphoreSlim` (or similar signal) released on each new record so waits do not spin.
- [ ] **Step 4: Run** the same filter. Expected: PASS. Also run the whole project without the dev compose running: `SRV-IDP-01` to `03` inconclusive, helper tests pass.

### Task 2: Navigation, browser sessions, page state, account list

**Files:**
- Modify: `Login/LoginV2.cs`
- Create: `Login/LoginPageState.cs`
- Create: `Scenarios/BrowserSession.cs`
- Modify: `Scenarios/IdentityProviderTest.cs`
- Test: `Login/LoginV2Tests.cs`

**Interfaces:**
- Consumes: `E2ESettings.ClientOrigin`, `RedirectCapture.Create` (Task 1).
- Produces:
  - `LoginV2.Navigate(Uri url, CancellationToken cancellationToken)`: `GotoAsync` with `WaitUntilState.NetworkIdle`; records requests that fail on the page during the call; `catch (PlaywrightException) when (<a failed request URL starts with $"{E2ESettings.ClientOrigin}/">)` returns normally, with a comment saying why nothing is lost (nothing listens on the client origin; the redirect is recorded by `RedirectCapture`). Any other exception propagates (`csharp-style.md`, Exceptions). `Open(AuthorizationRequest, CancellationToken)` calls it with `request.Url`.
  - `sealed record LoginPageState(string Path, string? ErrorText, IReadOnlyList<string> VisibleTestIds)` (`internal`).
  - `LoginV2.ReadState(CancellationToken cancellationToken)`: `Task<LoginPageState>`; path of `page.Url` without query, trimmed text of a visible `data-testid="error"` element or `null`, visible `data-testid` values sorted ordinally.
  - `LoginV2.ChooseAccount(string loginName, CancellationToken cancellationToken)`: on `/ui/v2/login/accounts` clicks the entry showing `loginName` (no `data-testid` there), waits for `password-text-input`.
  - `LoginV2.IsOnPasswordPage(CancellationToken cancellationToken)`: `Task<bool>`, `password-text-input` visible.
  - `internal sealed class BrowserSession : IAsyncDisposable` with `IBrowserContext Context`, `IPage Page`, `RedirectCapture Redirects`, `LoginV2 Login`; `static Task<BrowserSession> Open(IBrowser browser, PasswordPacer pacer, CancellationToken cancellationToken)`; dispose closes the context and disposes the capture.
  - `IdentityProviderTest.NewSession(CancellationToken cancellationToken)`: `private protected Task<BrowserSession>`; sessions are closed in `TearDown`. The existing `Context`, `Page`, `Redirects` stay for current tests.

- [ ] **Step 1: Write the failing tests** in `Login/LoginV2Tests.cs` with NSubstitute `IPage`:
  - `Navigate_Returns_WhenFailedRequestWentToClientOrigin`: `GotoAsync` raises `RequestFailed` with an `IRequest` whose `Url` is `http://localhost:5090/signin-oidc?code=x&state=y`, then throws `PlaywrightException("net::ERR_CONNECTION_REFUSED")`; `Navigate` completes.
  - `Navigate_Throws_WhenProviderIsUnreachable`: `GotoAsync` raises `RequestFailed` for `http://localhost:8080/oauth/v2/authorize` and throws; `Navigate` throws `PlaywrightException`.
- [ ] **Step 2: Run** `--filter LoginV2Tests`. Expected: build fails.
- [ ] **Step 3: Implement** `Navigate`, `Open` through it, `LoginPageState`, `ReadState`, `ChooseAccount`, `IsOnPasswordPage`, `BrowserSession`, `NewSession`. Change `PasswordRateLimitTests` to use `NewSession` instead of its hand-made second context.
- [ ] **Step 4: Run** `--filter LoginV2Tests`. Expected: PASS. Then run `SRV_IDP_02` against the dev compose. Expected: PASS.

### Task 3: Registration variants, password reset, set-password pacing

**Files:**
- Modify: `Login/LoginV2.cs`
- Modify: `Login/Accounts.cs`
- Test: `Login/LoginV2Tests.cs`

**Interfaces:**
- Consumes: `LoginV2.Navigate`, `BrowserSession` (Task 2).
- Produces:
  - `LoginV2.Register(string email, string password, string firstName, CancellationToken cancellationToken)`: as today's `Register` with the first name; today's 3-argument `Register` calls it with `"E2E"` (`private const`).
  - `LoginV2.RegisterExpectingRefusal(string email, string password, CancellationToken cancellationToken)`: `Task<string>`; same steps up to the paced password submit, then waits for the registration error (selector: the developer's, see spec; not `data-testid="error"`) and returns its trimmed text; does not wait for the code page. Shares the fill-and-submit steps with `Register` through private methods.
  - `LoginV2.RequestPasswordReset(CancellationToken cancellationToken)`: paced (`WaitTurn`, `Record` in `finally`); clicks `reset-button`; waits for `password-set-text-input`.
  - `LoginV2.SetNewPassword(string code, string password, CancellationToken cancellationToken)`: paced; fills `code-text-input`, `password-set-text-input`, `password-set-confirm-text-input`; clicks `submit-button` waiting for the first `POST` response to a path ending `/password/set`, then waits up to 15 s for a second such response; `Record` after the second response or the timeout (in `finally`). Returns nothing and asserts nothing about the page (spec decision 1).
  - `Accounts.RegisterUnverified(LoginV2 login, string email, string password, string firstName, CancellationToken cancellationToken)`: opens a new authorization and registers; returns when the code page shows. `CreateVerifiedParent` reuses the same steps.

- [ ] **Step 1: Write the failing test** `SetNewPassword_WaitsFromSecondPost_WhenFormSignsInAfterSettingPassword` in `Login/LoginV2Tests.cs`, built like `AssertWaitsFromSubmission`: `FakeTimeProvider`; `RunAndWaitForResponseAsync` returns a response; `WaitForResponseAsync` advances the clock 2 s and returns a response; after `SetNewPassword`, `pacer.WaitTurn` is not complete after 10 s and completes after 11 s more than the second response.
- [ ] **Step 2: Run** `--filter LoginV2Tests`. Expected: build fails.
- [ ] **Step 3: Implement** the members above.
- [ ] **Step 4: Run** `--filter LoginV2Tests`. Expected: PASS. Then run `SRV_IDP_01` against the dev compose. Expected: PASS.

### Task 4: Wait for a new email

**Files:**
- Modify: `Mail/Mailpit.cs`
- Test: `Mail/MailpitTests.cs`

**Interfaces:**
- Produces: `Mailpit.WaitForMessageAfter(string address, int knownCount, CancellationToken cancellationToken)`: `Task<MailMessage>`; polls like `WaitForMessage` until the address has more than `knownCount` messages, then returns the newest; `TimeoutException` naming the address on timeout. `WaitForMessage` becomes `WaitForMessageAfter(address, 0, ...)`.

- [ ] **Step 1: Write the failing tests** in `Mail/MailpitTests.cs` with the existing `MailHandler` (two messages `old` and `new`):
  - `WaitForMessageAfter_ReturnsNewestMessage_WhenCountExceedsKnownCount`: `knownCount` 1, returns `new`.
  - `WaitForMessageAfter_Throws_WhenNoMessageBeyondKnownCountArrives`: `knownCount` 2, timeout 30 ms, `TimeoutException` containing the address.
- [ ] **Step 2: Run** `--filter MailpitTests`. Expected: build fails.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `--filter MailpitTests`. Expected: PASS.

### Task 5: SRV-SIG-01 and SRV-SIG-02 (enumeration)

**Files:**
- Create: `Scenarios/EnumerationTests.cs`

**Interfaces:**
- Consumes: `NewSession`, `LoginV2.ReadState`, `RegisterExpectingRefusal`, `SubmitPassword`, `RedirectCapture.ReceivesCode`/`WaitForCode`, `Accounts.CreateVerifiedParent`, `Mailpit.Count` (Tasks 1 to 4).

- [ ] **Step 1: Write** `SRV_SIG_01_SubmitPassword_ShowsSamePage_WhenPasswordIsWrongOrEmailIsUnknown`: verified parent; session A: open, `EnterLoginName(email)`, `SubmitPassword("Wrong7pass")`, `ErrorText` waited, `ReadState`; session B: same with `NewEmail()` (it reaches the password page) and `"Wrong8pass"`. Assert: both response statuses not `429`; `stateB.Path.ShouldBe(stateA.Path)`; `stateB.ErrorText.ShouldBe(stateA.ErrorText)` and not empty; `stateB.VisibleTestIds.ShouldBe(stateA.VisibleTestIds)`; `ReceivesCode(state, 5 s)` false in both.
- [ ] **Step 2: Write** `SRV_SIG_02_Register_RefusesWithoutSecondAccount_WhenEmailExists`: verified parent; `before = Mail.Count(email)`; session: open, `RegisterExpectingRefusal(email, "Other9pass")`. Assert: error text not empty; `ReadState().Path` is `/ui/v2/login/register/password`; `IsOnCodePage` false; `ReceivesCode` false (5 s); `Mail.Count(email)` equals `before` after a 5 s wait; then a new session signs in with `Maple7tree` and `WaitForCode` returns a code.
- [ ] **Step 3: Run** `--filter EnumerationTests` against the dev compose. Expected: PASS. If an assertion fails because Login V2 behaves unlike the spec table, stop and ask through the channel.

### Task 6: SRV-SIG-03 and SRV-SIG-04 (verification and lockout)

**Files:**
- Create: `Scenarios/SignInGuardTests.cs`

- [ ] **Step 1: Write** `SRV_SIG_03_SubmitPassword_AsksForCode_WhenEmailIsUnverified`: in one session `Accounts.RegisterUnverified(session.Login, email, "Maple7tree", "E2E", cancellationToken)`; new session: open, `EnterLoginName`, `SubmitPassword("Maple7tree")`. Assert: `IsOnCodePage` true; `ReceivesCode(state, 10 s)` false.
- [ ] **Step 2: Write** `SRV_SIG_04_SubmitPassword_ContinuesSignIn_WhenTenWrongPasswordsPreceded`: verified parent; new session; open, `EnterLoginName`; for `i` from 0 to 9 `SubmitPassword($"Wrong{i}pass")` with status not `429` and `ErrorText` not empty; then `SubmitPassword("Maple7tree")`; `WaitForCode(state, 30 s)` returns a code. Give the test an NUnit `[CancelAfter]` or timeout of at least 5 minutes if the project sets a shorter default.
- [ ] **Step 3: Run** `--filter SignInGuardTests` against the dev compose. Expected: PASS.

### Task 7: SRV-SIG-05 (pre-hijacking)

**Files:**
- Create: `Scenarios/PreHijackingTests.cs`

- [ ] **Step 1: Write** `SRV_SIG_05_ResetPassword_RecoversEmail_WhenStrangerRegisteredItFirst`. The test body calls four private step methods, one per bullet, each within the method size rule: `RegisterAsStranger(string email, CancellationToken)`, `ResetAsOwner(string email, CancellationToken)`, `SignInAsOwnerWithCode(string email, CancellationToken)` returning the userinfo `JsonElement`, `AssertStrangerPasswordRefused(string email, CancellationToken)`.
  - Stranger session: `Accounts.RegisterUnverified(session.Login, email, "Stranger9pass", "Squatter", cancellationToken)`; dispose the session.
  - Owner session: open, `EnterLoginName(email)`, `known = Mail.Count(email)`, `RequestPasswordReset`; `reset = WaitForMessageAfter(email, known)`; `SetNewPassword(Mailpit.ExtractCode(reset.Text), "Maple7tree")`; then `WaitForMessageAfter(email, known + 1)` so the password-changed notice (spec, SIG-05 observation) has arrived before the next count.
  - New owner session: open, `EnterLoginName`, `known = Mail.Count(email)`, `SubmitPassword("Maple7tree")`; assert `IsOnCodePage` true; `verify = WaitForMessageAfter(email, known)`; `EnterCode(ExtractCode(verify.Text))`; `WaitForCode` returns a code; `ExchangeCode`; `GetUserInfo`: `email_verified` true, `given_name` `"Squatter"` (pinned residual risk, spec decision 4).
  - New stranger session: open, `EnterLoginName`, `SubmitPassword("Stranger9pass")`; `ErrorText` not empty; `IsOnCodePage` false; `ReceivesCode(state, 5 s)` false.
- [ ] **Step 2: Run** `--filter PreHijackingTests` against the dev compose. Expected: PASS. If no reset email arrives or the stranger's password still works, stop and ask through the channel.

### Task 8: SRV-SIG-06 (sign-out)

**Files:**
- Create: `Scenarios/SignOutTests.cs`

- [ ] **Step 1: Write** `SRV_SIG_06_SignIn_AsksForPassword_WhenProviderSessionEnded`: verified parent; session: open, `EnterLoginName`, `SubmitPassword("Maple7tree")`, `WaitForCode`, `ExchangeCode` (keep `IdToken`). Control: second `CreateAuthorization`, `Open`, `WaitForCode(second.State, 10 s)` returns a code although the test submits no password. Sign-out: `Navigate(Oidc.CreateEndSession(idToken))`; `WaitForPostLogout(10 s)` returns. Third authorization: `Open`; `ReceivesCode(third.State, 5 s)` false; `ReadState().Path` is `/ui/v2/login/accounts`; `ChooseAccount(email)`; `IsOnPasswordPage` true; `ReceivesCode(third.State, 2 s)` false.
- [ ] **Step 2: Run** `--filter SignOutTests` against the dev compose. Expected: PASS.

### Task 9: Documentation

**Files:**
- Modify: `docs/operations/test-scenarios/e2e/server/sign-in-protection.md`
- Modify: `docs/architecture/security-and-privacy.md` (section 4, enumeration bullets)
- Modify: `docs/architecture/decisions/0024-external-identity-provider.md` (Consequences line on E02-F02-S03)
- Modify: `docs/backlog/epics/E02-identity.md` (E02-F02-S03 status and notes; new "Notes on E02-F03" paragraph after the E02-F02 notes)
- Modify: `.agents/rules/tests.md` (E2E tests section)
- Modify: `docs/operations/local-development.md` ("Use" and "Run the identity provider e2e tests")

- [ ] **Step 1: Write** each change exactly as listed in the spec section "Documentation changes", using the final test names in the catalog statuses (`Automated: <test name>`). Backlog notes: the three owner decisions of 2026-12-17 and the run result (date, Zitadel version, run time). `tests.md`: `RedirectCapture` (server-side and repeated redirects, post-logout), `LoginV2` (navigation to the client origin, reset, set password, account list, page state), `Mailpit.WaitForMessageAfter`, `Accounts.RegisterUnverified`, `BrowserSession` and `IdentityProviderTest.NewSession`. No link to `docs/superpowers/`. No em-dashes, no hard wraps.
- [ ] **Step 2: Check** with `grep` that nothing outside `docs/superpowers/` mentions `docs/superpowers`, and that `SRV-SIG` statuses no longer say `Planned`.

### Task 10: Verification

- [ ] **Step 1:** `dotnet csharpier format tests/e2e/GameOver.IdentityProvider.E2ETests` then `dotnet csharpier check .`. Expected: no changes reported by check.
- [ ] **Step 2:** `dotnet build linux.slnf`. Expected: 0 warnings, 0 errors.
- [ ] **Step 3:** `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: PASS, no warnings.
- [ ] **Step 4:** With the dev compose up and `apply` run, the full project: `dotnet test --project tests/e2e/GameOver.IdentityProvider.E2ETests/GameOver.IdentityProvider.E2ETests.csproj`. Expected: all tests pass; record the run time in the story notes (Task 9).
- [ ] **Step 5:** With the dev compose stopped, the same command. Expected: scenario tests inconclusive, helper tests pass, no Chromium download.

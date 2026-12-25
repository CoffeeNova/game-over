# Server e2e harness Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

Story: E15-F02-S01
Communication: branch `comm/e15-f02-s01` (local, not pushed), file `communication.md`, script `.agents/scripts/story-comm.sh`

**Goal:** Automate 31 more server scenarios against the built images and run the whole server e2e suite every night.

**Architecture:** The existing e2e project is renamed to `GameOver.Server.E2ETests` and gets an API client, signed-up parents, simulated PCs, and a small Zitadel admin client. It runs against the dev compose stack plus a two-setting overlay that lets each simulated PC have its own network address. A new workflow builds the images from the commit under test and runs the suite on a schedule and on manual dispatch.

**Tech Stack:** .NET 11, C# 15, NUnit (MTP runner), Shouldly, Microsoft.Playwright, Docker Compose, GitHub Actions. No new package.

**Spec:** `docs/superpowers/specs/2026-12-23-server-e2e-harness-design.md`. Read it first: its live-check table explains most of the waits below.

## Global Constraints

- No production code change, and no change to `zitadel-bootstrap.cs` or `docker-compose.dev.yml`. If a scenario fails because of the product, ask on the channel.
- The test project references no product project and gets no new package.
- Read `.agents/rules/csharp.md`, `csharp-style.md`, `tests.md`, and `deploy.md` first. Methods about 10 lines, at most 15; no `Async` suffix; `CancellationToken cancellationToken` last; explicit constructors for classes with dependencies.
- Scenario test name: `SRV_<AREA>_<NN>_<Method>_<Outcome>_When<Condition>`. One act per test. A scenario with several acts has several tests with the same ID.
- No test depends on another test or on run order.
- Never print a token, pairing code, key, client secret, or email. Assert such values as Booleans with a neutral message (`(member.Email == parent.Email).ShouldBeTrue("member email")`), and never pass a record that holds one to an assertion. An error of a helper holds the program or method, path, and status, never arguments or bodies.
- The proxy allows one password step per 10 seconds. Every sign-up goes through `E2EStack.Pacer`. Share a parent within a fixture when its tests do not change it. Each test pairs its own PCs.
- Never retry a pairing confirmation: each failure uses one of three attempts.
- A pairing parent may fail 10 codes in 10 minutes. Keep the total per fixture parent below that.
- Test data: email `e2e-<guid N format>@example.com`, password `Accounts.Password`, simulated addresses in `198.18.0.0/15`.
- A test that can take longer than two minutes carries `[CancelAfter]`.
- Documentation: English, no em-dashes, no hard-wrapped paragraphs. Nothing outside `docs/superpowers/` mentions this plan or the spec.
- Run `dotnet` from `src/`, `docker compose` from the repository root. E2E command, called **the suite** below: `dotnet test --project tests/e2e/GameOver.Server.E2ETests/GameOver.Server.E2ETests.csproj`. Add `--filter "Name~SRV_DEV"` to run one area.
- The dev stack on this PC is shared with other sessions. Tell the owner before a full run. This worktree has no `deploy/compose/.env`: copy it from `E:\Repository\game-over`, do not run `init`.
- Every task that automates a scenario also changes its status in `docs/operations/test-scenarios/e2e/server/` to `Automated:` with every test name, separated by commas, and adds new shared helpers to `.agents/rules/tests.md`.

## Review Focus

- The API was started without the overlay: after 20 pairings every start gets `429`, far from the cause. The failure must name `docker-compose.e2e.yml`. Pinned in Task 3.
- The API was started before the bootstrap's `apply`: it is ready but refuses every parent token. The failure must say to run `apply` and recreate `api`. Pinned in Task 3.
- A parent token expires (15 minutes) while a test waits for a pairing to expire. The session must get a new one. Pinned in Task 3.
- A response property is renamed or missing: deserialization must fail, not return a default. Pinned in Task 3.
- An outage test fails, times out, or cannot stop the container: Zitadel must be started again. Pinned in Task 9.

## File Structure

All under `src/tests/e2e/GameOver.Server.E2ETests/` unless a full path is given. Existing folders `Checks`, `Login`, `Mail`, `Oidc`, `Scenarios`, and `Settings` stay.

| File | Responsibility |
|---|---|
| `deploy/compose/docker-compose.e2e.yml` | Overlay: trusted networks of the `api` service |
| `.github/workflows/e2e.yml` | Nightly and manual run |
| `Api/ApiClient.cs`, `Api/ApiRequest.cs`, `Api/ApiReply.cs` | One HTTP exchange with the API |
| `Api/Models/*.cs` | Response records with only the fields the tests read |
| `Parents/ParentSession.cs`, `Parents/RenewedToken.cs` | A signed-up parent and its current access token |
| `Devices/SimulatedPc.cs`, `Devices/DeviceAssertion.cs`, `Devices/AccessTokenClaims.cs` | A PC: key, address, pairing, provider token |
| `Devices/ExpiringPairing.cs` | The pairing started at the beginning of the run |
| `Scenarios/ApiTest.cs`, `Scenarios/FamilySetup.cs` | Fixture base and arrange steps |
| `Stack/ProcessRunner.cs`, `Stack/RepositoryPaths.cs`, `Stack/ComposeStack.cs`, `Stack/ProviderOutage.cs` | Commands, containers, the Zitadel outage |
| `Provider/ZitadelAdmin.cs`, `Provider/OtherClient.cs` | Management API calls for arranging |
| `Provider/Bootstrap.cs`, `Provider/BootstrapOutput.cs`, `Provider/UserSecretsSnapshot.cs` | Rerun of the bootstrap for `SRV-IDP-04` |

---

### Task 1: Rename the project

**Files:**
- Rename: `src/tests/e2e/GameOver.IdentityProvider.E2ETests/` to `src/tests/e2e/GameOver.Server.E2ETests/`, its `.csproj`, and all namespaces
- Modify: `src/GameOver.slnx`, `src/linux.slnf`, `src/server.slnf`, `AGENTS.md`, `.agents/rules/tests.md`, `docs/operations/local-development.md` (command only)

**Interfaces:**
- Produces: root namespace `GameOver.Server.E2ETests`. Type and test names do not change.

- [ ] **Step 1: Rename with `git mv`**, then replace `GameOver.IdentityProvider.E2ETests` with `GameOver.Server.E2ETests` in the files above. Keep the sorted order in the solution files. Remove the project from `src/server.slnf`: it stays in `linux.slnf`, which CI builds, and in `GameOver.slnx`.
- [ ] **Step 2: Check for leftovers.** Run `git grep -n "IdentityProvider.E2ETests" -- . ":!docs/superpowers"`. Expected: only the notes line in `docs/backlog/epics/E15-e2e-scenarios.md`, which Task 11 rewrites.
- [ ] **Step 3: Build and run.** `dotnet build linux.slnf`, then the suite. Expected: helper tests pass; scenario tests pass, or are inconclusive without a stack.

### Task 2: Overlay, API address, and failing in CI

**Files:**
- Create: `deploy/compose/docker-compose.e2e.yml`, `Scenarios/StackRequirement.cs`
- Modify: `Settings/E2ESettings.cs`, `Scenarios/StackProbe.cs`, `Scenarios/E2EStack.cs`, `Scenarios/IdentityProviderTest.cs`
- Test: `Oidc/OidcClientTests.cs` (builds `E2ESettings` by position, add the API address), `Settings/E2ESettingsTests.cs`, `Checks/StackProbeTests.cs`, `Checks/StackRequirementTests.cs`

**Interfaces:**
- Produces:
  - `E2ESettings.ApiBaseUrl` (`Uri`, after `MailpitBaseUrl`), key `E2E:Api:BaseUrl`, default `http://localhost:5081`.
  - `internal enum StackDecision { Run, Skip, Fail }` and `StackDecision StackRequirement.Decide(string? unavailableReason, string? gitHubActions)`.
  - `void E2EStack.Require()`: runs `Decide` with `UnavailableReason` and the environment variable `GITHUB_ACTIONS`, then returns, calls `Assert.Inconclusive`, or calls `Assert.Fail`, both with the reason.

- [ ] **Step 1: Write the failing tests.**

```csharp
// E2ESettingsTests
Read_ReturnsDefaults_WhenOnlyClientSettingsAreSet      // add: ApiBaseUrl is http://localhost:5081/
Read_UsesOverrides_WhenAuthorityAndMailpitAreSet       // rename to ..._WhenAddressesAreSet, add E2E:Api:BaseUrl

// StackProbeTests: ProbeHandler answers by port
FindUnavailableReason_NamesApi_WhenApiIsNotReady       // port 5081 gives 503; reason contains http://localhost:5081/health/ready

// StackRequirementTests
[TestCase(null, "true", "Run")]
[TestCase(null, null, "Run")]
[TestCase("down", null, "Skip")]
[TestCase("down", "false", "Skip")]
[TestCase("down", "true", "Fail")]
Decide_ReturnsExpected_WhenStackStateIsGiven           // compares ToString(): a public test method cannot take the internal enum
```

- [ ] **Step 2: Run them.** Expected: compile errors for `ApiBaseUrl` and `StackRequirement`.
- [ ] **Step 3: Implement.** `StackProbe` checks the provider, Mailpit, then `/health/ready` of the API. `IdentityProviderTest.SetUp` calls `E2EStack.Require()` instead of its own check. `StackRequirement` is separate from `E2EStack` because a caught `Assert.Fail` still fails the test that caught it.
- [ ] **Step 4: Add the overlay** with exactly the two settings from the spec, section Stack, and a comment that says why it exists: tests send `X-Forwarded-For`, so each simulated PC has its own rate limit partition; never use it for a deployed environment.
- [ ] **Step 5: Start the stack** from the repository root:

```
docker compose -f deploy/compose/docker-compose.dev.yml -f deploy/compose/docker-compose.e2e.yml --profile api up -d --wait --build
```

Expected: exit code 0, and `http://localhost:5081/health/ready` answers `200`.
- [ ] **Step 6: Run the suite.** Expected: the 9 existing scenarios and all helper tests pass. Then stop `api` and run again: scenario tests are inconclusive and name port 5081. With `GITHUB_ACTIONS=true` in the same state they fail. Start `api` again.

### Task 3: API client, parents, simulated PCs, and the device scenarios

**Files:**
- Create: everything under `Api/`, `Parents/`, `Devices/` except `ExpiringPairing.cs`; `Scenarios/ApiTest.cs`, `Scenarios/FamilySetup.cs`, `Scenarios/DeviceTests.cs`
- Modify: `Oidc/OidcClient.cs`, `Oidc/AuthorizationRequest.cs`, `Login/Accounts.cs`, `Scenarios/E2EStack.cs`
- Test: `Checks/ApiReplyTests.cs`, `Checks/RenewedTokenTests.cs`, `Checks/DeviceAssertionTests.cs`, `Checks/SimulatedPcTests.cs`, `Checks/FamilySetupTests.cs`, `Oidc/OidcClientTests.cs`

**Interfaces:**
- Produces:

```csharp
// Api
internal sealed record ApiRequest(HttpMethod Method, string Path)
{
    public string? AccessToken { get; init; }
    public string? ClientAddress { get; init; }   // sent as X-Forwarded-For
    public object? Body { get; init; }            // null: no content
}
internal sealed class ApiClient                   // (HttpClient http, Uri baseUrl)
{
    Task<ApiReply> Send(ApiRequest request, CancellationToken cancellationToken);
    Task<ApiReply> Get(string path, string accessToken, CancellationToken cancellationToken);
    Task<ApiReply> Post(string path, string accessToken, object? body, CancellationToken cancellationToken);
    Task<ApiReply> Put(string path, string accessToken, object? body, CancellationToken cancellationToken);
    Task<ApiReply> Delete(string path, string accessToken, CancellationToken cancellationToken);
}
internal sealed record ApiReply(HttpStatusCode Status, string? Location, bool HasRetryAfter, string Content)
{
    T Read<T>();                                  // Web defaults, RespectRequiredConstructorParameters = true
    IReadOnlyList<string> FieldNames { get; }     // property names of the JSON object
    JsonElement Json { get; }
}

// Oidc
internal sealed record OidcClientCredentials(string ClientId, string ClientSecret);
internal sealed record AuthorizationRequest(Uri Url, string State, string CodeVerifier, OidcClientCredentials Client);
// OidcClient: CreateAuthorization() keeps its behavior; ExchangeCode uses request.Client
AuthorizationRequest CreateAuthorization(OidcClientCredentials client, IReadOnlyList<string> scopes); // always appends the project audience scope
static readonly IReadOnlyList<string> DefaultScopes; // openid, profile, email

// Login: CreateVerifiedParent delegates to SignUp
internal sealed record SignedUpParent(string Email, string AccessToken);
static Task<SignedUpParent> Accounts.SignUp(LoginV2 login, RedirectCapture redirects, string firstName, CancellationToken cancellationToken);

// Parents
internal sealed class RenewedToken                // (string token, TimeProvider clock, Func<CancellationToken, Task<string>> renew)
{
    Task<string> Get(CancellationToken cancellationToken); // renews when the token is 10 minutes old or older
    void Replace(string token);
}
internal sealed class ParentSession : IAsyncDisposable
{
    static Task<ParentSession> SignUp(string firstName, CancellationToken cancellationToken);
    string Email { get; set; }
    string UserId { get; }                        // sub from userinfo
    Task<string> AccessToken(CancellationToken cancellationToken);
    Task<string> RenewAccessToken(CancellationToken cancellationToken);  // becomes the current token
    Task<string> NewAccessToken(OidcClientCredentials client, IReadOnlyList<string> scopes, CancellationToken cancellationToken); // does not
}

// Devices
internal sealed class SimulatedPc : IDisposable   // (ApiClient api, HttpClient http, string osVersion = "Windows 11", string clientVersion = "1.0")
{
    Task<ApiReply> SendStart(CancellationToken cancellationToken);
    Task<PairingRequestResponse> Start(CancellationToken cancellationToken);     // throws unless 201
    Task<ApiReply> Poll(CancellationToken cancellationToken);            // of the last started pairing
    Task<ProviderReply> RequestToken(PairingIdentityResponse identity, RSA key, CancellationToken cancellationToken);
    Task<ProviderReply> RequestTokenWhenReady(PairingIdentityResponse identity, CancellationToken cancellationToken); // own key; repeats for up to 20 seconds until 200, returns the last reply
    Task<string> AccessToken(CancellationToken cancellationToken);       // after pairing, through RequestTokenWhenReady; keeps the token
    RSA Key { get; }
}
internal sealed record ProviderReply(HttpStatusCode Status, IReadOnlyList<string> FieldNames, string? AccessToken);
static string DeviceAssertion.Create(PairingIdentityResponse identity, RSA key, DateTimeOffset now);
static JsonElement AccessTokenClaims.Read(string accessToken);

// Scenarios
public abstract class ApiTest                     // [OneTimeSetUp] E2EStack.Require(); [OneTimeTearDown] disposes everything it created
{
    Task<ParentSession> NewParent(CancellationToken cancellationToken);          // signed up, no Game Over account
    Task<ParentSession> NewParentAccount(CancellationToken cancellationToken);   // plus POST /parents
    Task<FamilyOwner> NewOwner(CancellationToken cancellationToken);             // plus POST /families "Smith", "Europe/Berlin"
    SimulatedPc NewPc();
    Task<PairedPc> Pair(FamilyOwner owner, string name, CancellationToken cancellationToken);
}
internal sealed record FamilyOwner(ParentSession Parent, Guid FamilyId);
internal sealed record PairedPc(Guid DeviceId, PairingIdentityResponse Identity, SimulatedPc Pc);
// FamilySetup (static, takes the ApiClient): CreateParentAccount, CreateFamily, AddChild, Confirm, Preview; Confirm and Preview return ApiReply
// E2EStack: internal static ApiClient Api
```

- Models: positional records with the names of the API schemas and only the fields the tests read: `ParentResponse`, `FamilyResponse`, `FamilyMemberResponse`, `FamilyChildResponse`, `FamilySummaryResponse`, `ChildProfileResponse`, `DeviceResponse`, `DeviceAccountResponse`, `PairingRequestResponse`, `PairingStatusResponse`, `PairingIdentityResponse`, `PairingPreviewResponse`. Take names and types from `src/server/host/openapi/gameover-api-v1.json`. Every constructor parameter is required, with one exception: the API leaves out `expiresAt`, `interval`, and `identity` of a pairing status when they have no value, so these three are nullable with the default `null`, and the tests assert them where the scenario expects them. A comment on the folder's first record says why the records are copied: the tests must see the JSON a client sees.
- Members of `ApiTest` that use internal types are `private protected`, as in `IdentityProviderTest`.

- [ ] **Step 1: Write the failing helper tests.** HTTP tests use a private stub `HttpMessageHandler`, as `StackProbeTests` does.

```csharp
// ApiReplyTests
Read_Throws_WhenFieldIsMissing                    // {"parentId": "..."} without emailVerified, Read<ParentResponse>: JsonException
Read_ReturnsPendingStatus_WhenIdentityIsLeftOut   // {"status":"pending","expiresAt":"...","interval":5}: Identity is null
FieldNames_ReturnsPropertyNames_WhenBodyIsObject

// RenewedTokenTests, FakeTimeProvider
Get_ReturnsSameToken_WhenTokenIsYoung             // 9 minutes: renew not called
Get_RenewsToken_WhenTokenIsTenMinutesOld          // renew called once

// DeviceAssertionTests
Create_SignsClaims_WhenIdentityIsGiven            // header alg RS256 and kid; iss = sub = subject; aud; exp - iat = 240; signature verifies with the public key

// SimulatedPcTests
Start_NamesOverlay_WhenApiLimitsStart             // stub 429: message contains docker-compose.e2e.yml
Start_SendsOwnAddress_WhenPcsDiffer               // two PCs send different X-Forwarded-For values, both 198.18.x.x or 198.19.x.x

// FamilySetupTests
CreateParentAccount_NamesBootstrap_WhenApiRefusesToken // stub 401: message contains "apply" and "api"

// OidcClientTests
CreateAuthorization_UsesClientAndScopes_WhenGiven // client_id and scope of the URL, project audience appended
```

- [ ] **Step 2: Run them.** Expected: compile errors for the new types.
- [ ] **Step 3: Implement the helpers.** Assertion lifetime is 240 seconds. The token request body is in `device-identities.md`, second paragraph. A new parent token comes from a new authorization in the same browser context, which returns a code without a password. `ParentSession` owns one `BrowserSession`.
- [ ] **Step 4: Run the helper tests.** Expected: pass.
- [ ] **Step 5: Write `DeviceTests`.** One owner for the fixture, new PCs in each test.

| Test | Asserts |
|---|---|
| `SRV_DEV_01_GetDevicesMe_ReturnsOwnRecord_WhenFamilyHasTwoDevices` | Each token gets `200` with its own ID; first record: name, platform `Windows`, `Windows 11`, `1.0`, a creation time |
| `SRV_DEV_01_PutDevicesMeClient_ChangesOnlyOwnVersions_WhenFamilyHasTwoDevices` | `204`; first device `2.0`, second `1.0` |
| `SRV_DEV_02_PutDevicesMeClient_ReturnsBadRequest_WhenOsVersionIsBlank` | `osVersion: " "` gives `400`; versions unchanged |
| `SRV_DEV_02_GetDevicesMe_ReturnsUnauthorized_WhenCallerIsParent` | `401` |
| `SRV_DEV_02_PutDevicesMeClient_ReturnsUnauthorized_WhenCallerIsParent` | `401`; the device's versions unchanged |
| `SRV_DEV_03_PutDevicesMeClient_ReturnsTooManyRequests_WhenReportIsSeventhInMinute` | Six `204`, then `429` with `Retry-After` |
| `SRV_DEV_03_PutDevicesMeClient_ReturnsNoContent_WhenAnotherDeviceIsLimited` | First device limited in Arrange; second gets `204` |

- [ ] **Step 6: Run** the suite with `--filter "Name~SRV_DEV"`. Expected: 7 pass. Then run the whole suite: the sign-in scenarios still pass after the `Accounts` and `OidcClient` changes.
- [ ] **Step 7: Update** `devices.md` statuses and `tests.md`.

### Task 4: Device account scenarios

**Files:**
- Create: `Scenarios/DeviceAccountTests.cs`

**Interfaces:**
- Consumes: `ApiTest`, `FamilySetup.AddChild`, `PairedPc` from Task 3.

- [ ] **Step 1: Write the tests.** Two owners for the fixture (the second only for `SRV-ACC-04`), new children and PCs in each test. SIDs are those of the scenario, and `S-1-5-21-1-2-3-1002` for a second account.

| Test | Asserts |
|---|---|
| `SRV_ACC_01_PutDevicesMeAccounts_ListsAccountWithoutSid_WhenDeviceReports` | `204`; the family's device list holds the device; one account `Masha`, not admin, `childId` null; field names are exactly `id`, `displayName`, `isAdmin`, `childId`; the body does not contain `S-1-5` |
| `SRV_ACC_01_PutAccount_MapsAccount_WhenChildIsOfFamily` | `204`; the list shows the child's ID |
| `SRV_ACC_01_PutAccount_UnmapsAccount_WhenChildIdIsNull` | Explicit `"childId": null` gives `204`; the list shows null |
| `SRV_ACC_02_PutDevicesMeAccounts_HidesAccount_WhenReportOmitsIt` | The list holds only the other account |
| `SRV_ACC_02_PutDevicesMeAccounts_KeepsIdAndChild_WhenAccountReturns` | Same `id` and `childId` as before |
| `SRV_ACC_03_DeleteChild_UnmapsOnlyItsAccount_WhenTwoChildrenAreMapped` | `204`; poll the list for up to 15 seconds until the first is null; the second keeps its child |
| `SRV_ACC_04_GetFamilyDevices_ReturnsNotFound_WhenParentIsOfOtherFamily` | `404` |
| `SRV_ACC_04_GetDeviceAccounts_ReturnsNotFound_WhenParentIsOfOtherFamily` | `404` |
| `SRV_ACC_04_PutAccount_ReturnsNotFound_WhenParentIsOfOtherFamily` | `404`; the first parent still sees null |
| `SRV_ACC_04_PutAccount_ReturnsNotFound_WhenChildIsOfOtherFamily` | `404`; still null |

- [ ] **Step 2: Run** with `--filter "Name~SRV_ACC"`. Expected: 10 pass. These tests check existing behavior, so they pass at once; make one fail on purpose (wrong expected value) to see that the failure names the scenario and prints no secret.
- [ ] **Step 3: Update** `device-accounts.md` statuses.

### Task 5: Nightly workflow

**Files:**
- Create: `.github/workflows/e2e.yml`
- Modify: `docs/operations/local-development.md` (section "Run the identity provider e2e tests" becomes "Run the server e2e tests")

- [ ] **Step 1: Write the workflow** from the spec, section Workflow. Fixed values:
  - Triggers `schedule` with cron `17 2 * * *` and `workflow_dispatch`; `permissions: contents: read`; concurrency group `e2e`, `cancel-in-progress: false`; the `env` block of `ci.yml`.
  - One job `server`, name `Server e2e`, `ubuntu-latest`, `timeout-minutes: 60`. Every step has a name.
  - Actions and SHAs of `ci.yml`, plus `actions/upload-artifact@cf430e030ddbb5b0abf93d22962f4752f3646cd9 # v7.0.2`.
  - Browser cache: `~/.cache/ms-playwright`, key from `src/Directory.Packages.props`. Install step: `pwsh tests/e2e/GameOver.Server.E2ETests/bin/Debug/net11.0/playwright.ps1 install --with-deps chromium` ([Playwright CI guide](https://playwright.dev/dotnet/docs/ci)), `timeout-minutes: 10`.
  - Order: build the test project, install Chromium, `init`, `up -d --wait --build` with both compose files, `apply`, the same `up` with `--profile api`, the suite.
  - Suite step: `--no-build --minimum-expected-tests 1`, `timeout-minutes: 45`. `src/tests/Directory.Build.props` ignores exit code 8, so without the minimum a run that finds no test would be green. Check that the option works by running it with a filter that matches nothing: the exit code must not be 0.
  - Log collection with `if: failure() || cancelled()`: one file per service for `api`, `migrate`, `zitadel`, `zitadel-login`, `identity-proxy`; artifact kept 7 days. Never `docker compose config`, `.env`, or User Secrets.
- [ ] **Step 2: Check the logs for secrets.** Run the log command locally after a suite run and search the output for the values in `deploy/compose/.env`, for `eyJ` (a JWT start), and for `e2e-`. Report only counts. A token or key in the logs blocks this task: ask on the channel. Test emails in Zitadel's logs are synthetic and acceptable.
- [ ] **Step 3: Rewrite the documentation section.** Start commands in the order of the spec, section Stack; settings table with `E2E__Api__BaseUrl`; measured run time; Chromium download on the first run; the run writes test users and families into the dev database, stops Zitadel for the `SRV-PAIR-09` tests, and needs the stack for itself; `docker compose ... start zitadel` when a killed run left it stopped. Then the workflow: when it runs, how to start it by hand, where the logs are, and the two GitHub rules with their links from the spec.
- [ ] **Step 4: Follow the section once** from a stopped stack (`stop`, not `down -v`). Expected: the suite passes with only the documented commands.

### Task 6: Zitadel admin, parent and family scenarios

**Files:**
- Create: `Stack/ProcessRunner.cs`, `Stack/RepositoryPaths.cs`, `Stack/ComposeStack.cs`, `Provider/ZitadelAdmin.cs`, `Scenarios/ParentTests.cs`, `Scenarios/FamilyTests.cs`
- Test: `Checks/ProcessRunnerTests.cs`

**Interfaces:**
- Produces:

```csharp
static Task<string> ProcessRunner.Run(string fileName, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken cancellationToken); // standard output
static string RepositoryPaths.Root { get; }       // walks up from AppContext.BaseDirectory to the folder with src/GameOver.slnx
internal sealed class ComposeStack                // both compose files, working directory = repository root
{
    Task Stop(string service, CancellationToken cancellationToken);
    Task Start(string service, CancellationToken cancellationToken);
    Task<string> ReadFile(string service, string path, CancellationToken cancellationToken); // docker compose cp to a temporary file, always deleted
}
internal enum EmailState { Verified, Unverified }
internal sealed class ZitadelAdmin                // (HttpClient http, Uri authority, string token)
{
    Task SetEmail(string userId, string email, EmailState state, CancellationToken cancellationToken);
    Task SetFirstName(string userId, string firstName, CancellationToken cancellationToken);
}
static Task<ZitadelAdmin> E2EStack.Admin(CancellationToken cancellationToken); // created on first use
Task ParentSession.ChangeEmail(EmailState state, CancellationToken cancellationToken);  // new address, waits, sets Email
Task ParentSession.ChangeFirstName(string firstName, CancellationToken cancellationToken); // waits
```

- [ ] **Step 1: Write the failing test** `Run_ReportsNoArguments_WhenProcessFails`: run `dotnet` with the argument `no-such-command-secret`; the `InvalidOperationException` message contains `dotnet` and the exit code, and not the argument. The tool's error output may repeat an argument, so the message says only that error output exists.
- [ ] **Step 2: Implement the helpers.** `RepositoryPaths` repeats a few lines of `SourcePaths` (theming tests) and `CodeInspectionTests.FindRepositoryRoot`: test projects do not reference each other, and a shared project for one loop is not worth it. State this reason in the pull request. Endpoints: `PUT /management/v1/users/{id}/email` with `email` and `isEmailVerified`; `PUT /management/v1/users/{id}/profile` with `firstName`, `lastName` `Parent`, and `displayName`. The token is `/zitadel/admin/admin.pat` in the service `zitadel`. Both `Change...` methods poll userinfo with the current token until it shows the new value, every 500 ms for up to 30 seconds. They never call the API: it caches userinfo per token.
- [ ] **Step 3: Write `ParentTests` and `FamilyTests`.**

| Test | Asserts |
|---|---|
| `SRV_PAR_01_GetParentsMe_ReturnsNotFound_WhenParentHasNoAccount` | `404` |
| `SRV_PAR_01_PostParents_ReturnsCreated_WhenAccountIsNew` | `201`, `Location` `/api/v1/parents/me`, `emailVerified` true; `GET` gives `200` with the same ID and `emailVerified` true |
| `SRV_PAR_02_PostParents_ReturnsSameAccount_WhenAccountExists` | `200`, same ID |
| `SRV_PAR_05_PostParents_CopiesFirstName_WhenTokenHasProfileScope` | First name `Pat`: `201`, `login` `Pat`; `GET` shows `Pat` |
| `SRV_PAR_05_PostParents_UpdatesLogin_WhenFirstNameChanged` | `ChangeFirstName("Sam")`, new token: `200`, same ID, `Sam` |
| `SRV_PAR_05_PostParents_KeepsLogin_WhenTokenHasNoProfileScope` | Scopes `openid`, `email`: `200`, login unchanged |
| `SRV_FAM_01_PostFamilies_ReturnsFamilyWithOwner_WhenParentIsVerified` | `201`, `Location` `/api/v1/families/{id}`, one member `Owner` with the caller's login and email, no children; `GET` returns the same |
| `SRV_FAM_02_PostFamilies_ReturnsForbidden_WhenEmailIsUnverified` | `ChangeEmail(Unverified)` before the first API call, then `POST /parents` with the same token; `403`, `type` `email-verification-required` |
| `SRV_FAM_02_GetFamilies_ReturnsEmptyList_WhenRefusedParentVerifiesEmail` | After the refusal, `ChangeEmail(Verified)` and a new token: `200`, empty |
| `SRV_FAM_03_PostFamilies_ReturnsConflict_WhenParentHasFamily` | `409`; the list holds only the first family |
| `SRV_FAM_04_GetFamily_ReturnsNotFound_WhenParentIsOfOtherFamily` | `404` |
| `SRV_FAM_05_PostChildren_ReturnsCreated_WhenProfileIsValid` | `Anna`, `fox`: `201` with the profile in the body, `Location` is the child URL; `GET` there gives the same profile |
| `SRV_FAM_05_PutChild_ReplacesProfile_WhenAvatarIsNull` | `200`, `Annie`, no avatar |
| `SRV_FAM_05_DeleteChild_RemovesChild_WhenChildExists` | `204`; `GET` gives `404`; the family lists no such child |
| `SRV_FAM_06_GetChild_ReturnsNotFound_WhenParentIsOfOtherFamily` | `404` |
| `SRV_FAM_06_PutChild_ReturnsNotFound_WhenParentIsOfOtherFamily` | `404`; the first parent reads the unchanged profile |
| `SRV_FAM_06_DeleteChild_ReturnsNotFound_WhenParentIsOfOtherFamily` | `404`; unchanged |

- [ ] **Step 4: Run** with `--filter "Name~SRV_PAR|Name~SRV_FAM"`. Expected: 17 pass.
- [ ] **Step 5: Update** `parents.md` (statuses; the API may run as the compose `api` container in every precondition) and `families.md` (statuses name the e2e tests; the introduction says the scenarios run in the server e2e suite; the integration tests stay named in the observations).

### Task 7: Pairing and device identity scenarios

**Files:**
- Create: `Devices/ExpiringPairing.cs`, `Scenarios/PairingTests.cs`, `Scenarios/PairingLimitTests.cs`, `Scenarios/DeviceIdentityTests.cs`
- Modify: `Scenarios/E2EStack.cs`

**Interfaces:**
- Produces:

```csharp
internal sealed record ExpiringPairing(SimulatedPc Pc, PairingRequestResponse Pairing)
{
    Task WaitUntilExpired(CancellationToken cancellationToken); // polls every 5 seconds from ExpiresAt until the status is not pending, at most 1 minute more
}
static ExpiringPairing E2EStack.UnconfirmedPairing { get; }     // started in SetUp when the stack is available
```

- [ ] **Step 1: Write the tests.** `PairingTests` has two owners. `PairingLimitTests` has two owners of its own; its `[OneTimeSetUp]` sends ten confirmations with unknown codes for the first and asserts ten `400`. An unknown code is 8 random letters of `BCDFGHJKLMNPQRSTVWXZ`.

| Test | Asserts |
|---|---|
| `SRV_PAIR_01_PostPairingRequests_ReturnsCodeAndExpiry_WhenKeyIsValid` | Client version `1.2.3`: `201`; code is two groups of four alphabet letters with a hyphen (Boolean assertion); expiry 10 minutes from now, within one minute; interval 5 |
| `SRV_PAIR_01_GetPairingRequest_ReturnsPending_WhenNotConfirmed` | `200`, `pending`, the expiry, interval 5, no identity |
| `SRV_PAIR_04_GetPairingRequest_ReturnsIdentity_WhenConfirmed` | `paired`; identity field names are exactly `deviceId`, `subject`, `keyId`, `tokenEndpoint`, `assertionAudience`, `scopes`, each with a value |
| `SRV_PAIR_05_GetDevicesMe_ReturnsOwnRecord_WhenDeviceIsPaired` | `200`, the paired device's ID |
| `SRV_PAIR_05_PutDevicesMeClient_ReplacesVersions_WhenVersionsAreValid` | `204`; `GET` returns the new versions |
| `SRV_PAIR_06_PostPreview_ReturnsReportedVersions_WhenCodeIsLowercaseWithSpace` | `200` with OS version, client version, start time; the poll is still `pending` |
| `SRV_PAIR_06_PostPreview_ReturnsCodeError_WhenCodeIsUnknown` | `400`, `errors` has only `userCode` |
| `SRV_PAIR_07_PostPairings_CreatesDevice_WhenCodeIsValid` | `201` with ID, name, `Windows`, versions, creation time; the poll is `paired` |
| `SRV_PAIR_07_PostPairings_ReturnsSameDevice_WhenSameParentRepeats` | `201`, same ID; the family's device list holds it once |
| `SRV_PAIR_07_PostPairings_ReturnsNotFound_WhenParentIsOfOtherFamily` | Second owner with the first family's ID: `404` |
| `SRV_PAIR_08_PostPairings_ReturnsSameError_WhenCodeIsUnusable` | Unknown, expired, confirmed by the other owner in their family, and malformed (`ABC`): each `400`, bodies equal without `traceId`, error on `userCode`. `[CancelAfter(900000)]`; get the parent token after the wait |
| `SRV_PAIR_10_PostPairings_ReturnsTooManyRequests_WhenTenAttemptsFailed` | A valid code gives `429` with `Retry-After`; the PC's poll is still `pending` |
| `SRV_PAIR_10_PostPreview_ReturnsVersions_WhenAnotherParentIsLimited` | The second owner gets `200` |
| `SRV_DID_01_PostToken_ReturnsDeviceToken_WhenAssertionIsSignedByPairedKey` | Through `RequestTokenWhenReady`: `200`, `access_token`, no `refresh_token`; `sub` is the subject; `aud` contains the project ID; `urn:zitadel:iam:user:metadata` is an object whose `family_id` is the base64 of the family ID |
| `SRV_DID_02_PostToken_ReturnsNoToken_WhenAssertionIsSignedByAnotherKey` | Arrange: the own key gets a token, so the identity is usable. Then the same identity with a newly generated key: not `200`, no `access_token` |

- [ ] **Step 2: Implement `ExpiringPairing`** and start it in `E2EStack.SetUp`.
- [ ] **Step 3: Run** with `--filter "Name~SRV_PAIR|Name~SRV_DID"`. Expected: 15 pass, with one wait of up to 10 minutes.
- [ ] **Step 4: Update** `device-pairing.md` and `device-identities.md`:
  - Statuses. `SRV-DID-03` and `SRV-DID-04` become `Planned: E04-F04`.
  - `SRV-PAIR-07` loses the second parent of the same family. New `SRV-PAIR-11` "A second parent of the family gets the code error", `Status: Planned: E03-F03`, source E04-F01-S02: a second Owner or Admin of the family posts a code the first one confirmed; the response is `400` with the same `userCode` error; the family still has one device. Its observation names `PairingCodeErrorTests` as the present coverage.

### Task 8: Expiry, start limit, other client, changed email

**Files:**
- Create: `Provider/OtherClient.cs`
- Modify: `Provider/ZitadelAdmin.cs`, `Scenarios/PairingTests.cs`, `Scenarios/PairingLimitTests.cs`, `Scenarios/ParentTests.cs`

**Interfaces:**
- Produces:

```csharp
Task<OtherClient> ZitadelAdmin.CreateClient(string projectId, CancellationToken cancellationToken);
Task ZitadelAdmin.DeleteClient(string projectId, string appId, CancellationToken cancellationToken);
internal sealed class OtherClient : IAsyncDisposable // OidcClientCredentials Credentials; DisposeAsync deletes the client
```

- [ ] **Step 1: Implement `CreateClient`.** `POST /management/v1/projects/{projectId}/apps/oidc` with name `e2e-<guid>`, redirect URI `E2ESettings.RedirectUri`, code response and grant type, web app, Basic authentication, JWT access tokens, dev mode. Then request its authorization URL without following redirects every 500 ms until the provider redirects, for up to 30 seconds: a new client is not always usable at once.
- [ ] **Step 2: Write the tests.**

| Test | Asserts |
|---|---|
| `SRV_PAIR_02_GetPairingRequest_ReturnsExpired_WhenTenMinutesPassed` | After `WaitUntilExpired`: `200`, `expired`, no identity. `[CancelAfter(900000)]` |
| `SRV_PAIR_03_PostPairingRequests_ReturnsTooManyRequests_WhenStartIsTwentyFirstFromNetwork` | One PC: twenty `201`, then `429` with `Retry-After` |
| `SRV_PAR_03_PostParents_ReturnsUnauthorized_WhenTokenIsOfOtherClient` | The token's `aud` contains the project ID (Arrange); `401` |
| `SRV_PAR_03_GetParentsMe_ReturnsUnauthorized_WhenTokenIsOfOtherClient` | `401` for a parent that has an account |
| `SRV_PAR_04_PostParents_CopiesEmail_WhenAccountIsNew` | `201`; after creating a family, its member has the parent's email |
| `SRV_PAR_04_PostParents_CopiesNewEmail_WhenEmailChanged` | `ChangeEmail(Verified)`, new token: `200`, same ID; the family shows the new email |

- [ ] **Step 3: Run** with `--filter "Name~SRV_PAIR_02|Name~SRV_PAIR_03|Name~SRV_PAR_03|Name~SRV_PAR_04"`. Expected: 6 pass, and no client named `e2e-` is left in the project.
- [ ] **Step 4: Update** `parents.md`: `SRV-PAR-04` observes the email through `GET /api/v1/families/{familyId}` after the parent creates a family, and its database read and reason are removed. Statuses in both files.

### Task 9: Provider outage

**Files:**
- Create: `Stack/ProviderOutage.cs`, `Scenarios/ProviderOutageTests.cs`
- Test: `Checks/ProviderOutageTests.cs` (class `ProviderOutageCheckTests`, to keep the class names distinct)

**Interfaces:**
- Produces:

```csharp
internal sealed class ProviderOutage : IAsyncDisposable
{
    static Task<ProviderOutage> Begin(Func<CancellationToken, Task> stop, Func<CancellationToken, Task> start, CancellationToken cancellationToken);
    Task End();                                   // start, once; also called by DisposeAsync
}
static Task<ProviderOutage> E2EStack.StopProvider(CancellationToken cancellationToken); // compose stop and start of zitadel; start waits for discovery
```

- [ ] **Step 1: Write the failing tests.**

```csharp
DisposeAsync_StartsProvider_WhenTestTokenIsCancelled   // the token passed to start is not cancelled
Begin_StartsProvider_WhenStopFails                     // stop throws: start ran, the exception is rethrown
DisposeAsync_StartsProviderOnce_WhenOutageEnded
```

- [ ] **Step 2: Implement.** `End` uses its own two-minute limit, never the test's token. The start delegate runs `ComposeStack.Start("zitadel")`, then polls the discovery document every second until it answers `200`.
- [ ] **Step 3: Write the scenario tests**, each with `[CancelAfter(420000)]`, an owner that has already called the API, and the parent token taken before the stop. Each confirmation takes 22 to 26 seconds. The third may take twice as long, because the API then also tries to deactivate the identity. The default `HttpClient` timeout of 100 seconds covers it.

| Test | Asserts |
|---|---|
| `SRV_PAIR_09_PostPairings_ReturnsServiceUnavailable_WhenProviderIsDown` | `503`, `remainingAttempts` 2; the poll is `pending` |
| `SRV_PAIR_09_PostPairings_ReturnsCreated_WhenProviderRecovers` | Arrange: one failed confirmation, then `End`. `201`; the poll is `paired` |
| `SRV_PAIR_09_PostPairings_EndsPairing_WhenProviderFailsThirdTime` | Arrange: two failed confirmations, 2 and 1 remaining. `503`, `remainingAttempts` 0; the poll is `expired` |
| `SRV_PAIR_09_PostPairings_ReturnsCodeError_WhenAttemptsAreUsedUp` | Arrange: three failed confirmations. `400` with the error on `userCode` |

- [ ] **Step 4: Run** with `--filter "Name~SRV_PAIR_09"`, then `docker compose ... ps`. Expected: 4 pass and `zitadel` is running. The third failure was not observed during the design: if it differs from the scenario, first rule out another session starting Zitadel (`docker events`), then ask on the channel. Do not adapt the scenario.
- [ ] **Step 5: Run the whole suite.** Expected: sign-in scenarios also pass after an outage. Update the status of `SRV-PAIR-09`.

### Task 10: Bootstrap idempotence

**Files:**
- Create: `Provider/Bootstrap.cs`, `Provider/BootstrapOutput.cs`, `Provider/UserSecretsSnapshot.cs`, `Scenarios/BootstrapTests.cs`
- Modify: `Provider/ZitadelAdmin.cs`
- Test: `Checks/BootstrapOutputTests.cs`, `Checks/UserSecretsSnapshotTests.cs`

**Interfaces:**
- Produces:

```csharp
static Task<string> Bootstrap.Apply(CancellationToken cancellationToken); // dotnet run ../deploy/compose/scripts/zitadel-bootstrap.cs -- apply, from src/
static IReadOnlyList<string> BootstrapOutput.FindChanges(string output);   // every non-empty line that does not end with ": unchanged"
internal sealed class UserSecretsSnapshot          // values of gameover-host and gameover-web-host, read with AddUserSecrets
{
    static UserSecretsSnapshot Read();
    string? Get(string key);
    IReadOnlyList<string> FindChangedKeys(UserSecretsSnapshot other);      // key names only; added and removed keys count
}
internal sealed record ProviderObjects(int Projects, int WebPanels, int ApiUsers, int ApiKeys, int MailProviders);
Task<ProviderObjects> ZitadelAdmin.CountBootstrapObjects(CancellationToken cancellationToken);
```

- [ ] **Step 1: Write the failing helper tests.**

```csharp
FindChanges_ReturnsEmpty_WhenEveryLineIsUnchanged
FindChanges_ReturnsLine_WhenObjectWasUpdated           // "lockout: updated"
FindChangedKeys_ReturnsKeyWithoutValue_WhenValueDiffers // the result is ["Oidc:ClientSecret"]
FindChangedKeys_ReturnsKey_WhenKeyWasRemoved
```

- [ ] **Step 2: Implement.** Search endpoints and name queries are those of `zitadel-bootstrap.cs` (`Project`, `WebPanel`, `ApiServiceAccount`, `Smtp`). If the nested `dotnet run` picks up MSBuild variables of the test run, remove exactly the ones that break it from the child environment, and say why in a comment.
- [ ] **Step 3: Write** `SRV_IDP_04_Apply_ChangesNothing_WhenBootstrapWasApplied`. Arrange: `Apply` once, then a snapshot. Act: `Apply`. Assert: the output is not empty and has no changes; `ProviderObjects(1, 1, 1, 1, 1)`; no changed secret keys; `IdentityProvider:ParentClientId` equals `Oidc:ClientId` (Boolean assertion).
- [ ] **Step 4: Run** with `--filter "Name~SRV_IDP_04"`. Expected: pass. Update its status.

### Task 11: Catalog, backlog, and final verification

**Files:**
- Modify: `docs/architecture/decisions/0014-clean-architecture-modules.md`, `docs/operations/test-scenarios/e2e/README.md`, `docs/backlog/epics/E15-e2e-scenarios.md`, `docs/backlog/epics/E04-devices.md`, `docs/backlog/epics/E03-family.md`, `.agents/rules/tests.md`, `AGENTS.md`

- [ ] **Step 1: Catalog README.** `Planned:` may name a feature while no story exists; `Automated:` may list several tests; the environment is the dev compose with the e2e overlay, including Zitadel, and the suite runs nightly.
- [ ] **Step 2: E15.** Story status `Done` and notes with the decisions that last: overlay instead of a second stack, one project because of password pacing, real 10-minute expiry, no database read, exceptions `SRV-DID-03`, `SRV-DID-04`, `SRV-PAIR-11`. The database criterion becomes "No scenario reads the database; the first one that needs it adds one read-only helper." The compose criterion and the E15-F02 row name Zitadel and the overlay. The last E15-F03-S01 criterion becomes "The suite runs in the same workflow as the server e2e suite, on a schedule and on manual dispatch."
- [ ] **Step 3: Notes on E04-F04 and E03-F03:** the feature automates its waiting scenarios.
- [ ] **Step 4: Solution filters.** ADR-0014, "Solution filters": `server.slnf` leaves out `GameOver.Server.E2ETests`, because the backend loop must not write into the dev database or stop the shared Zitadel; the project stays in `linux.slnf`, so CI compiles it. `AGENTS.md` (Commands) and `local-development.md` warn that `dotnet test --solution linux.slnf` also runs the e2e suite when the dev stack with the `api` profile is up.
- [ ] **Step 5: Compare the catalog with the tests.** Every name after `Automated:` exists in the project, every `SRV_` test is named in the catalog, no server scenario is `Manual`, and exactly three are `Planned` (`SRV-DID-03`, `SRV-DID-04`, `SRV-PAIR-11`). Result: 40 automated scenarios.
- [ ] **Step 6: Run everything** from `src/`: `dotnet build linux.slnf`, `dotnet test --solution server.slnf`, architecture tests, `dotnet csharpier check .`, the inspection gate, and the whole suite twice in a row. Expected: all pass, and the second run does not depend on data of the first. Write the measured run time into `local-development.md`.
- [ ] **Step 7: Prepare the proof of the workflow** (approved by the owner). A schedule or manual start works only after the merge. As the last commit of the branch, on its own, add `pull_request: branches: [main]` to `e2e.yml` with the subject `test: Run the e2e workflow on this pull request`. Report to the owner that the pull request needs a green `Server e2e` run and that this commit must then be reverted before the merge. The developer does not push.

---
paths: "src/tests/**"
globs:
  - "src/tests/**"
---

# Tests

## Choosing the test level

Prefer unit tests. Integration tests start the host, need Docker, and point less precisely at the cause of a failure. Decide each test on its merits; the lists below are a floor and a default, not a quota.

Before writing an integration test, ask whether a unit test can observe the same behavior: domain invariants and normalization, handler branches, every variant of a validation, mapping, logic that can be called directly with substitutes. If it can, write the unit test. Do not repeat at the integration level a variant that a unit test already covers, unless the wiring differs for it.

Never skip the integration minimum. Every endpoint or feature has integration tests for:

- at least one success scenario through HTTP and the real database;
- each error type it returns, mapped to its status code once (not every cause of that error);
- the security checks `backend.md` requires: authorization policy, `CrossFamily` for family-scoped endpoints, rate limits, no personal data in logs;
- behavior that exists only with real PostgreSQL or the running host: specifications and queries, constraints and unique violations, concurrency tokens, query filters, transactions and advisory locks, migrations, service registration and startup options validation.

Every endpoint that receives or returns personal data (names, emails, SIDs), `GET` included, has a test that the data does not reach the logs.

Add more integration tests when your judgment says the risk is in the wiring, for example several success shapes that serialize differently.

Exception: tests of `GameOver.Windows.Infrastructure` and `GameOver.Windows.Service` classes stay in `GameOver.Windows.IntegrationTests` even when a unit test could observe the behavior, because those projects target `net11.0-windows` and `GameOver.Windows.UnitTests` stays cross-platform ([ADR-0014](../../docs/architecture/decisions/0014-clean-architecture-modules.md), Windows client).

## Shared test infrastructure

Shared test code that already exists. Extend it instead of writing a parallel copy (workflow, Before coding, step 5). Paths are relative to `src/tests/`.

## Host integration tests (`integration/GameOver.Host.IntegrationTests/`)

- `GameOverFactory`: the running API host; takes a connection string and an `Action<IServiceCollection>` for test services.
- `PostgresFixture` (one container per run), `Migrations/MigratedDatabase` (a fresh database with every module's migrations), `Migrations/DatabaseInspector` (creates databases, reads migration state; `WaitUntilBlocked(connectionString, count, cancellationToken)` waits until that many backends of the database wait for a lock), `Migrations/HostProcess` (runs the built host as a process).
- `CleanupJobs.Run(services, name)`: runs one registered `ICleanupJob` in a scope of its own.
- `LogCapture`: text of a `FakeLogRecord` (message, values, exception, scopes) and its category check. Use it for every "no personal data in logs" assertion.
- `RateLimiting/RateLimitTestHost`: probe endpoint with a per-network rate limit and configurable remote address and settings for rate limiting and trusted proxy tests; `PermitLimit` and static `FillQuota(send)` sends exactly the permitted requests and expects `200`. `RateLimiting/RemoteAddressStartupFilter` sets the remote address from the `X-Test-Remote-Ip` header for any host.
- Token test hosts: `Identity/TokenTestHost` (abstract base: database, `TestIssuer`, fake logging, probe endpoints, `UseToken`, `Send` (one request with its own bearer token, disposes the request, leaves the default headers alone), `ClearLogs`, `Logs`, `LogTexts`, the `/test/parent-only` and `/test/verified-parent-only` probes (`TokenTestHost.VerifiedParentOnly`, `MapVerifiedParentOnly`; the policy tests in `Identity/Parents/VerifiedParentPolicyTests`), and `Pair`, `Unpair`, `CreateParent`, `CreateDevice(familyId, existingId)` (optionally for an existing device ID) to create callers with valid tokens). `Identity/Parents/ParentTokenTestHost` and `Identity/Devices/DeviceTokenTestHost` derive from it and add only their services and probes. A host for another token kind derives from it too. `ProbeStartupFilter` maps test endpoints behind routing, authorization, and rate limiting for any host.
- `ParentTokenTestHost.Create(configure: ...)` applies extra test registrations after the parent test host's own configuration.
- Identity provider stand-ins: `Identity/Parents/TestIssuer` (signs tokens, serves discovery and keys; `TokenShape` varies claims), `IdentityProviderTestServices.UseIdentityProviderHandler`, `ProviderResponses`; `Identity/Devices/FakeMachineIdentityProvider` (in-memory `IMachineIdentities`, owns the device subject format; `FailNextCreates` and `FailNextDeactivates` make the next calls fail, `BeforeCreate` runs a callback at the start of a create to change state during the provider call), `Identity/Devices/ZitadelFake` (Zitadel HTTP endpoints for adapter tests).
- Area database helpers: `Identity/Parents/ParentDatabase` (direct SQL reads and races on `identity.parents`), `Families/FamilyMemberDatabase` (static `Add` and `Remove` of memberships in `families.family_members`; `Add` first inserts the family row into `families.families` too, idempotently, so `CrossFamily` keeps working without a prior `POST /families`).
- `Devices/RegisteredDevices.Register(host, familyId)` creates a family-scoped Device and its matching identity and token; `Create(familyId)` and `Save(services, device)` build and store a Device without a token, `CreateAndSave(services, familyId)` does both.
- `Devices/PairingTestHost` (a `TokenTestHost`) starts the API with a fake clock and Kestrel (so the request body limit applies), takes `MaxPending`, creates valid pairing requests, sends starts from chosen network addresses, and counts pairing rows. Its static `ReadBody` (reads a `201` start response) and `AssertRateLimit` (`429` with `Retry-After`) serve every pairing test class. `Devices/PairingApi` holds the parent requests (preview, confirm), `Start` from a network of its own, `UseVerifiedParents` (creating a family needs a verified email), and reads of the stored pairing; `PairingAttemptLimits` takes its limits through the constructor so unit tests use small values.
- `Devices/StoredPairings` builds a `PairingRequest` (`Create(code, startedAt)`, optionally with OS and client version, `Claimed(code, claimedAt)`, optionally with OS version, client version, and device name, `Abandoned(code, abandonedAt)`, `PublicKey`) and stores pairings through the Devices data layer (`Save(services, params pairings)`, `Commit(scope)`) for tests that need rows without calling the API; `DropTable(connectionString)` drops the pairings table to make every query on it fail.
- `Devices/ConfirmedPairings` claims a pairing the way S02 does (`PairingRequest.Claim`, then `Complete`, saved through the Devices data layer) and creates its fake provider identity, or completes it without an identity; `Claim` leaves a claimed pairing open; `Find` reads the identity. It does not create a device registry row.
- `Devices/StoredAccounts` builds a `DeviceAccount` (`Create(device, sid, name, isAdmin)`), stores accounts through the Devices data layer (`Save(services, accounts)`, one scope per family), reads every row of a device, removed ones too (`List(services, familyId, deviceId)`), holds the report lock of a device until the returned scope is disposed (`Lock(services, familyId, deviceId)`), and deletes an account in that scope, which commits and releases the lock (`Delete(scope, account)`). `Devices/AccountApi` holds the paths of the account endpoints and builds report requests (`Account`, `Report`, `ReportRequest`).
- Family scope: `Families/FamilyScopeTestHost` (token host with a scoped test `DbContext` and probe endpoints behind the family scope middleware) and `Families/CrossFamily` (request helpers that call an endpoint as a member of another family and as a device of another family and assert `404`). `CrossFamily.CreateMemberParent(familyId)` creates a parent that is a member of that family. Every family-scoped endpoint test uses `CrossFamily`.
- `Families/StoredOutbox`: direct SQL on `families.outbox_messages`, by family: `Add` stores a `ChildProfileRemoved` that was never delivered (a simulated crash), `Count`, `FailedAttempts`, and `MakeOlder` (so `CleanupJobs.Run(services, "families-outbox")` picks the row up).
- `Families/FamilyApi`: `CreateFamily(host)` creates a new owner and family through the API and returns the owner and family ID. `CreateChild(host, owner, familyId)` adds a child profile through the API, `PostChild` builds that request. Use `PostFamily`, `CreateRequest`, `GetRequest`, and `Read<T>` for individual requests and responses.

## Panel host tests

In `integration/GameOver.Web.Host.IntegrationTests/` (no Docker):

- `PanelTestHost`: the panel host on Kestrel with a `FakeProvider` and a `StubApi` of its own. `Start(settings, keys, clock)`, `NewBrowser(cookies)`, `SignedInBrowser(accessTokenLifetime)`, `Logs`, and `AssertLogsArePrivate(browser)`: every flow with tokens or personal data has one test that calls it. Two hosts with the same data protection keys accept each other's cookies.
- `PanelHostFactory`: the host alone with valid default settings, for tests without a sign-in; `omit` leaves one setting out.
- `PanelBrowser`: a browser at the panel's origin that keeps `Secure` cookies over http and follows no redirect itself. `Get` and `Send` add the CSRF header, `Navigate` and `SendAsIs` do not; `SignIn`, `StartSignIn`, `SignOut(origin)`, `CreateSocket(origin)`.
- `Provider/FakeProvider`: an OpenID Connect provider with PKCE, one-time refresh tokens, revocation, and end session. `Failure`, `DiscoveryAvailable`, `HoldRenewals`, `AccessTokenLifetime`, and `TokenPadding` change its behavior; `Renewals`, `Revocations`, and `BackchannelCalls` record what the host sent.
- `Forwarding/StubApi`: the API behind the host; records requests, `Respond` scripts the answer, `/hubs/echo` echoes a WebSocket message.
- `Sessions/SessionTickets`: decrypts the browser's session cookie (`Read`, `Subject`, `Token`), or builds one from a ticket. `PanelBrowser.AssertSignedIn` asks the host for the parent.
- `LogCapture` and `ProbeStartupFilter`: copies of the API host's helpers, because the web tests reference no server test code (ADR-0016).

In `unit/GameOver.Web.Host.UnitTests/`: `Sessions/TokenStoreFixture` (a `SessionTokenStore` with a substituted provider and a clock) and `Provider/ScriptedProvider` (`ProviderTokenClient` over a scripted HTTP handler, with signed ID tokens and `IdTokenDefect`).

## E2E tests (`e2e/GameOver.Server.E2ETests/`)

- `E2EStack`: shared HTTP, browser, settings, OIDC, Mailpit, API client, and pacing setup; `Require` skips a test without `E2E_RUN=true` or without a stack, or fails it when `GITHUB_ACTIONS` is `true` (decided by `StackRequirement`).
- `StackProbe`: checks required settings and the reachability of the provider, Mailpit, and the API before browser setup.
- `FamilyApiTest` (an `ApiTest` with one family, `Owner`) and `TwoFamiliesApiTest` (adds `OtherOwner`): bases of the fixtures that share families; `Get`, `Post`, `Put`, and `Delete` of `ApiTest` send with a parent's token.
- `ApiTest`: base of the API scenarios; creates and disposes callers: `NewParent` (signed up, no Game Over account), `NewParentAccount`, `NewOwner` (with a family), `NewPc`, `Pair` (a paired PC of an owner). A sign-up costs a password step, so share a parent within a fixture when its tests do not change it.
- `FamilySetup`: arrange steps through the API (`CreateParentAccount`, `CreateFamily`, `AddChild`) and the pairing calls `Confirm` and `Preview`, which return the reply. Never repeat a failed confirmation: each failure uses one of three attempts.
- `Api/ApiClient`, `ApiRequest`, `ApiReply`, `ApiPaths`: one HTTP exchange with the API; `ApiReply.Read<T>` fails on a missing field, `Require` throws on another status without printing the body. `Api/Models` repeats only the response fields the tests read, because the project references no product project.
- `Parents/ParentSession`: a signed-up parent with its open browser session; `AccessToken` renews an old token, `RenewAccessToken` and `NewAccessToken` (another client or scopes) sign in without a password step.
- `ParentSession.ChangeEmail` and `ChangeFirstName` change the user at the provider and wait until its userinfo shows it. The API caches userinfo for the lifetime of a token, so change the user before the first API call or renew the token after it.
- `Provider/ZitadelAdmin` (from `E2EStack.Admin`): management calls with the bootstrap token, which passes through a temporary file that is deleted at once. `Stack/ComposeStack`: stops, starts, and reads files of a compose service. `Stack/ProcessRunner`: runs a tool and never reports its arguments or error output.
- `Devices/SimulatedPc`: key pair and own network address of a PC; starts and polls a pairing (`PollStatus`, `ReadIdentity`), requests provider tokens (`RequestTokenWhenReady` waits for a new key), and keeps its device token. `DeviceAssertion` builds the assertion, `AccessTokenClaims` decodes a token and its audiences, `UserCodes` makes a code that no PC started.
- `E2EStack.UnconfirmedPairing` (an `ExpiringPairing`): started with the run, so its real 10 minutes pass while other tests run; `WaitUntilExpired` waits for the rest. Never confirm it, and give a test that waits `[CancelAfter(900_000)]`.
- `E2EStack.StopProvider`: returns a `ProviderOutage` that starts Zitadel again on `End` or dispose, also after a failed test. Renew the parent token and call the API once with it before the stop, because neither works without the provider.
- `ZitadelAdmin.CreateClient`: a `SecondOidcApp` in the project, deleted on dispose. `CountBootstrapObjects`, `Bootstrap`, `BootstrapOutput`, and `UserSecretsSnapshot` serve the bootstrap scenario; a snapshot reports changed keys, never values.
- `Stack/Polling.Until`: repeats a check until it passes or the time is up. `Scenarios/Cleanup.DisposeAll` disposes every item and reports all failures together. `Stack/RepositoryPaths`: the repository root and the `src/` folder.
- A record that holds a secret or an email overrides `ToString`.
- Never print a token, pairing code, key, or email: compare such values as Booleans with a neutral message.
- `IdentityProviderTest`: `SetUp` opens a default `BrowserSession` behind `Login` and `Redirects`; `NewSession` creates extra `BrowserSession` instances, and every session is disposed at teardown.
- `BrowserSession`: one browser context with its `RedirectCapture` and `LoginV2`; `StartSignIn` opens an authorization and enters the login name; `CompleteSignIn` submits the account password and returns the authorization code; `AssertNoAuthorizationCode` and `AssertSignInStopped` check that a sign-in did not complete.
- `RedirectCapture`: records browser and server-side redirects once, matches repeated authorizations by state, and captures post-logout redirects; `CodeTimeout` is the wait for the authorization code.
- `LoginV2`: drives registration, sign-in, password reset, account selection, page snapshots, the emailed-code page wait (a timeout names the shown page), `TryRegister` for a registration that may end in an error, the refused-password check, and navigation to the client origin.
- `Accounts`: signs up verified parents (`SignUp` also returns an access token) and registers unverified parents through Login V2 and Mailpit; when Login V2 creates the user but fails to open a session, it signs in instead; `Password` is the shared account password.
- `OidcClient`: discovers endpoints, builds PKCE requests (also for another client and other scopes), exchanges codes, and calls userinfo.
- `Mailpit`: polls for recipient-specific messages, waits for messages beyond a known count, and extracts emailed codes.
- `PasswordPacer`: spaces password submissions across the run.
- `E2ESettings`: reads required client settings and endpoint overrides; `IsClientUrl` tells whether a URL is on the client origin.

## Other test projects

- `integration/GameOver.BuildingBlocks.IntegrationTests/`: `DataTestBase` (`CreateScope(params Guid[] familyIds)` for a parent, `CreateScopeWithoutFamilies()`, `CreateDeviceScope(params Guid[] familyIds)`, `CreateSystemScope(params Guid[] familyIds)`, `CreateAnonymousScope()`; override `ConfigureServices` to add registrations; `Seed` writes through a scope of the items' families; static `Context(scope)` returns the test `DbContext` and `Save(scope)` saves the module's unit of work) and `TestModel/` (test `DbContext`s, entities, specifications, event handler, and `CommandProbe`, an EF command interceptor that records or holds commands) for building block persistence tests. `Outbox/OutboxTestBase` derives from it: it declares `ItemArchived` (with a recording handler that `Outbox.FailHandler` makes fail) and `ItemRestored` (no handler), and has `Archive`, `StoreFailedEvent`, `Deliver`, and `Messages`.
- `integration/GameOver.Windows.IntegrationTests/Hosting/ServiceHostFolders`: temporary content and data roots for the service host, an agent path that does not exist (a host test must never start or end an agent installed on the PC), settings file writers (`WriteAppSettings`, `WriteEnvironmentSettings`, `WriteMachineSettings`), and `LogsFolder`; it creates the data root and clears SQLite connection pools on dispose. Tests that apply the protected ACL carry `[Category("Elevated")]` and call `Support/Elevation` (inconclusive without elevation, a failure when `GITHUB_ACTIONS` is `true`). Other helpers in `Support/`: `Links` (junctions, also under a basic-user token), `Owners` (foreign owner, denied read of the permissions, SDDL of a folder), `TempFolder` (`CreateFolderWithFile(name)` creates a folder holding one file named `<name>.txt`). Its default `appsettings.json` sets `Server:BaseUrl` to `UnreachableServer`, a closed loopback port, so a started host never reaches a real server; `WriteAppSettings("{}", token)` removes the value.
- `integration/GameOver.Windows.IntegrationTests/Support/LocalDatabase`: migrates a local database the way the service does at start (`Migrate(dataRoot, cancellationToken)`) and runs single statements against it (`Scalar(sql, cancellationToken)`, `Execute(sql, cancellationToken)`, `DatabasePath`); `DisposeAsync` disposes the provider and clears SQLite connection pools.
- `integration/GameOver.Windows.IntegrationTests/Server/StubServerHandler`: scripted `HttpMessageHandler` (`RespondWith`, `Throw`, `Hang`) that records request URIs and operation names; replace the primary handler of the `server` client with it. `Http/FakeApiClient` is an `IApiClient` that returns one fixed `ApiResponse` and records requests; adapter tests use it instead of the handler. Deliberately not shared with `unit/GameOver.BuildingBlocks.UnitTests/Http/StubHandler`: the Windows client project is self-contained and does not reference server test code (ADR-0014, Windows client).
- `integration/GameOver.Windows.IntegrationTests/Hosting/FakeServiceConnection`: an `IServiceConnection` without a service control manager; `Calls` records the called methods in order (tests add their own entries), `ConnectFailure` makes `Connect` fail, `RequestStop()` and `ChangeSession()` act as Windows. `Hosting/StartupFiles`: a substituted `IFileSystem` whose data root is a verified directory, for `ServiceStartup.CreateHost` without elevation (`Files`, `LockFile`, `UseSecurity(security)`).
- `integration/GameOver.Windows.IntegrationTests/Hosting/ProcessVariable`: sets a process environment variable and restores it on dispose.
- `unit/GameOver.Windows.UnitTests/Sessions/`: `TestSessions` (child A and child B readings with their SIDs, `Unread` for a session whose user cannot be read) and `TrackerFixture` (a `SessionTracker` and its `SessionReader` over a substituted `IWindowsSessions`, with a fake logger; `Set(readings)`, `SetWithUnread(unread, readings)`, and `Fail(win32Error)` set the next result, `SetHeld(hold, reading)` runs `hold` inside the read, and `Read(readings)` sets the readings, refreshes, and returns the state).
- `unit/GameOver.Windows.UnitTests/Agents/`: `SupervisorFixture` (an `AgentSupervisor` with the real `SessionAgentFactory` and `RestartBackoff` over a `TrackerFixture` and the two fakes; `Start`, `Stop`, `Cancel`, `WaitForStart(sessionId)`, `PassDelay()` lets the next delay pass and returns its seconds), `FakeAgentProcesses` (also the `ILeftoverAgents` of the fixture; records `Calls` and `Starts`; `Fail`, `Throw`, and `Recover` script the next starts of a session) with `FakeAgentProcess` (`Exit`, `IgnoreTerminate`, `IsTerminated`, `IsDisposed`), and `RecordingTimeProvider` (a `FakeTimeProvider` whose `WaitForDelay` returns the next due time after its timer exists, so advancing the clock has no race).
- `unit/GameOver.Windows.UnitTests/Support/LogTexts`: every text of a `FakeLogRecord`, for "no SID in logs" assertions.
- `integration/GameOver.Windows.IntegrationTests/Agents/TestAgent`: a running copy of `cmd.exe` in a given folder as a harmless agent process.
- `unit/GameOver.Families.UnitTests/Callers/`: `CallerResolverTests` and `FamilyScopeMiddlewareTests` (resolver and middleware behavior with substitutes).
- `unit/GameOver.BuildingBlocks.UnitTests/Outbox/UnreachableOutbox`: modules over a database that refuses connections (`Services()`, `NoteDbContext` with an outbox, `NoOutboxDbContext` without one), for tests that need a module context without a database.
- `unit/GameOver.BuildingBlocks.UnitTests/Http/StubHandler`: scripted `HttpMessageHandler` (respond, throw, custom behavior) that records requests.
- `unit/GameOver.Identity.UnitTests/Devices/`: `FakeMachineIdentities` (fails once before a chosen step, for retry tests), `InMemoryDeviceIdentities` (rows visible after `Commit`), `TestKeys` (RSA PEM keys).
- `unit/GameOver.Shared.Policy.UnitTests/Limits/DailyLimitInputBuilder`: builds a `DailyLimitInput` (defaults in the class comment) and evaluates it; `Laptop` and `Desktop` are fixed PC IDs.
- `unit/GameOver.Shared.Theming.UnitTests/`: `SourcePaths`, `Themes/RepositoryThemes`, `Themes/ThemeJsonBuilder`.

## Keeping this file current

- A PR that adds a reusable test helper, fake, or host, or moves one, updates this list in the same change. Test-local private helpers do not belong here.

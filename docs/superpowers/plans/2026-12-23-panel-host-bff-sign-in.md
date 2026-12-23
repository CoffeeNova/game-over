# Panel host with BFF sign-in Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

Story: E09-F11-S01
Communication: branch `comm/e09-f11-s01`, file `communication.md`, script `.agents/scripts/story-comm.sh`. The channel is local to this PC: use the `comm` function from the spec, section Communication, instead of calling the script directly.

**Goal:** `GameOver.Web.Host` serves the parent panel, signs parents in with the identity provider, keeps and renews their tokens in an encrypted cookie, and forwards `/api` and `/hubs` to the API.

**Architecture:** An ASP.NET Core host with the `OpenIdConnect` and `Cookie` handlers and YARP direct forwarding. A singleton session store shares one token renewal between parallel requests and remembers ended sessions; the cookie events ask it for the newest tokens on every request that needs a session. CSRF checks run on endpoint metadata before authentication.

**Tech Stack:** .NET 11, `Microsoft.AspNetCore.Authentication.OpenIdConnect` 11.0.1, `Yarp.ReverseProxy` 2.3.0, NUnit, Shouldly, NSubstitute, `FakeTimeProvider`.

**Spec:** `docs/superpowers/specs/2026-12-23-panel-host-bff-sign-in-design.md`. Read it completely first: this plan does not repeat its tables.

## Global Constraints

- Run every `dotnet` command from `src/`. Before writing C#, read `.agents/rules/csharp.md`, `csharp-style.md`, `tests.md`, `web.md`; for the bootstrap script also `deploy.md`.
- The host references only `GameOver.Web.Panel` and `GameOver.Shared.Contracts`. No Zitadel name in code: provider-specific values come from configuration.
- Everything Blazor-specific in the host is in the folder `PanelFiles` and the panel project reference.
- Every service is registered and injected through an interface. Exception: the cookie events class set through `EventsType`.
- No token, code, cookie, name, email, or `sub` in any log. Log the OAuth `error` code, never `error_description` or a response body.
- Error records do not implement `IError` and provider calls do not use `ApiClient`: both live in server projects the host must not reference. Task 9 records this in ADR-0013 and ADR-0016.
- Test helpers of the server (`LogCapture`, `TestIssuer`, `StubHandler`) are not referenced for the same reason. The new test projects get their own small versions; say so in `tests.md`.
- Integration tests need no Docker and no User Secrets.
- Namespaces are `GameOver.Web.Host.<Folder>`; file names equal type names.

## Review Focus

- The parent reloads the callback address after signing in: `/?signIn=failed`, and the existing session survives (Task 4, `GetSignInCallback_KeepsSession_WhenCallbackIsRepeated`).
- Tokens so large that the cookie is split into chunks: the session works and sign-out deletes every chunk (Task 8, `PostLogout_DeletesEveryChunk_WhenCookieIsSplit`).
- The host lost its encryption keys: an old cookie gives `401`, not `500` (Task 4, `GetUser_ReturnsUnauthorized_WhenCookieCannotBeDecrypted`).
- The API itself answers `401`: it reaches the panel unchanged and the session stays (Task 7, `GetApi_PassesResponseThrough_WhenApiAnswersUnauthorized`).
- The return address has a query and non-ASCII characters: it survives sign-in (Task 4, `GetLogin_ReturnsToAddress_WhenItHasQueryAndNonAsciiCharacters`).

---

### Task 1: Host project that serves the panel

**Files:**
- Create in `src/web/host/GameOver.Web.Host/`: `GameOver.Web.Host.csproj`, `Program.cs`, `PanelFiles/PanelFileEndpoints.cs`, `Properties/launchSettings.json`
- Create: `src/tests/unit/GameOver.Web.Host.UnitTests/GameOver.Web.Host.UnitTests.csproj`, `src/tests/integration/GameOver.Web.Host.IntegrationTests/GameOver.Web.Host.IntegrationTests.csproj`, `src/web.slnf`
- Modify: `src/GameOver.slnx`, `src/linux.slnf`, `src/web/panel/GameOver.Web.Panel/GameOver.Web.Panel.csproj`, `src/web/panel/GameOver.Web.Panel/wwwroot/index.html`
- Modify: `src/tests/fitness/GameOver.ArchitectureTests/Graph/ReferenceRules.cs`
- Test: `.../Graph/ReferenceRulesTests.cs`, `.../Graph/ProjectClassifierTests.cs`; create `src/tests/integration/GameOver.Web.Host.IntegrationTests/PanelHostFactory.cs`, `PanelFileTests.cs`

**Interfaces:**
- Produces:

```csharp
// PanelFiles, in an extension(IEndpointRouteBuilder endpoints) block
public void MapPanelFiles();

// Graph/ReferenceRules.cs
public static IReadOnlyList<Violation> WebReachingForbiddenProjects(ProjectGraph graph);

// Integration tests
internal sealed class PanelHostFactory : WebApplicationFactory<Program>   // on Kestrel, UseKestrel(0)
```

- [ ] **Step 1: Write failing architecture tests.** Add `Web.Panel` and `Web.Host` to `_allowlistKinds`, and a classifier case for `web/host/GameOver.Web.Host`. New cases for `DisallowedReferences_ReportsViolation_WhenReferenceIsPlanted`: from both `GameOver.Web.Panel` and `GameOver.Web.Host` to `GameOver.Shared.Policy`, `GameOver.Host`, `GameOver.Devices.Contracts`, `GameOver.BuildingBlocks.Contracts`, `GameOver.Windows.Contracts`; from `GameOver.Web.Panel` to `GameOver.Web.Host`. New tests: `WebReachingForbiddenProjects_ReturnsNone_WhenRealGraphIsLoaded`, which first asserts that the graph contains `Web.Panel` and `Web.Host` (`NothingToCheck`, like its neighbors); `WebReachingForbiddenProjects_ReportsPanelAndHost_WhenSharedContractsReferencesForbiddenProject` (planted from `GameOver.Shared.Contracts` to `GameOver.Shared.Policy`, and to `GameOver.Devices.Contracts`; both web projects are reported and the detail names the planted target).
- [ ] **Step 2: Run** `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: build fails, `WebReachingForbiddenProjects` is unknown.
- [ ] **Step 3: Create the projects.** Host: `Microsoft.NET.Sdk.Web`, `UserSecretsId` `gameover-web-host`, `InternalsVisibleTo` both test projects, `stbychkov.AutoLoggerMessage` with the `PrivateAssets` value from `csharp-style.md`, Logging. Integration tests reference `Microsoft.AspNetCore.Mvc.Testing`, `Microsoft.Extensions.Diagnostics.Testing`, `Microsoft.Extensions.TimeProvider.Testing`; unit tests the latter two. Add all three to `GameOver.slnx` (folders `/web/host/`, `/tests/unit/`, `/tests/integration/`) and `linux.slnf`. `web.slnf` lists panel, host, `GameOver.Web.Panel.UnitTests`, both new test projects, `GameOver.Shared.Contracts`, `GameOver.Shared.Theming`. Launch profile `GameOver.Web.Host`: `http://localhost:5090`, `ASPNETCORE_ENVIRONMENT` `Development`, no browser.
- [ ] **Step 4: Implement the reference rules.** `Web.Panel` may reference `Shared.Contracts` and `Shared.Theming`; `Web.Host` may reference `Web.Panel` and `Shared.Contracts`; any other web project nothing. `WebReachingForbiddenProjects` walks `ReferenceClosure` like `SharedReachingOutward` and reports server kinds (`HostKind`, `BuildingBlockKind`, `ModuleLayerKind`) and `SharedKind { Name: "Policy" }`.
- [ ] **Step 5: Run** the architecture tests. Expected: PASS.
- [ ] **Step 6: Write failing panel file tests** in `PanelFileTests`:
  - `GetPage_ReturnsIndex_WhenPathHasNoExtension` (`/`, `/index.html`, `/family/children`): `200`, `text/html`, body contains `<div id="app">`, `Cache-Control` `no-cache`.
  - `GetPage_ReferencesExistingScript_WhenIndexIsServed`: the body contains no `#[`; the `src` of its script answers `200`.
  - `GetFile_ReturnsNotFound_WhenFileIsMissing` (`/missing.js`, `/_framework/missing.js`).
- [ ] **Step 7: Run** `dotnet test --project tests/integration/GameOver.Web.Host.IntegrationTests/GameOver.Web.Host.IntegrationTests.csproj`. Expected: FAIL with `404`.
- [ ] **Step 8: Implement.** `MapPanelFiles` calls `MapStaticAssets()` and `MapFallbackToFile("index.html", ...)` with `no-cache` and `.WithOrder(int.MaxValue - 1)`: with the default order it is ambiguous with the fallback that a build (not a publish) adds to the static asset endpoints. In the panel project remove `OverrideHtmlAssetPlaceholders`; in `index.html` remove the preload link and the import map, and load `_framework/blazor.webassembly.js`.
  Outside `Development` a host started from build output serves no static assets unless `UseStaticWebAssets()` is called; the factory calls it and keeps the environment `Testing`, so User Secrets are never read. If the test process cannot find the host's static asset manifests, run these three tests against the built host as a process instead, like `HostProcess` in `GameOver.Host.IntegrationTests`.
- [ ] **Step 9: Run** both test projects and `dotnet build web.slnf`. Expected: PASS, no warnings.

### Task 2: Configuration, origin, logging, and errors

**Files:**
- Create in `src/web/host/GameOver.Web.Host/`: `Configuration/OidcOptions.cs`, `PanelOptions.cs`, `ApiOptions.cs`, one `...Validator.cs` each, `Bootstrap/WebHostBootstrap.cs`, `Bootstrap/PanelOriginMiddleware.cs`, `ErrorHandling/UnhandledExceptionHandler.cs`
- Modify: `Program.cs`, `Properties/launchSettings.json`, `PanelHostFactory.cs`
- Test: `src/tests/unit/GameOver.Web.Host.UnitTests/Configuration/OidcOptionsValidatorTests.cs`, `PanelOptionsValidatorTests.cs`, `ApiOptionsValidatorTests.cs`; `src/tests/integration/GameOver.Web.Host.IntegrationTests/ConfigurationTests.cs`, `ErrorHandlingTests.cs`

**Interfaces:**
- Produces:

```csharp
internal sealed class OidcOptions   // section "Oidc"
{ string Authority; string ClientId; string ClientSecret; string AudienceScope; bool AllowInsecureHttp; }
internal sealed class PanelOptions  // section "Panel"
{ string Origin; }
internal sealed class ApiOptions    // section "Api"
{ string BaseAddress; bool AllowInsecureHttp; }

// WebHostBootstrap
extension(WebApplicationBuilder builder) { UseConfigurationSources(); UseLoggingFilters(); }
extension(IServiceCollection services) { AddPanelHost(IConfiguration configuration); }
extension(WebApplication app) { UsePanelHost(); MapPanelHostEndpoints(); }
```

`UsePanelHost` grows in later tasks to this order: exception handler, panel origin, `no-store` for `/auth`, routing, CSRF (Task 3), authentication, authorization (Task 4), WebSockets (Task 7).

- [ ] **Step 1: Write failing validator tests.** Valid: the local values of the spec's settings table. Invalid, each expecting a failure that contains the key (`Oidc:Authority` and so on): missing and empty value of every key without a default; `Oidc:Authority` relative, `http` without `AllowInsecureHttp`; `Oidc:AudienceScope` with a space; `Panel:Origin` with a path (`https://panel.test/x`), a query, a trailing slash, `http://panel.test`; `Api:BaseAddress` with a path, `http` without `AllowInsecureHttp`. `Panel:Origin` valid with `http://localhost:5090`, `http://127.0.0.1:5090`, `https://panel.test`. No message contains the configured value of `Oidc:ClientSecret`.
- [ ] **Step 2: Write failing host tests:** `Start_Throws_WhenSettingIsMissing` (without `Oidc:ClientSecret`; the message names the key); `Start_IgnoresFiles_WhenSettingsFileExists`, modeled on `ConfigurationTests` of `GameOver.Host.IntegrationTests`; `GetProbe_ReturnsProblemWithoutDetails_WhenEndpointThrows` (`500`, problem JSON, neither exception message nor type; one Error record).
- [ ] **Step 3: Run** both projects. Expected: build fails on the missing types.
- [ ] **Step 4: Implement.** Validators are `IValidateOptions<T>` with `ValidateOnStart`. Copy `UseConfigurationSources`, `UseLoggingFilters`, and `UnhandledExceptionHandler` from `GameOver.Host` and adapt them (the spec's Constraints say why they are copied); the categories limited to Warning are `Microsoft.AspNetCore.Hosting.Diagnostics` and `Yarp.ReverseProxy.Forwarder.HttpForwarder`. `PanelOriginMiddleware` sets `Request.Scheme` and `Request.Host` from `Panel:Origin`. The launch profile gets the four non-secret local values. `PanelHostFactory` takes settings and an `Action<IServiceCollection>`, following `GameOverFactory`.
- [ ] **Step 5: Run** both projects. Expected: PASS.

### Task 3: CSRF checks

**Files:**
- Create in `src/web/host/GameOver.Web.Host/Csrf/`: `CsrfCheck.cs`, `CsrfMetadata.cs`, `CsrfEndpointExtensions.cs`, `CsrfMiddleware.cs`
- Create: `src/web/host/GameOver.Web.Host/SignIn/AuthEndpoints.cs`
- Test: `src/tests/unit/GameOver.Web.Host.UnitTests/Csrf/CsrfMiddlewareTests.cs`; `src/tests/integration/GameOver.Web.Host.IntegrationTests/Csrf/CsrfEndpointTests.cs`

**Interfaces:**
- Consumes: `PanelOptions` (Task 2)
- Produces:

```csharp
internal enum CsrfCheck { None, Header, Origin, HeaderOrWebSocketOrigin }
internal sealed record CsrfMetadata(CsrfCheck Check);
// extension on TBuilder where TBuilder : IEndpointConventionBuilder
public TBuilder RequireCsrf(CsrfCheck check);

// SignIn/AuthEndpoints.cs, extension(IEndpointRouteBuilder endpoints)
public void MapAuthEndpoints();   // here only /auth/{**rest}: 404 for every method, CsrfCheck.Header
```

- [ ] **Step 1: Write failing middleware tests** (`DefaultHttpContext` with an endpoint, origin `https://panel.test`), asserting status and whether `next` ran:
  - `Header`: `X-CSRF: 1` passes; missing, `0`, and `1` sent twice give `403`.
  - `Origin`: `https://panel.test` passes; missing, `null`, `https://evil.test`, `http://panel.test`, `https://panel.test:444`, `https://panel.test.evil.test`, and two values give `403`. A valid header without `Origin` gives `403`.
  - `HeaderOrWebSocketOrigin`: a plain request follows the `Header` rows. A WebSocket request (`Upgrade: websocket` on `GET`, and extended `CONNECT`) follows the `Origin` rows; a WebSocket request with the header but a foreign `Origin` gives `403`.
  - `None` passes. An endpoint without `CsrfMetadata` passes (files), covered by the endpoint walk below.
- [ ] **Step 2: Write failing host tests:** `Endpoints_DeclareCsrfCheck_WhenHostIsBuilt` walks `EndpointDataSource`: every endpoint has `CsrfMetadata`, except static assets (`StaticAssetDescriptor` or `FallbackMetadata`); only `/auth/login` may declare `None`. `GetAuth_ReturnsNotFound_WhenPathIsUnknown` (`/auth/unknown` with the header: `404`, no HTML). `GetAuth_ReturnsForbidden_WhenHeaderIsMissing` (problem JSON, `Cache-Control: no-store`).
- [ ] **Step 3: Run** both projects. Expected: build fails on the missing types.
- [ ] **Step 4: Implement.** The middleware runs after routing and before authentication, compares `Origin` ordinally, and writes a `403` problem without a reason.
- [ ] **Step 5: Run** both projects. Expected: PASS.

### Task 4: Sign-in, session cookie, `/auth/user`

**Files:**
- Modify: `src/Directory.Packages.props` (label `Web panel`: `Microsoft.AspNetCore.Authentication.OpenIdConnect` 11.0.1), `AuthEndpoints.cs`, `WebHostBootstrap.cs`
- Create: `src/shared/contracts/GameOver.Shared.Contracts/Panel/SignedInParentResponse.cs`
- Create in `src/web/host/GameOver.Web.Host/`: `SignIn/ReturnAddress.cs`, `SignIn/SignInEvents.cs`, `Sessions/SessionTokens.cs`, `Sessions/PanelSession.cs`, `Sessions/SessionPolicy.cs`, `Sessions/SessionCookieEvents.cs`
- Test: `src/tests/unit/GameOver.Web.Host.UnitTests/SignIn/ReturnAddressTests.cs`, `Sessions/PanelSessionTests.cs`; create in the integration project `Provider/FakeProvider.cs`, `PanelBrowser.cs`, `SignIn/SignInTests.cs`, `SignIn/SignInFailureTests.cs`, `SignIn/UserEndpointTests.cs`

**Interfaces:**
- Consumes: Tasks 2 and 3
- Produces:

```csharp
public sealed record SignedInParentResponse(string? Name);

internal static class ReturnAddress { public static string Normalize(string? value); }  // "/" when not local

internal sealed record SessionTokens(string AccessToken, string RefreshToken, string IdToken, DateTimeOffset ExpiresAt);

internal sealed record PanelSession(string Id, string Subject, SessionTokens Tokens)
{
    public static PanelSession? Read(ClaimsPrincipal principal, AuthenticationProperties properties); // null when incomplete
}
// extension(AuthenticationProperties properties): public void Store(SessionTokens tokens);
// Claims in the cookie: "sub", "given_name", "session_id".

internal static class SessionPolicy { public const string Name = "session"; }

// Integration tests
internal sealed class FakeProvider : IAsyncDisposable   // Kestrel, http://127.0.0.1:<port>
{
    TimeSpan AccessTokenLifetime; string? GivenName; int TokenPadding;        // settable, TokenPadding makes tokens longer
    ProviderFailure Failure;            // None, RefuseAuthorization, NoRefreshToken, RefuseRenewal, Unavailable, RefuseRevocation
    bool DiscoveryAvailable;
    IReadOnlyList<Uri> Authorizations; IReadOnlyList<string> Renewals; IReadOnlyList<string> Revocations; // refresh tokens
    TaskCompletionSource? HoldRenewals; // renewals wait for it when set
}
internal sealed class PanelBrowser      // own cookie jar that ignores Secure, no automatic redirects
{
    Task<HttpResponseMessage> Get(string path); Task<HttpResponseMessage> Send(HttpRequestMessage request); // adds X-CSRF: 1
    Task<HttpResponseMessage> SignIn(string returnUrl = "/");  // follows login, provider, and callback; returns the callback answer
    PanelBrowser Copy();                // same cookies, separate jar
    IReadOnlyDictionary<string, string> Cookies;
}
```

- [ ] **Step 1: Write failing unit tests.** `Normalize_ReturnsRoot_WhenAddressIsNotLocal`: `null`, empty, `https://evil.test`, `//evil.test`, `/\evil.test`, `\\evil.test`, `family`, `/a` followed by a line feed. `Normalize_ReturnsAddress_WhenItIsLocal`: `/`, `/family?tab=1#x`. `Read_ReturnsNull_WhenPartIsMissing`: each of the three claims' required ones (`sub`, `session_id`), each token, and the expiry. `Read_ReturnsStoredTokens_WhenPropertiesWereStored`.
- [ ] **Step 2: Write failing sign-in tests:**
  - `GetLogin_RedirectsToProvider_WhenHostHeaderIsForged` (`Host: evil.test`): query has `response_type=code`, `code_challenge_method=S256`, `response_mode=query` or none, `scope` exactly the set `openid profile email offline_access` plus the configured audience scope, `redirect_uri` `<Panel:Origin>/signin-oidc`.
  - `GetSignInCallback_CreatesSession_WhenProviderAccepts`: `302` to the `returnUrl`; cookie names start with `__Host-Http-gameover`; each has `Secure`, `HttpOnly`, `SameSite=Strict`, `Path=/`, no `Domain`, an expiry 14 days away (within a minute).
  - `GetSignInCallback_StoresOnlyNeededClaims_WhenProviderSendsMore` (the provider also sends email and family name): the ticket, decrypted with the host's own `TicketDataFormat`, has exactly the claims `sub`, `given_name`, `session_id` and exactly the tokens access, refresh, ID, and expiry.
  - `GetLogin_ReturnsToAddress_WhenItHasQueryAndNonAsciiCharacters`: `/family?name=Аня&x=1`, URL-encoded.
  - `GetSignInCallback_KeepsSession_WhenCallbackIsRepeated`: the same callback address again ends at `/?signIn=failed`; `/auth/user` still answers `200`.
  - `SignIn_LogsNoPersonalDataOrTokens_WhenItSucceeds`: no record contains the email, first name, `sub`, code, or any token. Port `LogCapture` from `GameOver.Host.IntegrationTests` to this project (no server reference is allowed).
- [ ] **Step 3: Write failing failure tests,** each expecting `302` to `/?signIn=failed` and `401` from `/auth/user`: provider refuses (`error=access_denied`), callback with a changed `state`, callback without parameters, discovery unavailable at `/auth/login`, token endpoint unavailable, no refresh token (also one Error record). `SignIn_LogsOnlyErrorCode_WhenProviderRefuses`: the provider sends `error=access_denied` and an `error_description` with a private text; one Warning record names the failure kind and `access_denied`, and no record contains the description.
- [ ] **Step 4: Write failing user tests:** `GetUser_ReturnsOnlyName_WhenSignedIn` (body is exactly `{"name":"Anna"}`, `no-store`); `GetUser_ReturnsNullName_WhenProviderSendsNone`; `GetUser_ReturnsUnauthorized_WhenThereIsNoSession` (problem JSON, no `Location`); `GetUser_ReturnsUnauthorized_WhenCookieIsChanged`; `GetUser_ReturnsUnauthorized_WhenCookieCannotBeDecrypted` (cookie of another host instance with its own keys).
- [ ] **Step 5: Run** both projects. Expected: build fails on the missing types.
- [ ] **Step 6: Implement.**
  - All registration is in `Bootstrap/WebHostBootstrap.cs`. Two schemes, `Cookie` and `OpenIdConnect`, and no default scheme. `SessionPolicy` names the cookie scheme and requires an authenticated user. Cookie: `SlidingExpiration = false`, 14 days, `IsPersistent = true` set by `/auth/login`. The cookie events answer a challenge with a `401` problem.
  - `OpenIdConnect`: code flow, PKCE, `ResponseMode` `query`, `SaveTokens`, userinfo, `MapInboundClaims = false`, `RequireHttpsMetadata = !AllowInsecureHttp`, a named `HttpClient` from `IHttpClientFactory` as `Backchannel`; correlation and nonce cookies `SameSite=Lax`, `Secure`.
  - Reduce principal and properties in `OnTicketReceived` and create the session ID there (`Guid.NewGuid()`). `RemoteAuthenticationHandler` ignores `Fail` in that event, so a missing refresh token calls `HandleResponse()` and redirects. `OnRemoteFailure` does the same for all other failures and logs the kind and the `error` code. The handler's own log records can carry the exception with the description: limit its category so that the log test passes.
  - A challenge throws when discovery is unavailable and `OnRemoteFailure` does not see it: `/auth/login` first loads the configuration through the handler's `ConfigurationManager` and turns its exceptions into the redirect.
- [ ] **Step 7: Run** both projects. Expected: PASS.

### Task 5: Shared renewal and ended sessions

Pure logic, no HTTP.

**Files:**
- Create in `src/web/host/GameOver.Web.Host/Sessions/`: `RenewalResult.cs`, `CurrentTokensResult.cs`, `RevocationResult.cs`, `TokenRevoked.cs`, `SessionRefusedError.cs`, `ProviderUnavailableError.cs`, `IProviderTokens.cs`, `ISessionTokens.cs`, `SessionTokenStore.cs`
- Test: `src/tests/unit/GameOver.Web.Host.UnitTests/Sessions/SessionTokenStoreTests.cs`, `SessionEndTests.cs`

**Interfaces:**
- Consumes: `SessionTokens`, `PanelSession` (Task 4)
- Produces:

```csharp
internal sealed record SessionRefusedError;
internal sealed record ProviderUnavailableError;
internal union RenewalResult(SessionTokens, SessionRefusedError, ProviderUnavailableError);
internal union CurrentTokensResult(SessionTokens, SessionRefusedError, ProviderUnavailableError);
internal sealed record TokenRevoked;
internal union RevocationResult(TokenRevoked, ProviderUnavailableError);

internal interface IProviderTokens   // implemented in Task 6; no cancellation token: it has its own time limits
{
    Task<RenewalResult> Renew(SessionTokens tokens, string subject);
    Task<RevocationResult> Revoke(string refreshToken);
}

internal interface ISessionTokens
{
    Task<CurrentTokensResult> GetCurrent(PanelSession session, CancellationToken cancellationToken);
    // Marks the session, returns its newest tokens. No cancellation token: a sign-out must finish when the browser
    // leaves, and a running renewal ends within its own 10 seconds.
    Task<SessionTokens> End(PanelSession session);
}
```

`SessionTokenStore : ISessionTokens` is a singleton with `IProviderTokens` and `TimeProvider`. One `Lock` guards two dictionaries: renewals by `SHA256(refresh token)`, and ended session IDs with the time the mark expires.

```
GetCurrent(session):
  tokens = session.Tokens
  waited = false
  loop:
    lock:
      if session.Id is ended: return SessionRefusedError
      if tokens.ExpiresAt - now > 5 min, or (waited and tokens.ExpiresAt > now): return tokens
      if waited: return ProviderUnavailableError
      entry = renewals[hash(tokens.RefreshToken)], or add a new one that runs Renew(tokens, session.Subject)
      waited = entry is still running
    result = await entry, giving up when the request is cancelled
    result is SessionTokens: tokens = result, continue
    otherwise: check the ended mark again, then return tokens while tokens.ExpiresAt > now, else the error
End(session):
  lock: mark session.Id for 15 min
  follow renewals from session.Tokens, waiting for running ones, until there is no entry or its result is an error
  return the newest tokens
```

- [ ] **Step 1: Write failing tests** in `SessionTokenStoreTests` (`FakeTimeProvider`, `IProviderTokens` substitute, results controlled by `TaskCompletionSource`):
  - `GetCurrent_ReturnsSameTokens_WhenMoreThanFiveMinutesAreLeft` (5 min 1 s: no renewal) and `GetCurrent_Renews_WhenFiveMinutesAreLeft`.
  - `GetCurrent_RenewsOnce_WhenRequestsAreParallel`: 20 calls, one `Renew`, all get the new tokens.
  - `GetCurrent_FollowsChain_WhenRequestIsLate`: A renewed to B, B renewed to C; a call with A returns C without a new `Renew`.
  - `GetCurrent_WaitsForOneRenewal_WhenNewTokensLiveFiveMinutes`: 20 parallel calls, one `Renew`.
  - `GetCurrent_ReturnsUnavailable_WhenRenewedTokensAreAlreadyExpired`: one `Renew`.
  - `GetCurrent_CompletesForOthers_WhenOneCallerIsCancelled`: the cancelled call throws `OperationCanceledException`, the other gets the tokens, one `Renew`.
  - `GetCurrent_ReturnsOldTokens_WhenRenewalFailsBeforeExpiry` and `GetCurrent_ReturnsError_WhenRenewalFailsAfterExpiry`, each for both errors.
  - Retention, one test each: a refusal is remembered for 15 minutes; an unavailable provider is asked again after 10 seconds, not after 9; a renewal is forgotten when the new access token expires.
  - `GetCurrent_RenewsAgain_WhenRenewalThrew`: a faulted renewal is removed, the first call throws, the second succeeds.
  - `GetCurrent_KeepsSessionsApart_WhenTwoSessionsRenew`: each gets its own tokens.
- [ ] **Step 2: Write failing tests** in `SessionEndTests`: `GetCurrent_ReturnsRefused_WhenSessionIsEnded` for a fresh and for an expiring access token, with no `Renew`; `GetCurrent_ReturnsRefused_WhenSessionEndsDuringRenewal`, for a renewal that succeeds and one that fails; `End_ReturnsNewestTokens_WhenRenewalIsRunning`; `End_ReturnsNewestTokens_WhenSessionIsOld` (chain A, B, C); `End_ReturnsSessionTokens_WhenNothingWasRenewed`; `GetCurrent_ReturnsTokens_WhenAnotherSessionIsEnded`; the mark is gone after 15 minutes.
- [ ] **Step 3: Run** the unit project. Expected: build fails on the missing types.
- [ ] **Step 4: Implement.** Expired entries and marks are removed whenever an entry or mark is added. The retention time of an entry starts when its renewal completes; a running entry is never removed.
- [ ] **Step 5: Run** the unit project. Expected: PASS.

### Task 6: Renewal against the provider

**Files:**
- Create: `src/web/host/GameOver.Web.Host/Sessions/ProviderTokens.cs`
- Modify: `Sessions/SessionCookieEvents.cs`, `Bootstrap/WebHostBootstrap.cs`
- Test: `src/tests/unit/GameOver.Web.Host.UnitTests/Sessions/ProviderTokensTests.cs`; `src/tests/integration/GameOver.Web.Host.IntegrationTests/Sessions/RenewalTests.cs`

**Interfaces:**
- Consumes: Task 5, the `OpenIdConnect` options of Task 4 (`Backchannel`, `ConfigurationManager`, `TokenValidationParameters`)
- Produces: `ProviderTokens : IProviderTokens`; `SessionCookieEvents` overrides `ValidatePrincipal` and `RedirectToLogin`

- [ ] **Step 1: Write failing tests** in `ProviderTokensTests` (scripted handler, RSA-signed ID tokens, `StaticConfigurationManager`): one case per row of the spec's results table, with its log level; for `400` both `invalid_grant` and `invalid_request`. Also: the ID token stays when the answer has none; an ID token with another `sub`, issuer, audience, or key, and an expired one, is refused; a missing `expires_in` counts as unreadable; no answer within 10 seconds is unavailable; `Revoke` returns `TokenRevoked` on `200` and `ProviderUnavailableError` on `503`, a connection error, and after 5 seconds; the revocation request carries the refresh token and `token_type_hint=refresh_token`. No log record contains a token, `error_description`, or the response body.
- [ ] **Step 2: Write failing tests** in `RenewalTests` (`GET /auth/user` as the request):
  - `GetUser_RotatesTokens_WhenFourMinutesAreLeft`: one renewal at the provider, a new cookie whose ticket holds the rotated refresh token and the same `session_id`, expiry again 14 days away. With 6 minutes: no renewal, no `Set-Cookie`.
  - `GetUser_KeepsSession_WhenRequestsAreParallel`: 20 parallel requests with one cookie, one renewal, all `200`; afterwards the old cookie still gets `200` and no second renewal.
  - `GetUser_ReturnsUnauthorized_WhenProviderRefusesAfterExpiry` and `GetUser_ReturnsServiceUnavailable_WhenProviderIsUnreachableAfterExpiry`: problem JSON, no `Set-Cookie`. Issue tokens that live 1 second and wait for the expiry.
  - `GetUser_KeepsEachSession_WhenTwoParentsRenewInParallel`: each gets their own name, and each new cookie holds that parent's `sub`.
  - `GetFile_CallsNoProvider_WhenSessionIsExpiring`; `GetUser_CallsNoProvider_WhenCsrfHeaderIsMissing`.
  - No token, name, email, or `sub` in the log of a successful and a refused renewal.
- [ ] **Step 3: Run** both projects. Expected: build fails, `ProviderTokens` is unknown.
- [ ] **Step 4: Implement.** `ValidatePrincipal` reads `PanelSession` (incomplete: `RejectPrincipal`), calls `GetCurrent` with `RequestAborted`, stores changed tokens and sets `ShouldRenew`, or calls `RejectPrincipal` and remembers the error in an `HttpContext` feature. `RedirectToLogin` writes `503` for `ProviderUnavailableError`, else `401`. Never call `SignOutAsync` here: a failed renewal must not delete the cookie.
- [ ] **Step 5: Run** both projects. Expected: PASS.

### Task 7: Forwarding to the API

**Files:**
- Modify: `src/Directory.Packages.props` (`Yarp.ReverseProxy` 2.3.0), `WebHostBootstrap.cs`
- Create in `src/web/host/GameOver.Web.Host/Forwarding/`: `ForwardingEndpoints.cs`, `ApiRequestTransformer.cs`
- Test: create in the integration project `Forwarding/StubApi.cs`, `Forwarding/ApiForwardingTests.cs`, `Forwarding/HubForwardingTests.cs`

**Interfaces:**
- Consumes: `ApiOptions`, `CsrfCheck`, `SessionPolicy`, `PanelBrowser`, `FakeProvider`
- Produces: `MapForwarding()` on `IEndpointRouteBuilder`; `StubApi : IAsyncDisposable` on Kestrel with `IReadOnlyList<ReceivedRequest> Requests` (method, path and query, headers, body), `Func<HttpContext, Task>? Respond`, and an echo WebSocket at `/hubs/echo`

- [ ] **Step 1: Write failing tests:**
  - `SendApi_ForwardsRequest_WhenSignedIn`: `POST /api/v1/families?x=1&y=%20a` with a JSON body reaches the API with the same method, path, query, and body; `Authorization` is the provider's current access token; no `Cookie`, no `X-CSRF`; `Host` is the API's.
  - `SendApi_ReplacesClientHeaders_WhenBrowserSendsThem`: browser values of `Authorization`, `Forwarded`, `X-Forwarded-For`, `X-Forwarded-Host`, `X-Forwarded-Proto` do not arrive; `X-Forwarded-For` is `127.0.0.1` or `::1`.
  - `GetApi_PassesResponseThrough_WhenApiAnswersUnauthorized` (`401` with its body and `WWW-Authenticate`; the next `/auth/user` is `200`); the same for a `302`, which is not followed.
  - `GetApi_UsesRenewedToken_WhenTokenIsExpiring`.
  - `GetApi_SendsOwnToken_WhenTwoParentsRenewInParallel`: each request carries its own parent's token.
  - Without a session, `/api/v1/x` and `/hubs/x`: `401`, no `Location`, nothing at the API. Without the header: `403`, nothing at the API or the provider.
  - Expired token with an unreachable provider: `503`, nothing at the API. API unreachable: `502` as problem JSON.
  - `ConnectHub_EchoesMessage_WhenOriginIsPanel` (bearer header at the API); foreign and missing `Origin`: `403`; no session: `401`.
  - `GetApi_LogsNoQueryOrToken_WhenRequestIsForwarded`.
- [ ] **Step 2: Run** the integration project. Expected: FAIL (`404` or HTML instead of the API's answer).
- [ ] **Step 3: Implement.** `MapForwarder` for both patterns with `CsrfCheck.HeaderOrWebSocketOrigin` and `SessionPolicy`, one shared `HttpMessageInvoker` (`SocketsHttpHandler` without cookies, redirects, and proxy). `ApiRequestTransformer` calls the base method, sets `Host` to `null` (the base copies the browser's, and the API's ingress routes by it), then removes and sets the headers above. The access token comes from the authentication result of the request, never from the cookie again.
- [ ] **Step 4: Run** the integration project. Expected: PASS, including `Endpoints_DeclareCsrfCheck_WhenHostIsBuilt`.

### Task 8: Sign-out

**Files:**
- Create: `src/web/host/GameOver.Web.Host/SignIn/SignOutEndpoint.cs`
- Modify: `SignIn/AuthEndpoints.cs`, `SignIn/SignInEvents.cs`, `Sessions/SessionCookieEvents.cs`
- Test: `src/tests/integration/GameOver.Web.Host.IntegrationTests/SignIn/SignOutTests.cs`

**Interfaces:**
- Consumes: `ISessionTokens.End`, `IProviderTokens.Revoke`, `CsrfCheck.Origin`
- Produces: `POST /auth/logout`; `PanelBrowser.SignOut()` posts an empty form with the panel's `Origin` and without the CSRF header

- [ ] **Step 1: Write failing tests:**
  - `PostLogout_EndsSessionEverywhere_WhenSignedIn`: the provider received the revocation of the newest refresh token; `302` to its end-session endpoint with `id_token_hint` (the newest ID token) and `post_logout_redirect_uri` `<Panel:Origin>/signout-callback-oidc`; the cookie is deleted; following the provider's redirect ends at `/`.
  - `PostLogout_BlocksCopiedCookie_WhenTokenIsStillFresh`: a `Copy()` made before sign-out gets `401` from `/auth/user` and `/api/v1/x`; nothing reaches the API.
  - `PostLogout_RevokesRotatedToken_WhenRenewalIsRunning` (`HoldRenewals`): the held request gets `401` and no session cookie; the revoked token is the rotated one.
  - `PostLogout_StartsNoRenewal_WhenTokenIsExpiring`.
  - `PostLogout_DeletesEveryChunk_WhenCookieIsSplit`: `TokenPadding` that gives at least 3 chunks; `/auth/user` works before, no `__Host-Http-gameover*` cookie is left after.
  - `PostLogout_StillSignsOut_WhenRevocationFails`: one Warning record.
  - `PostLogout_ReturnsToPanel_WhenDiscoveryIsUnavailable`: `302` to `/?signOut=incomplete`, cookie deleted. Start a second host with the same keys, whose provider has no discovery, because the first host has the document cached.
  - `PostLogout_RedirectsToRoot_WhenThereIsNoSession`.
  - `PostLogout_ReturnsForbidden_WhenOriginIsForeignOrMissing`: `/auth/user` still `200`, no provider call. `GetLogout_KeepsSession_WhenCalled`.
  - No token, name, or `sub` in the log.
- [ ] **Step 2: Run** the integration project. Expected: FAIL.
- [ ] **Step 3: Implement** the order of the spec's Sign-out section. The endpoint carries metadata that makes `ValidatePrincipal` skip `GetCurrent`, so reading the session never renews. The `OpenIdConnect` handler fills `id_token_hint` from the old cookie: pass the newest ID token to `OnRedirectToIdentityProviderForSignOut` and set it there. Load the configuration first, as in `/auth/login`, to detect missing discovery.
- [ ] **Step 4: Run** the integration project. Expected: PASS.

### Task 9: Bootstrap script and documentation

**Files:**
- Modify: `deploy/compose/scripts/zitadel-bootstrap.cs`, `docs/operations/local-development.md`, `docs/architecture/decisions/0013-expected-errors-as-unions.md`, `docs/architecture/decisions/0014-clean-architecture-modules.md`, `docs/architecture/decisions/0016-web-panel-bff.md`, `docs/architecture/security-and-privacy.md`, `docs/backlog/epics/E09-web-panel.md`, `docs/backlog/epics/E02-identity.md`, `.agents/rules/web.md`, `.agents/rules/tests.md`, `AGENTS.md`
- Create: `docs/operations/test-scenarios/e2e/web/sign-in.md`

- [ ] **Step 1: Extend the script:** `SecretKeys.PanelAudienceScope = "Oidc:AudienceScope"`, written on every `apply` with `urn:zitadel:iam:org:project:id:<project ID>:aud`, also when the client already exists. Build it without warnings and check its format as `deploy.md` says.
- [ ] **Step 2: Run** `apply` twice against the dev compose. Expected: the key is written, the second run reports it unchanged, and the client secret is the same as before. Never print the secret; compare inside a script.
- [ ] **Step 3: Update the documents** as listed in the spec, section Documentation changes. The spec's HTTP contract, Session, and Accepted limits move into ADR-0016 in full, with the reason for the missing placeholders in `index.html`; ADR-0014 line 89 also lists `web.slnf`. ADR-0013 says that the panel host's error records do not implement `IError`; ADR-0016 says that the host calls the provider's token and revocation endpoints with its own named `HttpClient`, outside ADR-0025's `ApiClient`, without retries, because a repeated renewal would use a rotated token. Nothing outside `docs/superpowers/` mentions the spec or this plan.
- [ ] **Step 4: Write the scenarios** `WEB-SIG-01` to `04` in the format of `docs/operations/test-scenarios/e2e/README.md`, status `Planned: E15-F03-S01`.
- [ ] **Step 5: Run** `git grep -n "/bff"`. Expected: matches only under `docs/superpowers/`.

### Task 10: Real provider, publish, and definition of done

- [ ] **Step 1: Publish and look.** `dotnet publish web/host/GameOver.Web.Host -c Release -o ../.scratch/web-host`, start it with the local settings, open `/` and `/family/children` in a browser. Expected: the panel renders both pages (heading `Game Over`, and the panel's own `Not found`).
- [ ] **Step 2: Build `web.slnf` in a Linux container** with the SDK from `global.json`. Expected: no warnings.
- [ ] **Step 3: Run `WEB-SIG-01` to `04`** in a real browser against the dev compose, the API, and the host. Record date, Zitadel version, results, cookie size, and Zitadel's `error` for a rotated refresh token in the story notes. Ask the designer when the cookie is larger than 12 KB or the `error` is not in the results table.
- [ ] **Step 4: Run the gates:** `dotnet test --solution linux.slnf`, the inspection gate, `dotnet csharpier check .`, and the license check from `docs/operations/local-development.md`. Expected: all pass.
- [ ] **Step 5: Go through** the definition of done in `.agents/workflow.md` and set the story status.

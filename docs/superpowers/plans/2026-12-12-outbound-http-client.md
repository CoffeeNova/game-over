# Outbound HTTP client Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Route every outbound HTTP call of server code through one generic `ApiClient` building block with one request model, typed JSON decoding, one exception type, one logger, and standard resilience; move the Identity provider calls onto it through a `ZitadelClient` and two named clients.

**Architecture:** `GameOver.BuildingBlocks.Infrastructure/Http` holds `ApiRequest`, `ApiContent`, `ApiClient` (keyed singleton per named client), `ExternalApiException`, `ApiHttpLogger`, and `services.AddApiClient(name, configureResilience?)`, which wraps `AddHttpClient` plus `AddStandardResilienceHandler` with a retry predicate limited to idempotent or opted-in requests. Identity registers `identity-provider` (sign-in path: discovery, JWKS, userinfo; tight timeouts) and `identity-provider-management` (token and Management API; default timeouts), both with `BackchannelHandler`. `ZitadelClient` composes the management `ApiClient` and `ZitadelManagementTokens`; `ZitadelAccounts` keeps only port logic.

**Tech Stack:** .NET 11 / C# 15, `IHttpClientFactory`, `Microsoft.Extensions.Http.Resilience` (Polly), System.Text.Json source generation, NUnit, Shouldly, `Microsoft.Extensions.Diagnostics.Testing` (FakeLogger), ArchUnitNET.

**Spec:** `docs/superpowers/specs/2026-12-12-outbound-http-client-design.md`

## Global Constraints

- Run every `dotnet` command from `src/`.
- Read `.agents/rules/csharp.md`, `.agents/rules/csharp-style.md`, `.agents/rules/backend.md`, and `src/.editorconfig` before writing C#. Methods around 10 lines, explicit constructors for services, `string.Empty`, no `Async` suffix, `CancellationToken cancellationToken` last.
- No reflection-based JSON: serialize and deserialize only through `JsonTypeInfo` from a `JsonSerializerContext`.
- Never put request or response bodies, headers, query strings, URIs with identifiers, tokens, provider subjects, or emails into log records or exception messages. S06 acceptance: logs carry the parent ID only, never provider subjects, email, names, or tokens.
- Package: `Microsoft.Extensions.Http.Resilience`, latest stable version (`dotnet package search Microsoft.Extensions.Http.Resilience --exact-match`), added to `src/Directory.Packages.props`. MIT, depends on Polly (BSD-3-Clause); both allowed by `build/license-allowlist.json`.
- Resilience defaults: standard handler (total 30 s, attempt 10 s, 3 retries, exponential backoff with jitter, circuit breaker). Sign-in client `identity-provider`: total 10 s, attempt 3 s.
- Retry only when the request is safe to repeat: method `GET`, `HEAD`, `OPTIONS`, `PUT`, `DELETE`, or `ApiRequest.Retryable`.
- Named clients: `identity-provider` (existing `IdentityProviderHttpClient.Name`) and `identity-provider-management` (new `IdentityProviderHttpClient.Management`).
- Do not weaken architecture tests; only add a rule.
- Do not commit (owner policy). No commit steps below.

## Review Focus

- A provider subject or session ID in a URI path must never reach logs or `ExternalApiException.Message` (S06 log rule). Test in Task 3 and Task 5.
- An attempt timeout on the sign-in client must surface as `ExternalApiException`, not `TaskCanceledException`, while the caller's own cancellation stays `OperationCanceledException`. Test in Task 1.
- A failing management client must not open the sign-in client's circuit breaker. Test in Task 2.
- `POST` that is not `Retryable` must be sent exactly once on 503 (no duplicate state changes). Test in Task 2.
- JwtBearer and discovery keep working on the raw `identity-provider` client after the switch to `AddApiClient` (backchannel rewrite still applied). Covered by existing parent token and `BackchannelHandlerTests` in Task 4.

---

### Task 1: `ApiClient` core and registration

**Files:**
- Modify: `src/Directory.Packages.props` (add `Microsoft.Extensions.Http.Resilience`)
- Modify: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/GameOver.BuildingBlocks.Infrastructure.csproj` (add `Microsoft.Extensions.Http.Resilience`, `stbychkov.AutoLoggerMessage` with `PrivateAssets="all"`)
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Http/ApiRequest.cs`
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Http/ApiContent.cs`
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Http/ApiRequestOptions.cs`
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Http/ExternalApiException.cs`
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Http/ApiClient.cs`
- Modify: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Bootstrap/BuildingBlocksInfrastructureBootstrap.cs` (add `AddApiClient`)
- Modify: `src/tests/unit/GameOver.BuildingBlocks.UnitTests/GameOver.BuildingBlocks.UnitTests.csproj` (reference BuildingBlocks.Infrastructure)
- Create: `src/tests/unit/GameOver.BuildingBlocks.UnitTests/Http/ApiClientTests.cs`, `src/tests/unit/GameOver.BuildingBlocks.UnitTests/Http/StubHandler.cs`, `src/tests/unit/GameOver.BuildingBlocks.UnitTests/Http/TestJsonContext.cs`

**Interfaces:**
- Produces:
  - `public sealed record ApiRequest { required HttpMethod Method; required Uri Uri /* absolute */; required string Operation; ApiContent? Content; string? BearerToken; IReadOnlyCollection<HttpStatusCode> AcceptedStatuses = []; bool Retryable; }` (`init` properties).
  - `public closed record ApiContent` with `public static ApiContent Json<T>(T value, JsonTypeInfo<T> typeInfo)`, `public static ApiContent Form(IReadOnlyList<KeyValuePair<string, string>> fields)`, `public static ApiContent EmptyJsonObject { get; }` (sends `{}` as `application/json; charset=utf-8`). Cases: `JsonApiContent(object Value, JsonTypeInfo TypeInfo)`, `FormApiContent(...)`, `EmptyJsonObjectApiContent`; `ApiClient` turns them into `HttpContent` with an exhaustive `switch` expression (`JsonContent.Create(object, JsonTypeInfo)` for JSON).
  - `internal static class ApiRequestOptions { HttpRequestOptionsKey<string> Operation; HttpRequestOptionsKey<bool> Retryable; }` (key names `GameOver.Operation`, `GameOver.Retryable`).
  - `public sealed class ExternalApiException : Exception` with constructor `(string client, HttpMethod method, string operation, HttpStatusCode? statusCode, string reason, Exception? innerException = null)` and read-only properties `Client`, `Method`, `Operation`, `StatusCode`. Message built only from those values and `reason`. Public so provider clients can report semantically invalid responses. If CA1032 demands standard constructors, add them.
  - `public sealed class ApiClient` (constructor `internal ApiClient(IHttpClientFactory clients, string name)`):
    - `Task<HttpStatusCode> Send(ApiRequest request, CancellationToken cancellationToken)`: success on 2xx or `AcceptedStatuses`.
    - `Task<TResponse> Send<TResponse>(ApiRequest request, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)`: requires 2xx; throws `ArgumentException` when `AcceptedStatuses` is not empty (programmer error).
  - `public IHttpClientBuilder AddApiClient(string name, Action<HttpStandardResilienceOptions>? configureResilience = null)` in the existing `extension(IServiceCollection services)` block. Registers `AddHttpClient(name)`, `AddStandardResilienceHandler` (applying `configureResilience`), and `AddKeyedSingleton<ApiClient>(name, ...)`. Logger and retry predicate are added in Tasks 2 and 3.

- [ ] **Step 1: Add the package and project references; `dotnet build server.slnf` succeeds.**

- [ ] **Step 2: Write failing tests in `ApiClientTests`.** Build each client through `new ServiceCollection().AddApiClient("test", o => { o.Retry.Delay = TimeSpan.Zero; }).ConfigurePrimaryHttpMessageHandler(() => stub)` and resolve `GetRequiredKeyedService<ApiClient>("test")`. `StubHandler` returns queued responses or throws, records method, URI, `Authorization`, content type, and body.
  - `Send_ReturnsStatus_WhenResponseIsSuccess`: 204 → returns `NoContent`.
  - `Send_ReturnsStatus_WhenStatusIsAccepted`: 404 with `AcceptedStatuses = [HttpStatusCode.NotFound]` → returns `NotFound`.
  - `Send_ThrowsExternalApiException_WhenStatusIsUnexpected`: 400 with body `secret-body`, bearer `secret-token`, URI `https://p.test/v2/users/subject-123?q=secret-query` → `Client == "test"`, `Operation == "test.op"`, `StatusCode == BadRequest`; `Message` contains none of `secret-body`, `secret-token`, `subject-123`, `secret-query`.
  - `Send_ThrowsExternalApiException_WhenNetworkFails`: stub throws `HttpRequestException` on every attempt (method `POST`, not retryable) → `InnerException` is `HttpRequestException`, `StatusCode` is null.
  - `Send_ThrowsExternalApiException_WhenAttemptTimesOut`: `o.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(50)`, stub awaits `Task.Delay(Timeout.Infinite, cancellationToken)`, `POST` → `ExternalApiException`.
  - `Send_ThrowsOperationCanceled_WhenCallerCancels`: token canceled before send → `Should.ThrowAsync<OperationCanceledException>` and not `ExternalApiException`.
  - `Send_SendsBearerAndContent_WhenRequestHasThem`: three cases, `Json` (`{"name":"x"}` via `TestJsonContext`), `Form` (`a=1&b=2`, `application/x-www-form-urlencoded`), `EmptyJsonObject` (`{}`, `application/json`); `Authorization` is `Bearer secret-token`.
  - `Send_ThrowsArgumentException_WhenUriIsRelative`.
  - `SendT_ReturnsBody_WhenJsonIsValid`.
  - `SendT_ThrowsExternalApiException_WhenJsonIsInvalid` (body `{`) and `SendT_ThrowsExternalApiException_WhenBodyIsNull` (body `null`); `InnerException` is `JsonException` for the first.
  - `SendT_ThrowsArgumentException_WhenAcceptedStatusesAreSet`.

- [ ] **Step 3: Run and see them fail.** `dotnet test --project tests/unit/GameOver.BuildingBlocks.UnitTests/GameOver.BuildingBlocks.UnitTests.csproj` → compile errors for the missing types.

- [ ] **Step 4: Implement the types above.** In `ApiClient`: validate (`Uri.IsAbsoluteUri`), build `HttpRequestMessage` (set `Options` keys, `Authorization`, content), `SendAsync`, check status, deserialize. Map to `ExternalApiException`: `HttpRequestException`, `Polly.Timeout.TimeoutRejectedException`, `Polly.CircuitBreaker.BrokenCircuitException`, `TaskCanceledException`/`OperationCanceledException` when `!cancellationToken.IsCancellationRequested`, `JsonException`, null body. Rethrow `OperationCanceledException` when the caller's token is canceled. Split into small private steps per `csharp-style.md`.

- [ ] **Step 5: Run the tests; all pass.**

### Task 2: Retry predicate and separate pipelines

**Files:**
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Http/ApiRetryPolicy.cs`
- Modify: `BuildingBlocksInfrastructureBootstrap.cs` (`AddApiClient` sets `options.Retry.ShouldHandle`)
- Create: `src/tests/unit/GameOver.BuildingBlocks.UnitTests/Http/ApiClientResilienceTests.cs`

**Interfaces:**
- Consumes: Task 1 types, `ApiRequestOptions.Retryable`.
- Produces: `internal static class ApiRetryPolicy { ValueTask<bool> ShouldRetry(RetryPredicateArguments<HttpResponseMessage> args); }`: `HttpClientResiliencePredicates.IsTransient(args.Outcome)` and the request (from `args.Context.GetRequestMessage()`) is repeatable (method in `GET`, `HEAD`, `OPTIONS`, `PUT`, `DELETE`, or `Retryable` option true). Set in `AddApiClient` before `configureResilience` runs, so a caller can still override.

- [ ] **Step 1: Write failing tests** (stub with queued responses, zero retry delay):
  - `Send_Retries_WhenGetFailsTransiently`: 503 then 200 → returns OK, stub calls 2.
  - `Send_Retries_WhenDeleteFailsTransiently`: same with `DELETE`.
  - `Send_SendsOnce_WhenPostIsNotRetryable`: 503 → `ExternalApiException` with `StatusCode == ServiceUnavailable`, stub calls 1.
  - `Send_Retries_WhenPostIsRetryable`: 503 then 200 with `Retryable = true` → stub calls 2.
  - `RawClient_Retries_WhenGetFailsTransiently`: `IHttpClientFactory.CreateClient("test").GetAsync(...)`, 503 then 200 → 200, stub calls 2 (framework consumers).
  - `Send_KeepsOtherClientWorking_WhenCircuitOfOneClientIsOpen`: clients `a` and `b`; `a` configured with `CircuitBreaker.MinimumThroughput = 2`, `FailureRatio = 0.5`, `SamplingDuration = 30 s`; send failing `POST`s through `a` until it throws `ExternalApiException` with `InnerException` `BrokenCircuitException`; then `b` returns OK.

- [ ] **Step 2: Run; retry tests fail (POST retried by default, or calls counts differ).**

- [ ] **Step 3: Implement `ApiRetryPolicy` and wire it.**

- [ ] **Step 4: Run Task 1 and Task 2 tests; all pass.**

### Task 3: `ApiHttpLogger`

**Files:**
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Http/ApiHttpLogger.cs`
- Modify: `BuildingBlocksInfrastructureBootstrap.cs` (`AddApiClient` calls `.RemoveAllLoggers().AddLogger<ApiHttpLogger>()`, registers the logger)
- Create: `src/tests/unit/GameOver.BuildingBlocks.UnitTests/Http/ApiHttpLoggerTests.cs`

**Interfaces:**
- Produces: `internal sealed class ApiHttpLogger : IHttpClientLogger` with `ILogger<ApiHttpLogger>`. Start: Debug. Stop: Information for 2xx and statuses below 400, Warning otherwise. Failed: Warning with the exception. Fields: method, host, operation (from `ApiRequestOptions.Operation`; when absent, `RequestUri.AbsolutePath`, used only by framework consumers), status code, elapsed milliseconds. Message templates with named placeholders; no `[LoggerMessage]`.

- [ ] **Step 1: Write failing tests** with `AddFakeLogging` and `FakeLogCollector`:
  - `Send_LogsOperationAndStatus_WhenRequestSucceeds`: a record contains `test.op` and `200`.
  - `Send_LogsWarning_WhenStatusIsUnexpected`: 500 → a Warning record.
  - `Send_LogsNoSecrets_WhenRequestHasThem`: URI `https://p.test/v2/users/subject-123?q=secret-query`, bearer `secret-token`, JSON body with `secret-body`, response body `secret-response` → no record message or structured value contains `subject-123`, `secret-query`, `secret-token`, `secret-body`, `secret-response`.
  - `Send_LogsPath_WhenRequestHasNoOperation`: raw client `GET https://p.test/.well-known/openid-configuration` → a record contains `/.well-known/openid-configuration`.

- [ ] **Step 2: Run; tests fail (no records).**

- [ ] **Step 3: Implement and wire the logger.**

- [ ] **Step 4: Run all BuildingBlocks unit tests; all pass.**

### Task 4: Identity named clients and userinfo on `ApiClient`

**Files:**
- Modify: `src/server/modules/identity/GameOver.Identity.Infrastructure/Parents/IdentityProviderHttpClient.cs` (add `public const string Management = "identity-provider-management";`)
- Modify: `src/server/modules/identity/GameOver.Identity.Infrastructure/Bootstrap/IdentityInfrastructureBootstrap.cs`
- Modify: `src/server/modules/identity/GameOver.Identity.Infrastructure/Parents/OidcUserInfoClient.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Infrastructure/Parents/UserInfoResponse.cs`, `src/server/modules/identity/GameOver.Identity.Infrastructure/Parents/OidcJsonContext.cs`
- Modify tests: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/OidcUserInfoClientTests.cs`, `ParentTokenTestHost.cs`, `ZitadelAccountsTests.cs`, `src/tests/integration/GameOver.Host.IntegrationTests/ErrorHandling/ThrowingParentHost.cs`, and any other host that calls `AddHttpClient(IdentityProviderHttpClient.Name)`.

**Interfaces:**
- Consumes: `AddApiClient`, `ApiClient`, `ApiRequest`, `ExternalApiException`.
- Produces: keyed `ApiClient` services `IdentityProviderHttpClient.Name` and `IdentityProviderHttpClient.Management`, both with `BackchannelHandler`. `UserInfoResponse(string? Sub, string? Email, bool? EmailVerified)` deserialized through `OidcJsonContext` (`PropertyNamingPolicy = SnakeCaseLower`).

- [ ] **Step 1: Update `OidcUserInfoClientTests.Get_Throws_WhenProviderAnswersError` to expect `ExternalApiException`** (keep `Message.ShouldNotContain(_token)`; add `StatusCode.ShouldBe(status)`), and add `Get_Throws_WhenSubjectIsMissing` (userinfo body without `sub` → `ExternalApiException`). Run → fails.

- [ ] **Step 2: Register clients.** Replace `AddHttpClient(...)...RemoveAllLoggers()` with `AddApiClient(IdentityProviderHttpClient.Name, o => { o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(10); o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(3); }).AddHttpMessageHandler<BackchannelHandler>()` and `AddApiClient(IdentityProviderHttpClient.Management).AddHttpMessageHandler<BackchannelHandler>()`. Check that the circuit breaker's `SamplingDuration` (30 s) still passes options validation against the 3 s attempt timeout.

- [ ] **Step 3: Move `OidcUserInfoClient.Fetch` onto `ApiClient`.** Constructor takes `[FromKeyedServices(IdentityProviderHttpClient.Name)] ApiClient`. Request: `GET`, operation `oidc.userinfo`, absolute endpoint from discovery, `BearerToken = accessToken`. Missing `sub` → `ExternalApiException` with reason `userinfo subject is missing`. HTTPS check, cache, and in-flight deduplication unchanged.

- [ ] **Step 4: Update test hosts.** Every host that replaces the primary handler for `IdentityProviderHttpClient.Name` does the same for `IdentityProviderHttpClient.Management`, and sets zero retry delay for both through `services.PostConfigure<HttpStandardResilienceOptions>("<name>-standard", o => o.Retry.Delay = TimeSpan.Zero)` (confirm the options name in the package; a test that measures nothing slow is enough to prove it applied). Tests that assert request counts on transient statuses are updated to the retried count only where the method is now retried.

- [ ] **Step 5: Run Identity and Host integration tests (Docker required); all pass.** `dotnet test --solution server.slnf`.

### Task 5: `ZitadelClient`, tokens, and accounts

**Files:**
- Create: `src/server/modules/identity/GameOver.Identity.Infrastructure/IdentityProvider/Zitadel/ZitadelClient.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Infrastructure/IdentityProvider/Zitadel/ZitadelJsonContext.cs` and DTO records in `IdentityProvider/Zitadel/Models/` (`SessionSearchRequest`, `SessionQuery`, `UserIdQuery`, `SessionSearchResponse`, `SessionItem`, `TokenResponse`)
- Modify: `ZitadelAccounts.cs`, `ZitadelManagementTokens.cs`, `IdentityInfrastructureBootstrap.cs` (register `ZitadelClient` singleton)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Parents/ZitadelAccountsTests.cs`

**Interfaces:**
- Consumes: keyed `ApiClient` `IdentityProviderHttpClient.Management`, `ApiContent.Json`, `ApiContent.Form`, `ApiContent.EmptyJsonObject`.
- Produces: `internal sealed class ZitadelClient(...)` with explicit constructor `([FromKeyedServices(IdentityProviderHttpClient.Management)] ApiClient api, IOptions<IdentityProviderOptions> options, ZitadelManagementTokens tokens)`:
  - `Task DeleteUser(string userId, CancellationToken cancellationToken)`: `DELETE /v2/users/{id}`, operation `zitadel.users.delete`, `AcceptedStatuses = [NotFound]`.
  - `Task<IReadOnlyList<string>> SearchSessions(string userId, CancellationToken cancellationToken)`: `POST /v2/sessions/search`, operation `zitadel.sessions.search`, `Retryable = true`, body `{"queries":[{"userIdQuery":{"id":"..."}}]}`; missing `sessions` → empty; a session without `id` → `ExternalApiException`.
  - `Task DeleteSession(string sessionId, CancellationToken cancellationToken)`: `DELETE /v2/sessions/{id}`, operation `zitadel.sessions.delete`, body `ApiContent.EmptyJsonObject`.
  - URIs: `Authority.AbsoluteUri.TrimEnd('/')` plus path; identifiers escaped with `Uri.EscapeDataString`, `.` and `..` rejected with `ArgumentException` (moved from `ZitadelAccounts`).
  - `ZitadelManagementTokens` takes the keyed management `ApiClient`: `POST /oauth/v2/token`, operation `zitadel.token`, `Retryable = true`, form body with the same `grant_type`, `scope`, `assertion`; `TokenResponse` (`access_token`, `expires_in`) through `ZitadelJsonContext`; empty token or `expires_in <= 0` → `ExternalApiException`. Caching and assertion unchanged.
  - `ZitadelAccounts` depends on `ZitadelClient` only (plus options for the issuer check); `EnsureSuccess`, `Request`, `Send`, `EscapePathSegment` removed.

- [ ] **Step 1: Add tests to `ZitadelAccountsTests`:**
  - `EndSessions_Throws_WhenSessionHasNoId` → `ExternalApiException`.
  - `DeleteAccount_SendsOnce_WhenTokenEndpointIsRetriedAndDeleteSucceeds`: token endpoint 503 once then OK → token requested twice, delete once.
  - `DeleteAccount_LogsNoSubject_WhenProviderFails`: delete returns 500 → no log record contains the subject (FakeLogger is already configured in this fixture).
  - Existing tests that assert `HttpRequestException` or `JsonException`, if any, switch to `ExternalApiException`.
  Run → new tests fail.

- [ ] **Step 2: Implement `ZitadelClient`, DTOs, and context; move tokens and accounts onto it.**

- [ ] **Step 3: Run `ZitadelAccountsTests` and all Host integration tests; all pass, including existing request-shape assertions (paths, `Authorization`, `{}` body, form fields).**

### Task 6: Architecture rule for outbound HTTP

**Files:**
- Modify: `src/tests/fitness/GameOver.ArchitectureTests/Code/CodeRules.cs` (add `OutboundHttpViolations`)
- Create: `src/tests/fitness/GameOver.ArchitectureTests/Code/OutboundHttpRulesTests.cs`
- Create: `src/tests/fitness/GameOver.ArchitectureTests/Code/Fixtures/ShopOutboundHttp.cs`

**Interfaces:**
- Produces: `public static IReadOnlyList<Violation> OutboundHttpViolations(Architecture architecture, string namespaceRoot)`: types under `{root}.<Module>.` (excluding `{root}.BuildingBlocks.`) that are not assignable to `System.Net.Http.DelegatingHandler` must not depend on `System.Net.Http.HttpRequestMessage` or `System.Net.Http.HttpResponseMessage`.

- [ ] **Step 1: Write tests** in the style of `ProviderAdapterRulesTests`:
  - `OutboundHttpViolations_ReturnsNone_WhenRealCodeIsScanned`.
  - `OutboundHttpViolations_ReportsOnlyLeak_WhenFixturesAreScanned`: fixture namespace `{FixtureArchitecture.Root}.Shop.Infrastructure.Payments` with `ShopHttpLeak` (builds an `HttpRequestMessage`) and `ShopHandler : DelegatingHandler` (allowed) → violations are exactly `[...ShopHttpLeak]`.
  Run → fail (method missing).

- [ ] **Step 2: Implement the rule.** If ArchUnitNET cannot express "not assignable to an external type", filter subjects in code after evaluation and say why in a comment.

- [ ] **Step 3: Run architecture tests; all pass, including the existing fixture tests (the new fixture must not add violations to other rules).** `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`.

### Task 7: ADR and rules

**Files:**
- Create: `docs/architecture/decisions/0025-outbound-http-api-client.md`
- Modify: `docs/architecture/decisions/README.md` (row 0025, status Accepted: owner approved the design)
- Modify: `.agents/rules/backend.md` (one bullet: outbound HTTP only through `ApiClient` from `AddApiClient`; framework consumers take a raw named client; the building block exists before a second module needs it per ADR-0025)
- Modify: `docs/backlog/epics/E02-identity.md` (E02-F05-S06 Notes: link the design and plan of this refactoring)
- Modify: `docs/superpowers/specs/2026-12-12-outbound-http-client-design.md` (status: approved)

- [ ] **Step 1: Write ADR-0025** in the README format (Status, Context, Decision, Alternatives, Consequences): Approaches A/B/C and why A, resilience now, two identity clients, retry rule, logging rule, building-blocks exception, the architecture rule from Task 6, package and licenses with a link to the [HTTP resilience docs](https://learn.microsoft.com/en-us/dotnet/core/resilience/http-resilience). No em-dashes, no hard wraps.

- [ ] **Step 2: Apply the doc edits listed above.**

### Task 8: Final verification

- [ ] **Step 1:** `dotnet csharpier format` on changed C# files, then `dotnet csharpier check .` → clean.
- [ ] **Step 2:** `dotnet build server.slnf` → 0 warnings, 0 errors.
- [ ] **Step 3:** `dotnet test --solution server.slnf` → all pass.
- [ ] **Step 4:** `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj` → all pass.
- [ ] **Step 5:** `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj` → no warnings or errors.
- [ ] **Step 6:** `git diff --stat` shows no edit to `src/server/host/openapi/gameover-api-v1.json` (no endpoint changed) and no change outside the files listed in Tasks 1 to 7.

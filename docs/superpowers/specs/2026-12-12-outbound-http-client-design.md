# Outbound HTTP client design

Status: approved ([ADR-0025](../../architecture/decisions/0025-outbound-http-api-client.md)). Context: refactoring inside E02-F05-S06 (PR #24).

## Intent

All outbound HTTP calls made by server code go through one generic, provider-neutral client. It owns the request shape, JSON encoding and decoding, logging, resilience, and the single exception type for failures. Provider-specific clients (`ZitadelClient` first) compose it and add only what is specific to that provider: base address, authentication, path rules, DTOs.

Why: today each class in Identity that calls the identity provider builds requests, checks statuses, parses JSON, and reports failures in its own way. The owner wants one place that defines this behavior for the whole server, now and for future integrations.

## Current state

Outbound HTTP exists only in the Identity module, all on one named `HttpClient` `identity-provider` (`IdentityProviderHttpClient.Name`) with `BackchannelHandler` and `RemoveAllLoggers()`:

| Caller | What it does |
|---|---|
| `IdentityProvider/Zitadel/ZitadelAccounts.cs` | Management API: `DELETE /v2/users/{id}` (404 counts as success), `POST /v2/sessions/search`, `DELETE /v2/sessions/{id}` with body `{}`. Builds URL from `Authority`, adds Bearer, own `EnsureSuccess`, parses `JsonDocument` by hand. |
| `IdentityProvider/Zitadel/ZitadelManagementTokens.cs` | `POST /oauth/v2/token` (JWT bearer grant, form body), caches the token. Reuses `ZitadelAccounts.EnsureSuccess`. |
| `Parents/OidcUserInfoClient.cs` | `GET` userinfo endpoint from discovery with the parent's access token, HTTPS check, cache, in-flight deduplication. |
| `Parents/ProviderMetadata.cs` | Framework consumer: `HttpDocumentRetriever` over the same named client (discovery, JWKS). |
| `GameOver.Identity.Api/Bootstrap/ParentAuthenticationBootstrap.cs` | Framework consumer: JwtBearer `Backchannel` from the same named client. |

Problems: duplicated request building; three different failure messages over `HttpRequestException` plus `JsonException`; no DTOs or shared JSON settings; no timeouts beyond the 100 s `HttpClient` default and no retries; no HTTP logging at all.

## Goals

- One generic `ApiClient` in `GameOver.BuildingBlocks.Infrastructure` used by all module code that sends HTTP requests.
- One request model, one response decoding path (typed DTOs through source-generated `JsonTypeInfo<T>`), one exception type `ExternalApiException`.
- One logging behavior for every outbound call, free of personal data and secrets.
- Standard resilience (timeouts, retries, circuit breaker) on every API client, with retries limited to requests that are safe to repeat.
- Provider clients compose `ApiClient`; `ZitadelClient` is the first.
- Framework consumers (JwtBearer, discovery) keep a raw `HttpClient` from the same named client, so they share the pipeline (backchannel, logging, resilience).
- Behavior of the existing flows stays the same (see Behavior to preserve).

## Non-goals

- Windows service or agent HTTP (device API client). It has its own offline-first rules and may get its own client later.
- Web panel BFF proxying.
- Turning provider failures into expected-error unions. Provider failures stay infrastructure failures (exceptions, 500 through the global handler), as today.
- New configuration settings. Resilience defaults live in code.

## Anti-goals

- A base class that every provider client inherits and that grows flags for each of them.
- Logging request or response bodies or headers (tokens, emails).
- Retrying a request whose repetition could change state twice.
- Mutating shared `HttpClient` state (`DefaultRequestHeaders`, `BaseAddress`) per call.

## Constraints

- `backend.md` adds building blocks only when a second module needs them. This design adds `ApiClient` with a single consumer, so it needs a new ADR that records the exception and the outbound HTTP rule. The ADR also updates `backend.md`.
- New package `Microsoft.Extensions.Http.Resilience` (MIT; depends on Polly, BSD-3-Clause; both on the ADR-0011 allowlist). Free, no hosting cost.
- C# rules: no reflection when a typed alternative exists (hence `JsonTypeInfo<T>`, keyed services), services with explicit constructors, `ILogger` extension calls with `AutoLoggerMessage`, methods around 10 lines.
- Architecture tests must keep passing; this design adds a rule, it never weakens one.

## Approaches

| Approach | Trade-off | Outcome |
|---|---|---|
| A. Composition: sealed generic `ApiClient` plus provider clients that hold it | One or two more classes than inheritance; each layer testable alone; safe for singletons | Picked by the owner |
| B. Inheritance: abstract `ApiClient` with protected `Get`/`Post`/`Delete`, `ZitadelClient : ApiClient` | Fewer classes; base grows with per-provider flags, harder to substitute in tests (the eCube example shows mutable default headers and three near-copies of the send method) | Rejected |
| C. Only `DelegatingHandler`s plus `HttpClient` extension methods | Most .NET-native; the "one exception, one decoding" rule is only a convention, and throwing handlers break JwtBearer and discovery on the shared client | Rejected |

Resilience: owner chose to add it now (over "timeout only" and "no behavior change").

Clients: owner chose two named clients for the identity provider (sign-in path and management) over one shared client, so the management API cannot open the circuit breaker or spend the timeout budget of sign-in.

## Design

### Building block: `GameOver.BuildingBlocks.Infrastructure/Http/`

- `ApiRequest` (record): `Method`, `Uri` (always absolute; clients have no `BaseAddress`, because the base usually comes from start-validated options that are not available at `HttpClient` registration), optional `Operation` (stable name for logs and errors, for example `zitadel.users.delete`), optional body, extra headers, optional Bearer token, `AcceptedStatuses` (non-2xx statuses that count as success, for example 404 on an idempotent delete), `Retryable` (opt-in retry for a non-idempotent method). Bodies: JSON body with its `JsonTypeInfo`, form body, or empty JSON object. Exact shape (factory methods versus `required` properties, how bodies are modeled) is the builder's call; it must not need `object` plus reflection to serialize.
- `ApiClient` (public sealed): holds `IHttpClientFactory` and its client name, calls `CreateClient(name)` per send, so it is safe as a singleton. Methods: `Send(ApiRequest, CancellationToken)` returning `HttpStatusCode` and `Send<TResponse>(ApiRequest, JsonTypeInfo<TResponse>, CancellationToken)` returning `TResponse`. It builds the `HttpRequestMessage`, stores `Operation` and `Retryable` in `HttpRequestMessage.Options`, sends, checks the status against 2xx plus `AcceptedStatuses`, and deserializes. Every failure becomes `ExternalApiException`: unexpected status, `HttpRequestException`, timeout (`TimeoutRejectedException` or `TaskCanceledException` not caused by the caller's token), circuit open (`BrokenCircuitException`), invalid or empty JSON. Cancellation by the caller's token stays `OperationCanceledException`.
- `ExternalApiException` (public sealed): client name, method, operation, status code when there was a response; inner exception when there was one. The message holds only those values, never bodies, headers, or query strings.
- `ApiHttpLogger` (`IHttpClientLogger`): logs start at Debug, success at Information, failure status and exceptions at Warning, with method, host, operation (or absolute path when the request has no operation, as for framework consumers), status, and elapsed milliseconds. Never query strings, headers, or bodies. It is registered with the default `wrapHandlersPipeline: false`, so it logs each attempt after the module's handlers ran: with `BackchannelHandler` the logged host is the backchannel address (builder's call, recorded here).
- Registration: `services.AddApiClient(name, configureResilience?)` returns `IHttpClientBuilder` so a module can add its own handlers. It registers the named client with `RemoveAllLoggers()` then `AddLogger<ApiHttpLogger>()`, the standard resilience handler (with the optional `Action<HttpStandardResilienceOptions>` applied over the defaults), and a keyed singleton `ApiClient` with key `name`. Consumers take `[FromKeyedServices(name)] ApiClient`.
- Resilience: `AddStandardResilienceHandler` with defaults (total 30 s, attempt 10 s, 3 retries with exponential backoff and jitter, circuit breaker), each client may tighten them. Each named client has its own pipeline, so its own circuit breaker and timeout budget. Retry `ShouldHandle` keeps the default transient conditions and additionally requires that the request is safe to repeat: method `GET`, `HEAD`, `OPTIONS`, `PUT`, or `DELETE` (idempotent per RFC 9110), or the request's `Retryable` option is set. Framework consumers send `GET`, so they get retries. Tests reduce delays through the handler's named options instead of waiting for real backoff.

### Identity module

- Two named clients (owner decision), so a failing management API cannot open the circuit for sign-in:
  - `identity-provider` (`IdentityProviderHttpClient.Name`, unchanged): the sign-in path. Discovery and JWKS (framework consumers, raw `HttpClient`) and userinfo (`ApiClient`). Tighter resilience: total timeout about 10 s, attempt timeout about 3 s; exact values are the builder's call within that range.
  - `identity-provider-management` (new constant next to `Name`): management token and Management API, standard defaults (30 s total, 10 s per attempt).
  - `IdentityInfrastructureBootstrap` registers both with `services.AddApiClient(...).AddHttpMessageHandler<BackchannelHandler>()` instead of `AddHttpClient(...)`. Framework consumers keep calling `IHttpClientFactory.CreateClient(IdentityProviderHttpClient.Name)`.
- `ZitadelClient` (new, internal, `IdentityProvider/Zitadel/`): composes the management `ApiClient` and `ZitadelManagementTokens`. Builds absolute URIs from `Authority`, adds the management Bearer token, escapes path segments and rejects dot segments, names operations, and exposes typed methods: `DeleteUser` (404 accepted), `SearchSessions` (`Retryable`: a read-only search sent as `POST`), `DeleteSession`. Owns the Zitadel DTOs and their `JsonSerializerContext`.
- `ZitadelAccounts` keeps the `IIdentityProviderAccounts` logic (issuer check, session rounds) on top of `ZitadelClient`; it no longer touches HTTP.
- `ZitadelManagementTokens` sends the token request through the management `ApiClient` directly (form body, `Retryable`: getting a second token is harmless), with a token response DTO. Assertion creation and caching stay as they are. It cannot use `ZitadelClient`, which depends on it.
- `OidcUserInfoClient` sends the userinfo request through the sign-in `ApiClient` with the absolute endpoint from discovery and a userinfo DTO (snake_case names). HTTPS check, cache, and in-flight deduplication stay. The shared fetch still runs with `CancellationToken.None`; the resilience total timeout now bounds it.
- `ZitadelAccounts.EnsureSuccess` and the hand-written `JsonDocument` parsing are removed.

### Enforcement and docs

- New ADR (next number, 0025) "Outbound HTTP through a shared API client": the decision above, the building-blocks exception, and the rule that module code sends HTTP only through `ApiClient`, with framework consumers (handlers, document retrievers, authentication backchannels) taking a raw named client.
- `backend.md`: add the outbound HTTP rule and the building-blocks exception, linking the ADR. ADR index updated.
- Architecture test (addition only): module types may not call `HttpClient.SendAsync` or `HttpClient.Send`, or create `HttpRequestMessage`, except types deriving from `DelegatingHandler`. The builder settles the exact rule and exemptions to fit NetArchTest-style checks in `GameOver.ArchitectureTests`.
- Story docs for S06 mention the refactoring where they describe the provider adapter.

## Behavior to preserve

- `DeleteAccount`: 404 from `DELETE /v2/users/{id}` counts as success; issuer must match the configured authority.
- `EndSessions`: at most 10 search-and-delete rounds, then a final search; a response without `sessions` means none; a session without `id` is a malformed response (now `ExternalApiException`).
- `DELETE /v2/sessions/{id}` sends the JSON body `{}`.
- Token request: same grant type, scope, assertion claims, and cache until one minute before expiry; empty token or non-positive `expires_in` is a malformed response.
- Userinfo: HTTPS required outside Development and Testing; cache per token hash until `cacheUntil`; one shared fetch per token.
- Requests to the provider's public origin still go to `BackchannelAddress` with the public `Host` header.

## Testing

- Unit tests for `ApiClient`: accepted statuses, unexpected status, network failure, timeout, invalid JSON, caller cancellation passes through, no body or header in exception messages.
- Unit tests for the retry predicate: idempotent methods retried, `POST` not retried unless `Retryable`, framework `GET` retried.
- Logger test with fake logging: no query string, header, or body in any record.
- Existing integration tests (`ZitadelAccountsTests`, `OidcUserInfoClientTests`, `BackchannelHandlerTests`, parent token tests) keep passing; adapt only their setup: test hosts that replace the primary handler of `identity-provider` also replace it for `identity-provider-management`, resilience delays go to zero, and `OidcUserInfoClientTests` expects `ExternalApiException` where it expects `HttpRequestException` today (the only test that asserts the exception type).
- A test that a failing management client does not affect the sign-in client (separate pipelines).
- Inspection gate and CSharpier per repository rules.

## Left to the builder

- Exact `ApiRequest` shape and body modeling, within the constraints above.
- Whether provider DTOs live in one `JsonSerializerContext` per provider client or per module.
- Exact log levels per event if fake-logging tests show noise, keeping "no personal data".
- Exact architecture test formulation and exemptions.

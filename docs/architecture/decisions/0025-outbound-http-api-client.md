# ADR-0025: Outbound HTTP through a shared API client

Status: Accepted

Owner decisions of 2026-12-12: all outbound HTTP of the server goes through one generic client, resilience is added now, and the identity provider gets two named clients. Written during E02-F05-S06.

## Context

- Outbound HTTP exists only in the Identity module (calls to the identity provider, [ADR-0024](0024-external-identity-provider.md)). Each class built its own requests, checked statuses, parsed JSON by hand, and reported failures in its own way: three different failure messages, no shared JSON settings, no timeouts beyond the 100 s `HttpClient` default, no retries, no HTTP logging.
- The owner wants one place that defines this behavior for the whole server, now and for future integrations.
- [Backend rules](../../../.agents/rules/backend.md) add building blocks only when a second module needs them. The client has one consumer today, so the exception needs a recorded decision.
- Framework code (JwtBearer backchannel, OIDC discovery, JWKS retrieval) needs a raw `HttpClient` and cannot use a typed API client.

## Decision

### One generic `ApiClient`

- `GameOver.BuildingBlocks.Infrastructure/Http/` holds a sealed, provider-neutral `ApiClient`, internal and used through its public interface `IApiClient`. It owns the request model (`ApiRequest`), JSON encoding and decoding, and the single failure type `ExternalApiException`. Provider clients compose it and add only what is provider specific: base address, authentication, path rules, DTOs. `ZitadelClient` is the first.
- `ApiRequest` has an absolute `Uri` (clients have no `BaseAddress`, because the base usually comes from start-validated options), a required `Operation`, a body (JSON through `JsonTypeInfo<T>`, form, or an empty JSON object), extra headers, an optional Bearer token, `AcceptedStatuses` (non-2xx statuses that count as success, for example 404 on an idempotent delete), and `Retryable`.
- `Operation` is a stable name such as `zitadel.users.delete`. Logs and exception messages name the operation, never the path, so provider subjects in URIs never reach logs.
- `Send(ApiRequest, CancellationToken)` returns the status code. `Send<TResponse>(ApiRequest, JsonTypeInfo<TResponse>, CancellationToken)` returns the decoded DTO and rejects a request with `AcceptedStatuses` (`ArgumentException`), because an accepted non-2xx response has no body to decode.
- No reflection-based JSON: every body goes through a `JsonTypeInfo` of a source-generated `JsonSerializerContext`.
- Every failure becomes `ExternalApiException`: unexpected status, `HttpRequestException`, timeout, open circuit, invalid or empty JSON. The message holds the client name, method, operation, and status, never bodies, headers, or query strings. Cancellation by the caller's token stays `OperationCanceledException`. Provider failures remain infrastructure failures (500 through the global handler), not expected-error unions.
- `services.AddApiClient(name, configureResilience?)` registers the named client and a keyed singleton `IApiClient` (`[FromKeyedServices(name)]`), and returns the `IHttpClientBuilder` so a module adds its own handlers (the identity clients add `BackchannelHandler`).

### Module rule

- Module code sends HTTP only through `ApiClient`. Framework consumers (handlers, document retrievers, authentication backchannels) take a raw `HttpClient` from `IHttpClientFactory` with the same client name, so they share the handlers, logging, and resilience pipeline. Types deriving from `DelegatingHandler` may use `HttpRequestMessage` and `HttpResponseMessage`.
- Building-blocks exception: `ApiClient` is added to `GameOver.BuildingBlocks.Infrastructure` with one consumer (Identity), before a second module needs it. Reason: one owner-approved definition of outbound HTTP behavior is the point of the building block, and a copy per module would be the problem it removes. Other building blocks still wait for a second module.

### Resilience now

- Every client uses the standard resilience handler from [HTTP resilience](https://learn.microsoft.com/en-us/dotnet/core/resilience/http-resilience): total timeout 30 s, attempt timeout 10 s, 3 retries with exponential backoff and jitter, circuit breaker. A client may tighten the defaults through `configureResilience`. Each named client has its own pipeline, so its own circuit breaker and timeout budget. The handler's options are named `"<client name>-standard"`; test hosts set a zero retry delay through them. `AddApiClient` also sets `HttpClient.Timeout` to the client's total timeout, because `HttpClient` buffers the response body after the pipeline returns and only that timeout bounds a body that stalls after the headers.
- Retry rule: the retry predicate keeps the default transient conditions and also requires that the request is safe to repeat: method `GET`, `HEAD`, `OPTIONS`, `PUT`, or `DELETE` (idempotent per [RFC 9110 section 9.2.2](https://www.rfc-editor.org/rfc/rfc9110#section-9.2.2)), or `ApiRequest.Retryable` is set. A `POST` is retried only when its author states that repeating it is harmless (a read-only search sent as `POST`, a second token request).

### Two identity clients

- `identity-provider` (`IdentityProviderHttpClient.Name`): the sign-in path. Discovery, JWKS, the JwtBearer backchannel (raw `HttpClient`), and userinfo (`ApiClient`). Tighter resilience: total timeout 10 s, attempt timeout 3 s. Discovery, JWKS, and the backchannel now also get retries, the attempt timeout, and the logger.
- `identity-provider-management` (`IdentityProviderHttpClient.Management`): the management token and Management API, standard defaults.
- Separate pipelines mean a failing management API cannot open the circuit breaker or spend the timeout budget of sign-in.

### Logging rule

- `ApiHttpLogger` (`IHttpClientLogger`) replaces the default HTTP logging (`RemoveAllLoggers()`). It logs start at Debug, success at Information, and failure statuses and exceptions at Warning, with method, host, operation, status, and elapsed milliseconds. Never query strings, headers, or bodies.
- It is registered with `wrapHandlersPipeline: false`, so it logs each attempt after the module's handlers ran (with `BackchannelHandler` the logged host is the backchannel address).
- A request without an operation (a framework consumer) logs the absolute path, which carries no identifiers (discovery and JWKS paths are fixed).

### Enforcement

- Architecture rule `CodeRules.OutboundHttpViolations` in `GameOver.ArchitectureTests`: types in module namespaces (not building blocks) may not depend on `HttpRequestMessage` or `HttpResponseMessage`, and may not call members of `HttpClient` or `HttpMessageInvoker`; passing a raw `HttpClient` to a framework consumer stays allowed. Types deriving from `DelegatingHandler` are exempt through a custom predicate, because ArchUnitNET cannot express assignability to an external type. The rule only adds a check; no existing rule is weakened.
- Architecture rules `PollyPackageRules.DirectReferenceViolations` and `CodeRules.PollyUsageViolations` enforce the Polly rule below. They read the build and source files under `src/`, Windows and test projects included.
- [Backend rules](../../../.agents/rules/backend.md) carry the outbound HTTP rule.

### Package and licenses

- `Microsoft.Extensions.Http.Resilience` 11.1.0 ([NuGet](https://www.nuget.org/packages/Microsoft.Extensions.Http.Resilience/11.1.0), MIT) depends through `Microsoft.Extensions.Resilience` 11.1.0 (MIT) on `Polly.Core`, `Polly.Extensions`, and `Polly.RateLimiting` 8.7.0 (BSD-3-Clause). Both licenses are on the [ADR-0011](0011-license-agpl.md) allowlist. The package runs inside the API and adds no hosting cost, so [cost-model.md](../cost-model.md) does not change.
- Polly license (checked 2026-12-23, E01-F01-S08): every release from 8.7.0 to the latest, 8.9.1, is available under BSD-3-Clause ([package](https://www.nuget.org/packages/Polly.Core/8.9.1), [repository](https://github.com/App-vNext/Polly/blob/main/LICENSE)), and the project states that the license is not changing. Since 2026-11-16 Polly takes part in the Open Source Maintenance Fee: US $20 per month for companies that earn at least US $20,000 from a product that uses it. The fee applies only to the next major version released after that date and only to direct references; a dependency through `Microsoft.Extensions.Http.Resilience` is named as not covered ([announcement](https://thepollyproject.org/2026/07/14/polly-osmf-announcement.html)). A direct dependency is a `PackageReference`; `using` statements do not make one ([OSMF](https://opensourcemaintenancefee.org/consumers/which/)).
- Polly rule (owner decision of 2026-12-23, replaces the one of 2026-12-20): the resilience package stays, and Polly comes only through it. No project under `src/`, test projects included, has a `PackageReference` or `GlobalPackageReference` to `Polly` or `Polly.*`, or a global `Using` item for its namespaces. The same applies to `Microsoft.Extensions.Http.Polly`, the older Microsoft integration package, which brings in Polly 7 ([nuspec](https://api.nuget.org/v3-flatcontainer/microsoft.extensions.http.polly/11.0.1/microsoft.extensions.http.polly.nuspec)). A `PackageVersion` entry is allowed, because it can replace a vulnerable transitive version without a direct reference.
- Code names Polly types only in the `Http` folders of `GameOver.BuildingBlocks.Infrastructure` and `GameOver.Windows.Infrastructure` ([ADR-0029](0029-windows-client-server-connection.md)) and in the `Http` folders of their tests (`GameOver.BuildingBlocks.UnitTests`, `GameOver.Windows.IntegrationTests`).
- Review trigger: when an update of `Microsoft.Extensions.Http.Resilience` brings a new major version of Polly, check its license and fee terms again before merging. The CI license check sees a changed license, not a fee. Microsoft has not said which Polly version its packages will use ([dotnet/extensions#7719](https://github.com/dotnet/extensions/issues/7719), open on 2026-12-23).

## Alternatives

| Approach | Trade-off | Outcome |
|---|---|---|
| A. Composition: sealed generic `ApiClient` plus provider clients that hold it | A class or two more than inheritance; each layer testable alone; safe as a singleton | Chosen |
| B. Inheritance: abstract `ApiClient` with protected `Get`/`Post`/`Delete`, `ZitadelClient : ApiClient` | Fewer classes; the base grows flags for each provider and is harder to substitute in tests | Rejected |
| C. Only `DelegatingHandler`s plus `HttpClient` extension methods | Most .NET-native; "one exception, one decoding" is only a convention, and throwing handlers break JwtBearer and discovery on the shared client | Rejected |

- Timeout only, or no behavior change, instead of full resilience: rejected by the owner. Retries and a circuit breaker are cheap now and expensive to retrofit.
- One named client for the whole identity provider: rejected by the owner, because the management API could open the circuit or spend the timeout budget of sign-in.
- Retry every method: rejected, a repeated non-idempotent request could change state twice.
- Wait for a second module before creating the building block ([backend rules](../../../.agents/rules/backend.md)): rejected for this block, see the exception above.
- Keep the resilience package but remove every Polly type: rejected by the owner. `GetRequestMessage()`, which the retry rule needs, is itself in the `Polly` namespace, and a timeout and an open circuit could no longer be told apart by exception type. It brings no licensing benefit.
- Replace the resilience package with [Fences](https://github.com/BrighterCommand/Fences) (BSD-3-Clause fork of Polly) or an own handler: rejected by the owner. We would maintain a replacement for the standard handler without a licensing need.

## Consequences

- One definition of request shape, decoding, failures, logging, and resilience for all outbound HTTP; a new integration writes a provider client and DTOs only.
- Discovery, JWKS, and the JwtBearer backchannel now retry and time out after 3 s per attempt. A slow provider fails sign-in validation sooner than the 100 s default.
- Provider failures surface as `ExternalApiException` (500), not `HttpRequestException` or `JsonException`.
- Tests that replace the primary handler of `identity-provider` also replace it for `identity-provider-management` and set zero retry delay through the `"<client name>-standard"` options.
- A new package to keep patched. No change to hosting cost.
- Polly stays a transitive dependency, and its types stay inside the HTTP client folders, so the code that depends on it is easy to find.
- Out of scope: the design of Windows service and agent HTTP (its own offline-first rules, see [ADR-0029](0029-windows-client-server-connection.md)), except the Polly rule in Package and licenses, which covers all of `src/`; and web panel BFF proxying.

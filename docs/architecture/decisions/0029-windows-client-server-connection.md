# ADR-0029: Windows client connection to the server

Status: Accepted

Owner decisions of 2026-12-20. Written during E01-F03-S04. Decision 1 updated on 2026-12-23 (E01-F01-S08): the resilience package is allowed.

## Context

- The Windows service needs a connection to the server for pairing and sync. [ADR-0025](0025-outbound-http-api-client.md) excludes the Windows client from the shared server `ApiClient`, because the client has its own offline-first rules.
- A developer needs visible proof that the service reaches the API running locally. A setting alone was rejected by the owner as not a real proof.
- The Windows client cannot reference server projects ([ADR-0014](0014-clean-architecture-modules.md)).

## Decision

1. The Windows client has its own lean HTTP layer: options with validation and a reachability port in `GameOver.Windows.Application`; a generic API client, the server adapters, and an HTTP logger in `GameOver.Windows.Infrastructure`; a hosted service in `GameOver.Windows.Service`. `GameOver.Windows.Infrastructure`, and no other Windows project, may use `Microsoft.Extensions.Http.Resilience`. Polly comes only through it, and its types stay in the `Http` folder ([ADR-0025](0025-outbound-http-api-client.md), Package and licenses). It is not referenced yet: the only call has no retries (decision 5).
   - Adapters send HTTP only through `IApiClient` (`GameOver.Windows.Infrastructure/Http`), never through `IHttpClientFactory` or `HttpClient` directly. The client will call more than one host: our server now, the identity provider for device tokens later ([ADR-0024](0024-external-identity-provider.md)). Each host is one named client registered with `AddApiClient(name)` (timeout and logger of decision 4) and injected as `[FromKeyedServices(name)] IApiClient`; the server is `ServerHttpClient.Name` with `Server:BaseUrl` as base address. It follows the composition shape of the server `ApiClient` ([ADR-0025](0025-outbound-http-api-client.md)) without sharing its code.
   - An `ApiRequest` has a method, a URI, and a required operation name for the logger. A client with a base address takes only a relative path (no leading slash), so a request cannot leave the configured host; a client without one (an address learned at runtime, such as the provider endpoint from the pairing response) takes only an absolute URI.
   - Transport failures are expected values, not exceptions (offline-first, [ADR-0013](0013-expected-errors-as-unions.md)): `Send` returns `union ApiResponse(ApiReplied, ApiUnavailable)`. `ApiReplied` carries any status code, success or not; `ApiUnavailable` carries `ConnectionFailed` (`HttpRequestException`) or `Timeout` (a cancellation the caller did not request). Cancellation by the caller stays `OperationCanceledException`. This differs from the server, where `ApiClient` throws `ExternalApiException`, because there an outbound failure is an infrastructure failure.
   - Request bodies, response bodies, and the bearer token are added to `ApiRequest` and `IApiClient` by the first story that needs them, not by a single adapter.
2. The server address is the setting `Server:BaseUrl`. The base `appsettings.json` has no value. The service does not start in `Production` without it, and the failure names `Server:BaseUrl`.
3. Validation of `Server:BaseUrl` (follows the `PublicBaseUrl` rule text of [ADR-0023](0023-identity-pages-on-api.md) as the client's own rules, written here because the client cannot reference server code): required; absolute URI; scheme `https`, or `http` only in the `Development` environment (any host); origin only (path empty or `/`, no query, no fragment); no user information. Every failure stops startup through options validation at start.
4. Every named client has a 30-second timeout. Its logger replaces the default HTTP logging and writes method, host, operation name, status, and elapsed time at Debug, never the path, query, headers, or bodies.
5. At startup the service checks once whether the server is reachable with `GET {BaseUrl}/health/live`, in the background after the host started, and logs the outcome (Information for reachable, Warning for unreachable). No retries. The outcome never stops or delays the service, and the check observes the stopping token.
6. `src/windows/GameOver.Windows.Service/appsettings.Development.json` points to `http://localhost:5080` (the API launch profile URL, [ADR-0019](0019-local-development-configuration.md)) and is excluded from the publish output. The launch profile `GameOver.Windows.Service` runs `--console --environment Development`.
7. The machine file and the command line may override `Server:BaseUrl`: both are written only by an administrator ([overview](../overview.md), section 6.5). Environment variables are not read.

## Alternatives

| Approach | Trade-off | Outcome |
|---|---|---|
| A. Own lean HTTP layer in the Windows client | Some ideas of ADR-0025 are written again in client code | Chosen |
| B. Move the server `ApiClient` into a shared library for server and client | One HTTP behavior everywhere, but ADR-0025 excludes the client, it needs a code move out of `BuildingBlocks`, architecture test changes, and the server retry policy does not fit the client | Rejected |
| C. Plain `HttpClient` inside a hosted service | Fastest, but the pairing story would rebuild the client | Rejected |

## Consequences

- The pairing story (E04-F01-S03) and the sync client (E06-F06-S02) add their calls, tokens, and the offline retry rules to this ADR. Each chooses its retry policy, with `Microsoft.Extensions.Http.Resilience` as an option. Retries inside the HTTP client multiply with the retries of the offline queue, so the sync story designs both together.
- If the API starts after the service, the service notices only after a restart.
- No hosting cost.

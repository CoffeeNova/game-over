# Windows client against local API: design

Story: E01-F03-S04
Communication: comm/e01-f03-s04 (file `communication.md`, script `.agents/scripts/story-comm.sh`)

## Intent

A developer starts the Windows service in console mode against the API running locally and sees in the log that the service reaches it. The story also lays the outbound HTTP foundation of the service, which E04-F01-S03 (pairing on the PC) and E06-F06-S02 (sync client) extend. A setting alone was rejected by the owner as not a real proof.

## Goals

- `Server:BaseUrl` setting for the service, validated at startup.
- A named `HttpClient` for the server with a 30-second timeout and logging without query strings, headers, or bodies.
- At startup the service checks once whether the server is reachable with `GET {BaseUrl}/health/live` and logs the outcome. It never fails or blocks startup because of the outcome.
- A committed dev configuration and launch profile, so `dotnet run`, Rider, and Visual Studio start the service in console mode against `http://localhost:5080`.
- Documentation in `docs/operations/local-development.md`.

## Non-goals

- Start pairing or any `/api/v1` call (E04-F01-S03: needs the protected key storage of E06-F05-S01 and the code display of E07-F07-S01).
- Retries, backoff, offline queue, periodic checks (E06-F06-S02). If the API starts after the service, the service notices only after a restart.
- Tokens and authentication (E04-F01-S03).
- A production server address (E01-F05, the installer of E12).
- Changes to the server `ApiClient` (ADR-0025) or Polly use in it (E01-F01-S08).

## Anti-goals

- The service must not stop, crash, or delay its startup when the server is down: the client is offline-first.
- No Polly and no `Microsoft.Extensions.Http.Resilience` in any Windows project (owner decision of 2026-12-20, ADR-0025 Package and licenses).
- No environment variables as a configuration source (overview 6.5).
- The dev address must not reach children's PCs: `appsettings.Development.json` is not in the publish output.

## Approaches

| Approach | Trade-off | Outcome |
|---|---|---|
| A. Own lean HTTP layer in the Windows client: options with validation, named `HttpClient` with timeout and own logger, reachability port and a startup check | Some ideas of ADR-0025 are written again in client code; S03 and sync add their calls on top | Chosen by the owner |
| B. Move the server `ApiClient` into a shared library for server and client | One HTTP behavior everywhere; but ADR-0025 excludes the Windows client (own offline-first rules), needs a new ADR, a code move out of `BuildingBlocks`, architecture test changes, and the server retry policy does not fit the client | Rejected |
| C. Plain `HttpClient` inside a hosted service | Fastest; S03 would rebuild the client, so the story adds almost nothing | Rejected |

The owner also rejected "only a value in the configuration" and chose `/health/live` over an `/api/v1` endpoint as the visible proof.

## Decisions

Owner decisions are marked (owner); the rest are designer calls the owner saw in the playback.

1. Reachability check through `GET {BaseUrl}/health/live` (owner). Once per start, no retries (designer). Timeout 30 seconds (owner).
2. `Server:BaseUrl` has no value in the base `appsettings.json` (owner). The service does not start in `Production` without it, and the failure names `Server:BaseUrl`. The value comes from `appsettings.Development.json`, `appsettings.machine.json`, or the command line.
3. Validation of `Server:BaseUrl` (designer, mirrors the `PublicBaseUrl` rules of ADR-0023, written again because the Windows client cannot reference server code): required; absolute URI; scheme `https`, or `http` only in the `Development` environment; origin only (scheme, host, optional port; path empty or `/`; no query, no fragment); no user information. Every failure stops startup through `ValidateOnStart` with a message naming the key and the rule.
4. Layers (designer, ADR-0014 Windows client):
   - `GameOver.Windows.Application` (`net11.0`): `ServerOptions` (section `Server`), its validator (`IValidateOptions<ServerOptions>`, constructed with an enum `ServerAddressPolicy { HttpsOnly, AllowHttp }` that the service host picks from its environment, so Application knows no environment names and needs no hosting package), the port `IServerReachability` with `Check(CancellationToken)` returning `union ServerReachabilityResult(ServerReachable, ServerUnreachable)`. `ServerReachable` carries the status code and elapsed time; `ServerUnreachable` carries a reason enum (`Timeout`, `ConnectionFailed`, `UnexpectedStatus`) and the status code when there was one. The validator lives here so every variant is a unit test in `GameOver.Windows.UnitTests`.
   - `GameOver.Windows.Infrastructure`: the named `HttpClient` (`Microsoft.Extensions.Http`), the adapter implementing `IServerReachability`, and an `IHttpClientLogger`. The adapter maps `HttpRequestException` to `ConnectionFailed`, a timeout to `Timeout`, a non-2xx status to `UnexpectedStatus`; cancellation by the caller's token stays `OperationCanceledException`.
   - `GameOver.Windows.Service`: a hosted service that starts the check in the background after the host started (startup is not blocked) and observes the stopping token, so the 10-second graceful stop still holds.
5. Logging (designer): the HTTP logger replaces the default HTTP logging (`RemoveAllLoggers()`) and logs method, host, operation `server.health.live`, status, and elapsed milliseconds at Debug only; never path with query, headers, or bodies. The hosted service owns the visible record: Information for reachable (status, elapsed), Warning for unreachable (reason, status if any), without the exception object, so the Event Log gets one short entry per start. Templates are structured; no user or machine names.
6. Dev configuration (designer): `src/windows/GameOver.Windows.Service/appsettings.Development.json` with `"Server": { "BaseUrl": "http://localhost:5080" }` (the API launch profile URL, ADR-0019), copied to the build output for `dotnet run`, excluded from publish (`CopyToPublishDirectory="Never"`).
7. Launch profile (designer): `src/windows/GameOver.Windows.Service/Properties/launchSettings.json`, profile `GameOver.Windows.Service`, `commandName: Project`, `commandLineArgs: --console --environment Development`. The service reads no environment variables, so the profile sets none.
8. Machine file and command line may override `Server:BaseUrl` (designer): both are written only by an administrator (overview 6.5).
9. Documentation goes to `docs/operations/local-development.md`, not `AGENTS.md` (owner): the story's acceptance criterion changes to "documented in `docs/operations/local-development.md`".
10. New ADR-0029 "Windows client connection to the server" (owner) records decisions 1 to 8 and that the Windows client has its own HTTP layer, with alternatives A to C. S03 and E06-F06-S02 extend it. ADR-0025 Out of scope links to it; overview 6.5 gets one line with the link; the ADR index in `docs/architecture/decisions/README.md` lists it.
11. Polly (owner, already applied on this branch): ADR-0025 records "Polly only transitively"; new story E01-F01-S08 checks Polly's license and removes direct use of Polly types from the server. Not part of the implementation of this story.

## Acceptance criteria and tests

Test names follow `csharp-style.md`; exact names are the developer's call. Levels follow `.agents/rules/tests.md`.

| # | Criterion | Test | Level |
|---|---|---|---|
| 1 | The validator accepts `https://host`, `https://host:8443/`, and `http://localhost:5080` in `Development` | `ServerOptionsValidator` cases | Unit (`GameOver.Windows.UnitTests`) |
| 2 | The validator rejects: missing or empty, relative, `http` outside `Development`, other schemes, path other than `/`, query, fragment, user information; each message names `Server:BaseUrl` | `ServerOptionsValidator` cases, one per rule | Unit |
| 3 | The host does not start in `Production` without `Server:BaseUrl` and the error names the key (startup options validation) | Host built with `ServiceHostFactory.CreateBuilder`, `StartAsync` throws `OptionsValidationException` | Integration (`GameOver.Windows.IntegrationTests`) |
| 4 | The adapter returns `ServerReachable` with status for a 2xx on `/health/live` and requests exactly `{BaseUrl}/health/live` | Adapter with a stub handler | Integration project, no Docker (Infrastructure targets `net11.0-windows`, so no unit test project can reference it) |
| 5 | The adapter returns `ServerUnreachable` with `UnexpectedStatus` (503), `ConnectionFailed` (`HttpRequestException`), and `Timeout` | Adapter with a stub handler; timeout through a short test timeout or a handler that throws the timeout | Integration project, no Docker |
| 6 | The adapter rethrows `OperationCanceledException` when the caller's token is canceled | Adapter with a hanging stub handler | Integration project, no Docker |
| 7 | The named client has a 30-second timeout | Resolve the client from the host built by `ServiceHostFactory`, assert `Timeout` | Integration project |
| 8 | The check logs Information for reachable and Warning for unreachable, and logs nothing when stopped mid-check | The hosted service class with a substituted port and `FakeLogger` (in the integration project only because no unit project can reference the `net11.0-windows` service) | Integration project, no host |
| 8a | The running host registers the check: Information against a stub in `Development` with an `http` address, Warning against a closed local port in `Production`, and keeps running | Host with test registrations and `AddFakeLogging` | Integration |
| 9 | The host stops within 10 seconds while the check hangs | Host with a hanging stub handler, `StopAsync` completes before the shutdown timeout and the check observes the token | Integration |
| 10 | Logs hold no user name or machine name; the HTTP logger writes host and operation, never the path, query, headers, or body | Host test that waits for the check's record, then asserts no user or machine name; HTTP logger test with a captured logger and a request whose URI has a query | Integration |
| 11 | `appsettings.Development.json` is in the build output and not in the publish output | Manual check (`dotnet build` and `dotnet publish` of the service), recorded in the story notes | Manual |
| 12 | With the dev compose stack and the API running, the launch profile and `dotnet run --project windows/GameOver.Windows.Service --launch-profile GameOver.Windows.Service` log "reachable"; with the API stopped they log "unreachable" and keep running | Manual check on Windows, recorded in the story notes | Manual |
| 13 | `local-development.md` documents the command, the profile, the dev config, the expected log lines, and overriding the address through the machine file or command line | Review | Docs |

Existing host tests (`ServiceLoggingTests`, `ServiceHostFactoryTests` that start a host) start with `{}` as `appsettings.json`; after this story they must configure a valid `Server:BaseUrl` that the check cannot reach over the network (a closed local port, or a stub handler). Extend `ServiceHostFolders` instead of writing a parallel helper, and update the `tests.md` list when a helper is added or changed.

Security-sensitive scope: none of the AGENTS.md list (no auth, tokens, PIN, IPC, crypto). Negative tests for configuration are criteria 2 and 3; there is no family scope on the client, so no cross-family tests.

## Approvals

| Item | State |
|---|---|
| New ADR-0029 | Approved by the owner |
| ADR-0025 change (Polly only transitively) | Approved by the owner, applied on this branch |
| New story E01-F01-S08 | Approved by the owner, applied on this branch |
| Acceptance criterion of E01-F03-S04 changed to `local-development.md` | Approved by the owner |
| New dependency `Microsoft.Extensions.Http` for `GameOver.Windows.Infrastructure` (MIT, already in `Directory.Packages.props`, version 11.0.1) | Approved by the owner (playback); no new package version |
| `Microsoft.Extensions.Options` referenced directly by `GameOver.Windows.Application` (for `IValidateOptions<T>`; MIT, already in the graph transitively; adds a `PackageVersion` entry 11.0.1 matching `Microsoft.Extensions.Options.ConfigurationExtensions`) | Designer call, shown to the owner with the plan |
| `Microsoft.Extensions.Options.ConfigurationExtensions` (binding) and `stbychkov.AutoLoggerMessage` (logging, `csharp-style.md`) referenced by `GameOver.Windows.Infrastructure` (both MIT, already in `Directory.Packages.props`) | Designer call, no new package version |
| Rules change | None |
| New kind of child data | None |
| Hosting cost | None |

## Left to the developer

- Exact type and file names within the layers above, the union case names, and the log message wording.
- How a test simulates a timeout (short client timeout through test registrations or a throwing handler).
- How the integration tests replace the primary handler of the named client (the client name is an `internal` constant visible to the test project through `InternalsVisibleTo`).

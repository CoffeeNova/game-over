# Panel host with BFF sign-in design

Story: E09-F11-S01
Communication: branch `comm/e09-f11-s01`, file `communication.md`, script `.agents/scripts/story-comm.sh`, **local channel** (never on GitHub, see [Communication](#communication))

## Intent

The parent panel needs a server of its own that signs the parent in and holds the tokens, because a refresh token readable by browser scripts gives lasting control over a family ([ADR-0016](../../architecture/decisions/0016-web-panel-bff.md)). This story builds that server, `GameOver.Web.Host`: it serves the panel, signs parents in with the identity provider, keeps the tokens in an encrypted cookie, renews them, and forwards `/api` and `/hubs` to the API. The owner may replace the Blazor panel later (for example with Angular), so the host's contract must not depend on the UI stack.

## Goals

- A parent opens `http://localhost:5090/auth/login`, signs in at Zitadel, returns to the panel, and calls of the panel to `/api/v1/...` work without the panel ever seeing a token.
- The session lasts while it is used at least once in 14 days, across tabs, reloads, browser restarts, and parallel requests. One rare exception is accepted, see [Accepted limits](#accepted-limits).
- Sign-out ends the session at the host and at the provider.
- Any UI that speaks HTTP can use the host: the contract is written down and tested without Blazor.

## Non-goals

- Panel UI: sign-in button, texts, navigation, CSP (E09-F01-S01).
- Container image, compose service, key ring storage, health endpoint, forwarded headers, provider backchannel address inside a container (E09-F11-S02, E01-F05).
- Calling `POST /api/v1/parents` after sign-in: the panel does it (E09-F01-S01).
- SignalR hubs in the API (E11-F01). `/hubs` forwarding is tested against a stub.
- "Sign out everywhere" (E02-F06), password confirmation before dangerous actions (not in the backlog).
- Automated browser scenarios (E15-F03).

## Anti-goals

- A token, or a URL containing one, in a response body or anywhere scripts can read it.
- A parent signed out because two requests raced.
- Blazor knowledge outside the one place that serves the panel files.
- A second copy of the session on a server (database, Redis).

## Constraints

- ADR-0016, [ADR-0017](../../architecture/decisions/0017-independent-web-panel.md), [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md). The host references no server project, so small pieces that `GameOver.Host` also has (configuration sources, logging filters, exception handler) are written again here. That is the stated reason for the copies.
- Zitadel names (scopes, claims) appear only in configuration, never in code.
- One host instance in the MVP. More instances must keep working, at worst with an occasional extra renewal attempt.

## Observed facts (2026-12-23, dev compose, Zitadel v4.22.0)

| Fact | How checked |
|---|---|
| A refresh token is issued only when the scope `offline_access` is requested | [Zitadel scopes](https://zitadel.com/docs/apis/openidoauth/scopes) and `NeedRefreshToken` in [auth_request.go](https://github.com/zitadel/zitadel/blob/v4.22.0/internal/api/oidc/auth_request.go) |
| A rotated refresh token is refused at once, the session stays active | [oidc_session_model.go](https://github.com/zitadel/zitadel/blob/v4.22.0/internal/command/oidc_session_model.go) |
| Two simultaneous renewals with one token can both succeed, only the later pair stays valid | Reported for v4.20.3 in [zitadel#13322](https://github.com/zitadel/zitadel/issues/13322), not reproduced by us |
| An unusable refresh token gets `400` with `error` = `invalid_request`, not `invalid_grant` | Live call with a malformed token. The answer for a rotated token was not observed |
| A wrong client secret gets `400` with `invalid_client` | Live call |
| The client secret is accepted in the form body (what the ASP.NET Core handler sends) although the client is set to HTTP Basic | Live call |
| Revocation of an unknown token answers `200` | Live call |
| Discovery has `revocation_endpoint` and `end_session_endpoint`, no pushed authorization endpoint | Live discovery document |
| End session with `id_token_hint` ends exactly that session without a page; without the hint Zitadel shows a Login V2 sign-out page | [auth_request.go](https://github.com/zitadel/zitadel/blob/v4.22.0/internal/api/oidc/auth_request.go) |
| Current Chrome and Edge keep `Secure` cookies with the prefix `__Host-Http-` on `http://localhost` | Headless run against a local server. Firefox and Safari not checked |
| Publishing a host that references the panel leaves the placeholder `#[.{fingerprint}]` in `index.html` and drops `index.html` and the fallback route from the static asset endpoints, so the published panel does not load. The same options in the host project do not help | Trial host on SDK 11; the placeholder part is also reported in [dotnet/runtime#121993](https://github.com/dotnet/runtime/issues/121993) |
| Without the placeholders and with `MapFallbackToFile`, the panel loads from build and publish output | Trial host, published output opened in headless Chrome |

## Decisions with the owner (2026-12-23)

1. **Paths are `/auth/*`, not `/bff/*`**: the name says what the paths do. `/signin-oidc` and `/signout-callback-oidc` stay, they are registered at Zitadel.
2. **`GET /auth/login` needs no CSRF header**: a browser navigation cannot send one. Another site can only start a sign-in, not plant its own session.
3. **WebSocket requests are checked by `Origin`**, which must equal the panel's origin, because the [browser API](https://developer.mozilla.org/en-US/docs/Web/API/WebSocket/WebSocket) cannot send custom headers. All other `/hubs` requests need the header.
4. **The host renews tokens, not the panel.** This is the usual BFF design ([OAuth 2.0 for Browser-Based Applications](https://datatracker.ietf.org/doc/html/draft-ietf-oauth-browser-based-apps), section 6.1.2.2), and a new UI stack then needs no token code. Rejected: a `/refresh` endpoint called by the panel (timer, retry after `401`, request queue, lock between tabs in every UI); a shared store (new component, server-side tokens).
5. **One renewal for all parallel requests, in the host's memory.** It starts 5 minutes before the access token expires, is not cancelled with the request that started it, and its result is kept until the new access token expires.
6. **A failed renewal never deletes the cookie.** While the access token is valid the request goes on with it. After that: `401` when the provider refused, `503` when it could not be reached.
7. **The cookie lives 14 days, extended by use.** A cookie that ends with the browser would protect little: Zitadel keeps its own session, so signing in again may not ask for a password.
8. **Sign-out revokes the refresh token and ends the provider session.**
9. **`GET /auth/user` returns only the parent's first name.** No email in the response or as a claim in the cookie.
10. **The panel's origin is a setting**, used for the redirect address and the `Origin` check, so a forged `Host` header has no effect.
11. **Blazor is confined to one place in the host, and the host's contract is documented in ADR-0016.**
12. **Real Zitadel is checked by one recorded manual run**, automation follows in E15-F03 (its harness starts the panel host image).
13. New dependencies: `Yarp.ReverseProxy` and `Microsoft.AspNetCore.Authentication.OpenIdConnect`, both MIT.
14. **Sign-out is a plain form post** to `/auth/logout`, protected by the `Origin` check, instead of a call with the CSRF header that returns the provider's address. Reason: that address contains the ID token (`id_token_hint`), and no token may reach scripts. The browser follows the redirect itself, and every UI stack can do it with a plain HTML form. Rejected: returning the address (exposes the ID token); a second one-time address with a short-lived cookie (keeps the header, but adds an endpoint and a cookie).

## Approaches

| Approach | Trade-off |
|---|---|
| **ASP.NET Core `OpenIdConnect` and `Cookie` handlers, YARP `MapForwarder`, own renewal code** (chosen) | Least code for sign-in and forwarding, no commercial library; renewal is ours to test |
| Duende BFF | Has renewal and sign-out, but is commercial and outside the ADR-0011 allowlist |
| `Microsoft.AspNetCore.Components.Gateway` (already used by `dotnet run` of the panel) | Serves files and proxies, but has no sign-in or token handling |

## HTTP contract

This section goes into ADR-0016.

| Request | CSRF check | Answers |
|---|---|---|
| `GET /auth/login?returnUrl=<local path>` | none | `302` to the provider. After sign-in `302` to `returnUrl`; a missing or non-local value becomes `/`. Any failure (provider unreachable, refused, cancelled, broken state) ends at `/?signIn=failed` |
| `GET /auth/user` | header | `200 { "name": "Anna" }`, `name` is `null` when the provider sends none; `401` without a session |
| `POST /auth/logout` (form post) | `Origin` | `302` to the provider's end-session address, which returns to `/`. Without a session: `302` to `/` |
| `/api/{**}`, `/hubs/{**}` | header; `Origin` for WebSocket | The API's answer; `401` without a session; `502` when the API is unreachable |
| other `/auth/{**}` | header | `404`, never the panel's page |
| anything else | none | A panel file, or the panel's `index.html` for a path without a file extension |

- CSRF header: `X-CSRF: 1`. `Origin` must equal the configured panel origin exactly; a missing `Origin` fails. A failed check answers `403` before authentication, so it never triggers a renewal.
- `503` on `/auth/user`, `/api`, and `/hubs`: the access token has expired and the provider cannot be reached. The panel shows an error and does not start a sign-in.
- `401` and `503` are never redirects. Error bodies are problem details without internals.
- `/auth/*` answers carry `Cache-Control: no-store`.

Every endpoint of the host declares its CSRF check. A test walks all endpoints and fails for one that declares nothing, except the panel's static files and `GET /auth/login`.

## Session

### Cookie

- Name `__Host-Http-gameover` (chunks get a suffix from ASP.NET Core). `Secure`, `HttpOnly`, `SameSite=Strict`, `Path=/`, no `Domain`, persistent for 14 days.
- Contents: `sub`, the first name (`given_name`, also accepted from userinfo), a random session ID that the host creates at sign-in and keeps through renewals, and the access, refresh, and ID token with the expiry time. Everything else the handler collects is dropped before the cookie is written.
- ASP.NET Core sliding expiration is **off**. A renewal writes the cookie and restarts the 14 days. Sliding expiration would write the cookie from a late request and put an old refresh token over the new one.
- The correlation and nonce cookies use `SameSite=Lax` with response mode `query`: the provider returns with a cross-site navigation.
- After the callback, the first page load does not carry the `Strict` cookie. This is fine: the page is static, and its own requests carry the cookie.

### Sign-in

Authorization code with PKCE `S256`, scopes `openid profile email offline_access` (standard OIDC names, fixed in code) plus the configured audience scope. `email` is requested because the API reads the email from userinfo with the same access token. `offline_access` brings the refresh token; the story notes miss it. A sign-in that returns no refresh token fails (`/?signIn=failed`) and is logged as Error, because such a session would end after 15 minutes. Inbound claim mapping off, tokens saved, userinfo read for the first name.

### No default authentication scheme

Only endpoints with the session policy read the cookie. A request for a static file must not start a renewal.

### Renewal

A singleton holds renewals by the SHA-256 hash of the refresh token that was used.

1. The session ID is marked as ended (see Sign-out): `401`. This check comes first on every request, also when the access token is still fresh.
2. The access token is valid for more than 5 minutes: use it.
3. Otherwise look up the refresh token. No entry: start a renewal and add it. An entry: wait for it. The check for an ended session and the adding are one atomic step, so exactly one renewal starts, and none starts for an ended session.
4. A renewal runs with its own 10 second timeout, independent of the request. A waiting request that is cancelled only stops waiting.
5. A successful result may itself be old (a very late request). Repeat from step 2 with the new tokens, so the request ends at the newest tokens the host knows. A request waits for at most one renewal: tokens from a renewal it waited for are used while they are valid, however little time they have left. Without this rule a provider with access tokens of 5 minutes or less would cause an endless loop.
6. Check the ended mark again, then write the newest tokens into the cookie.

Results of a renewal:

| Provider's answer | Meaning | Kept for | Request |
|---|---|---|---|
| `200` with valid tokens, including a new refresh token | renewed | until the new access token expires | goes on, cookie rewritten |
| `400` with `invalid_grant` or `invalid_request` | refused | 15 minutes | goes on while the old access token is valid, then `401` |
| `200` whose ID token is invalid or names another `sub` | refused, logged as Warning | 15 minutes | same |
| timeout, connection error, `5xx`, `429`, unreadable body | unavailable | 10 seconds | goes on while the old access token is valid, then `503` |
| `200` without a new refresh token | unavailable, logged as Error (the host requires a provider that rotates refresh tokens, as Zitadel does) | 10 seconds | same |
| other errors, for example `invalid_client` | unavailable, logged as Error (our configuration is wrong) | 10 seconds | same |

- If the answer has no new ID token, the old one stays. A new ID token is checked for issuer, audience, signature, and lifetime with the handler's own configuration.
- Expired entries are removed on access. Entries hold tokens in process memory only; nothing is written to disk or logs.

### Sign-out

1. Read the session without starting a renewal. None: `302` to `/`.
2. Mark the session ID as ended. From here no renewal can start for it. Then follow the renewal entries from the session's refresh token to the newest one, waiting for a running renewal.
3. Revoke the newest refresh token at the provider, 5 second timeout. A failure is logged and does not stop the sign-out.
4. Delete the cookie and redirect to the end-session endpoint with the newest ID token as `id_token_hint`.
5. When discovery is unavailable, the cookie is still deleted and the browser goes to `/?signOut=incomplete`: the provider session may still be alive, and the panel can say so.

A request of an ended session gets `401` and never writes a cookie, so neither a copy of the cookie nor a request that was in flight during sign-out brings the session back. Marks are kept 15 minutes, the longest life of an access token; after that the revoked refresh token stops the session.

### Accepted limits

Recorded as residual risks in security and privacy, except the first, which only costs a new sign-in:

- The browser closes, or the host restarts, after the provider rotated the refresh token and before the browser stored the new cookie. The host knows the new tokens for at most 15 more minutes, and not after a restart. After that the old cookie is refused and the parent signs in again. Keeping the links longer would hold tokens in memory for days to cover a rare case.
- The ended mark is lost on a host restart and is unknown to other instances. A copied cookie then works until its access token expires, at most 15 minutes.
- If the revocation call failed at sign-out, a copied cookie could be renewed after the mark is gone. The failure is logged as Warning. Whether ending the provider session also ends the refresh token was not checked.

## Forwarding

- `MapForwarder` for `/api/{**rest}` and `/hubs/{**rest}` to `Api:BaseAddress`, path and query unchanged.
- The request to the API carries no `Cookie`, no `X-CSRF`, and no `Authorization` from the browser; the host sets `Authorization: Bearer <access token>`. `Forwarded` and `X-Forwarded-*` headers from the browser are dropped, and `X-Forwarded-For` is set to the address of the connection. The `Host` header is the API's own.
- Both routes need the session policy, so `401` and `503` come from the host before anything is forwarded.
- The access token of an open WebSocket is the one from its start. Closing hub connections on token expiry belongs to E11-F01.

## Configuration

Read from environment variables, plus User Secrets (`gameover-web-host`) in `Development`, as in [ADR-0019](../../architecture/decisions/0019-local-development-configuration.md). All values are validated at startup and the error names the key.

| Key | Default | Rule | Local value |
|---|---|---|---|
| `Oidc:Authority` | none | absolute, `https` unless `Oidc:AllowInsecureHttp` | User Secrets, written today |
| `Oidc:ClientId`, `Oidc:ClientSecret` | none | not empty | User Secrets, written today |
| `Oidc:AudienceScope` | none | not empty, no whitespace | User Secrets, **new**: the bootstrap's `apply` writes `urn:zitadel:iam:org:project:id:<project ID>:aud` |
| `Oidc:AllowInsecureHttp` | `false` | local runs only | launch profile `true` |
| `Panel:Origin` | none | origin only; `https`, or `http` for a loopback host | launch profile `http://localhost:5090` |
| `Api:BaseAddress` | none | origin only; `https` unless `Api:AllowInsecureHttp` | launch profile `http://localhost:5080` |
| `Api:AllowInsecureHttp` | `false` | sends tokens unencrypted, so an explicit switch | launch profile `true` |

`Oidc:Audience` stays for the e2e tests; the host does not read it. Scheme and host of every request are set from `Panel:Origin` before authentication, so redirect addresses never come from the `Host` header.

## Logging and errors

- No token, code, cookie, name, email, or `sub` in any log. `Microsoft.AspNetCore.Hosting.Diagnostics` and YARP's forwarder log request addresses with query strings, so both are limited to Warning for every provider, as `GameOver.Host` does.
- Sign-in and renewal failures log the failure kind and the OAuth `error` code, never `error_description` or a response body.
- Unhandled exceptions: one log record and a `500` problem, as in `GameOver.Host`.

## Structure

- `src/web/host/GameOver.Web.Host` (`Microsoft.NET.Sdk.Web`), `UserSecretsId` `gameover-web-host`, launch profile on port 5090. Folders by topic: sign-in and sign-out, sessions and renewal, CSRF, forwarding, panel files, configuration, bootstrap.
- References: `GameOver.Web.Panel` (only for its static files) and `GameOver.Shared.Contracts`.
- Panel files: `MapStaticAssets()` plus `MapFallbackToFile("index.html")` with `Cache-Control: no-cache`. The panel's `index.html` loses its placeholders (script `_framework/blazor.webassembly.js`, no import map, no preload link) and its project loses `OverrideHtmlAssetPlaceholders`, because of the publish problem above. `StaticWebAssetSpaFallbackEnabled` stays for `dotnet run` of the panel alone.
- Expected failures are values as in [ADR-0013](../../architecture/decisions/0013-expected-errors-as-unions.md): own `union` types and error records ending in `Error`. They do not implement `IError`, which lives in a server project the host must not reference.
- `SignedInParentResponse(string? Name)` in `GameOver.Shared.Contracts`, because the panel reads it next.
- Test projects `tests/unit/GameOver.Web.Host.UnitTests` and `tests/integration/GameOver.Web.Host.IntegrationTests`.
- `GameOver.slnx` and `linux.slnf` get the three projects. New `web.slnf`: panel, host, the three web test projects, `GameOver.Shared.Contracts`, `GameOver.Shared.Theming`.

Architecture tests ([ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md), Enforcement; the rule is already decided there): `Web.Panel` may reference `Shared.Contracts` and `Shared.Theming`; `Web.Host` may reference `Web.Panel` and `Shared.Contracts`. Neither may reach `Shared.Policy` through another project. The panel's own reference to `Shared.Policy` named in the story is already gone.

## Acceptance criteria and tests

Integration tests run the host on Kestrel with a fake provider (discovery, keys, token endpoint with one-time refresh tokens that are issued only for `offline_access`, userinfo, revocation) and a stub API on Kestrel, both without Docker. The test client keeps cookies itself, because .NET's cookie container does not send `Secure` cookies over `http`.

| Criterion | Test | Level |
|---|---|---|
| Host serves the panel | `/` and `/family/children` return `index.html`; a `_framework` file is served; `/auth/unknown` is `404`; `/missing.js` is `404` | integration |
| Sign-in with code and PKCE | Redirect has `response_type=code`, `S256`, exactly the expected scopes including `offline_access`, and the redirect address from `Panel:Origin` even with a forged `Host`; after the callback the browser is at `returnUrl` and `/auth/user` returns the name | integration |
| Return address stays local | Absolute, `//host`, `/\host`, empty, and local values | unit |
| Sign-in failures | Provider error, broken state, unreachable provider, no refresh token each end at `/?signIn=failed` without a session | integration |
| Cookie flags and content | Flags, prefix, 14 days; the decrypted ticket holds only `sub`, the first name, and the session ID as claims, no email | integration |
| `/auth/user` never returns tokens | Exact JSON body; `401` without a session | integration |
| Forwarding with a bearer token | Method, path, query, and body reach the API; the API sees the session's token and no `Cookie`, `X-CSRF`, or browser `Authorization` | integration |
| WebSocket | Echo through `/hubs/...` with the bearer header; wrong and missing `Origin` get `403` | integration |
| No session | `/api` and `/hubs` answer `401`, no `Location`, nothing reaches the API | integration |
| API unreachable | `502` | integration |
| Renewal before expiry | A token with 4 minutes left is renewed, the cookie holds the rotated token, the 14 days restart; with 6 minutes left nothing happens | integration |
| Parallel requests keep the session | 20 parallel requests with one cookie: one renewal at the provider, all `200`; the old cookie used again later still works | integration |
| Renewal rules | Every row of the results table, late requests following the chain, at most one awaited renewal per request (access tokens of 5 minutes), retention times, cancelled caller does not cancel the renewal, ended marks for a fresh and an expiring access token, sign-out during a running renewal | unit |
| Expired token | Provider refuses: `401`; provider unreachable: `503`; no `Set-Cookie` in both | integration |
| Static files do not renew | Request for a file with an expiring session causes no provider call | integration |
| Sign-out | Refresh token revoked, cookie deleted, redirect has `id_token_hint` and the post-logout address; a copy of the cookie with a still fresh access token gets `401` and nothing reaches the API; a revocation failure still signs out; discovery failure ends at `/?signOut=incomplete` | integration |
| CSRF | Header missing or wrong: `403` on `/auth/user`, `/api`, `/hubs`, and no provider or API call; `POST /auth/logout` with a foreign or missing `Origin`: `403` and the session survives; `GET /auth/logout` signs nobody out | integration |
| Every endpoint declares its check | Walk over all endpoints | integration |
| Sessions stay separate (negative) | Two parents renewing in parallel each get their own token at the API; a changed cookie is `401` | integration |
| Startup validation | Each invalid value | unit |
| Startup validation is wired | One missing key stops the host and is named | integration |
| No personal data or tokens in logs | Sign-in, forwarding, renewal, failed renewal, sign-out | integration |
| Architecture rules | Planted references from panel and host to a server project and to `Shared.Policy`, direct and indirect; the real graph passes | architecture |
| The published host serves the panel | `dotnet publish`, open `/` and `/family/children` in a browser: the panel renders | manual (image tests follow in E09-F11-S02) |
| `web.slnf` builds on Linux | All its projects are in `linux.slnf`, which CI builds; the developer builds `web.slnf` once in a Linux container and records it | manual |
| Real provider | The manual run below | manual |

Cross-family access is decided by the API and tested there. The host's counterpart is that sessions never mix.

### Manual run against Zitadel

New file `docs/operations/test-scenarios/e2e/web/sign-in.md`, status `Planned: E15-F03-S01`, with these scenarios. The developer runs them once in a real browser with the dev compose, the API, and the host, and records date, Zitadel version, results, and the cookie size in the story notes.

- `WEB-SIG-01` Sign in and call the API through the host.
- `WEB-SIG-02` The session survives a browser restart.
- `WEB-SIG-03` Parallel requests around a renewal keep the session. Also records Zitadel's `error` value for a rotated refresh token.
- `WEB-SIG-04` After sign-out the next sign-in asks for the password, as in `SRV-SIG-06`.

If the cookie is larger than 12 KB, or Zitadel answers a rotated token with an error outside the table, the developer asks the designer.

## Documentation changes

- ADR-0016: the HTTP contract, renewal, sign-out, cookie lifetime, the answers to its open points (cookie size, concurrent renewals), and the rule that Blazor stays in one place.
- ADR-0014, Enforcement: the web rule is active; the exact allowlist.
- ADR-0013: the panel host's error records do not implement `IError`. ADR-0016: the host's calls to the token and revocation endpoints are outside the `ApiClient` of ADR-0025 and are not retried. Both follow from the rule that the host references no server project.
- Security and privacy, section 4: the web panel bullet with the cookie, CSRF, `Origin`, renewal, and sign-out rules, and the residual risks: the last two of [Accepted limits](#accepted-limits); a parent who leaves a PC signed in leaves the panel open while it is used at least once in 14 days.
- Backlog E09: `/auth` instead of `/bff` in E09-F11-S01 and E09-F01-S01; the CSRF criterion with its `Origin` exceptions; `offline_access` in the scopes note; status and notes. Notes for E09-F01-S01: `signIn=failed` and `signOut=incomplete`; call `POST /api/v1/parents`; the later CSP needs the provider's origin in `form-action` and must not use `Referrer-Policy: no-referrer`, which would turn `Origin` of the form post into `null` (to be verified there); the .NET SignalR client in the browser cannot set headers on a WebSocket. E02-identity: the `/bff/logout` mention.
- `.agents/rules/web.md`: `/auth`, the CSRF rule for new endpoints, Blazor in one place. `.agents/rules/tests.md`: the new test helpers.
- Local development: running the panel host, the settings table, `Oidc:AudienceScope` (run `apply` again). `AGENTS.md`: `web.slnf` commands.

## Approvals and open items

- Approved in the story or the conversation: both dependencies, `Oidc:AudienceScope` in the bootstrap script.
- ADR updates: 0013, 0014, and 0016, no new ADR.
- No new kind of child data, no hosting cost. The parent's first name is already covered by section 7 of security and privacy.
- Approved by the owner on 2026-12-23 with this document: the sign-out form post and the accepted limits. Nothing is open.

## Left to the developer

- Class and file names, how the renewal store removes old entries, how the failure reason travels from authentication to the `401` or `503` answer.
- Exact test names, following `csharp-style.md`.

## Communication

Designer and developer work on the same PC (owner decision). The channel is a bare repository inside the shared Git directory, so it also works from a worktree. Define this once per bash session and use `comm` wherever a skill says `bash .agents/scripts/story-comm.sh`:

```bash
comm() {
  local origin bare
  origin="$(git config remote.origin.url)"
  bare="$(git rev-parse --path-format=absolute --git-common-dir)/story-comm.git"
  GIT_CONFIG_COUNT=1 GIT_CONFIG_KEY_0="url.$bare.insteadOf" GIT_CONFIG_VALUE_0="$origin" \
    bash .agents/scripts/story-comm.sh "$@"
}
```

Run it in Git Bash (`C:\Program Files\Git\bin\bash.exe`): the `bash` on the PATH of this PC is WSL. Compute both values before the assignments, as above: Git fails on a half-set `GIT_CONFIG_*` environment. The designer has created the bare repository and checked the round trip (2026-12-23).

# API requests

The [Bruno](https://www.usebruno.com/) collection in [`bruno/`](../../bruno) holds ready-made requests for calling the API by hand or once, from the Bruno app or from the terminal (people and AI agents). It has no tests or assertions. The API contract itself is [src/server/host/openapi/gameover-api-v1.json](../../src/server/host/openapi/gameover-api-v1.json).

The collection uses the OpenCollection YAML format: `opencollection.yml` at the root, one `.yml` file per request, one folder per OpenAPI tag ([format reference](https://docs.usebruno.com/opencollection-yaml/structure-reference)).

## Environments

| Environment | `baseUrl` | Notes |
|---|---|---|
| `local` | `http://localhost:5080` | The `GameOver.Host` launch profile ([local development](server-development.md#run-the-api)) |
| `docker` | `http://localhost:5081` | The API container of the compose `api` profile ([local development](server-development.md)) |
| `dev` | `https://dev-api.invalid` | Placeholder until E01-F05 provisions dev; requests fail with a DNS error |
| `prod` | `https://prod-api.invalid` | Placeholder until E01-F05 provisions prod; requests fail with a DNS error |

## Bruno app

Open the collection folder `bruno/` in Bruno, then pick an environment in the environment selector.

## Bruno CLI

Prerequisite: Node.js. Run from `bruno/`: anywhere else the CLI stops with `You can run only at the root of a collection` (exit code 4). The version is pinned:

```
npx.cmd @usebruno/cli@4.4.0 run Health/ready.yml --env local                      # Windows
npx @usebruno/cli@4.4.0 run Health/ready.yml --env local                          # Linux, macOS
npx.cmd @usebruno/cli@4.4.0 run Health --env local                              # every request in a folder
```

A collection script prints `<status> <method> <url>` and the JSON response body, except for pairing start responses, whose body is omitted to keep the active code out of CLI output. The exit code is 0 whenever a response arrived, including 4xx and 5xx; it is 1 when the request failed without a response (seen for a DNS error and a refused connection). Read the status line, not the exit code. `--env-var <name>=<value>` overrides an environment variable for one run. For requests that need a parent or PC token, `dev-test.cs -- bru <request>` runs the same CLI with valid tokens against a separate database ([test environment](server-development.md#test-environment)).

The printed output can contain sensitive responses, including tokens once endpoints return them. JSON reports contain the full request and response. Do not paste them into issues, pull requests, or shared chats, and write reports outside the repository. To keep the full request and response, add `--reporter-json <file outside the repository>`. Options: [bru run](https://docs.usebruno.com/bru-cli/run/overview).

For anonymous pairing, set `pairingPublicKeyBody` to the base64 body of a test RSA SubjectPublicKeyInfo public key. Start prints and stores the pairing ID as a runtime variable; poll uses it in the same Bruno run. For a separate CLI run pass `--env-var pairingId=<id>`. The Bruno app shows the complete start response, including the code. JSON reports can contain the code even though the CLI script omits the start body.

## Secrets

Requests can read secrets from `bruno/.env`, which is gitignored. Copy `bruno/.env.example` to `bruno/.env`, add `NAME=value` lines, and reference them in an environment file as `{{process.env.NAME}}` ([DotEnv file](https://docs.usebruno.com/secrets-management/dotenv-file)). The `Parents` requests need a `web-panel` access token in `parentAccessToken` for the current run; do not save it in a committed environment or request file. The `Devices` requests need a device access token in `deviceAccessToken` for the run (`--env-var deviceAccessToken=<token>` with the CLI), never saved in a committed file; a PC obtains it from the identity provider with its private key after a parent confirms its pairing (E04-F01-S02). The pairing requests `Preview pairing` and `Confirm pairing` in `Devices` are parent requests: they override the folder's auth with `parentAccessToken` and need `familyId` (set by `Create family`) and `pairingUserCode` (the code the PC shows). Both `local` (API on the host) and `docker` (compose `api` container, after the bootstrap's `apply` wrote its settings, see [identity provider set up](server-development.md#set-up)) accept parent tokens.

## Parent sign-in

In the Bruno app, run `Identity provider/Sign in parent` before the `Parents` requests. Bruno opens the Zitadel login page in its own window (the inbuilt browser, the request's Auth tab with "Use System Browser for OAuth" off; the callback is Bruno's `https://oauth.usebruno.com/callback`, which Bruno intercepts), exchanges the code for a token (authorization code with PKCE, [Bruno OAuth2](https://docs.usebruno.com/auth/oauth2-2.0/authorization-code)), and sets the runtime variable `parentAccessToken`; runtime variables are never saved to files. The access token lasts 15 minutes. The request asks for the `offline_access` scope, so Zitadel also issues a refresh token, and running the request again after the access token expired refreshes it without a browser login while the refresh token is valid; a refresh token that Zitadel refuses leads to the browser login again. The `Parents` requests do not refresh on their own: they send the runtime variable, so run `Sign in parent` again to update it after the token expires. To sign in as another parent, clear the stored token in the request's Auth tab.

Setup, once per Zitadel instance: copy `IDENTITY_PROVIDER_PROJECT_ID`, `WEB_PANEL_CLIENT_ID`, and `WEB_PANEL_CLIENT_SECRET` from `bruno/.env.example` into `bruno/.env` and fill them from `dotnet user-secrets list --id gameover-web-host` (run from `src/`; keys `Oidc:Audience`, `Oidc:ClientId`, `Oidc:ClientSecret`, [generated values](server-development.md#generated-values-in-user-secrets)). Reopen the collection after editing `.env`.

The Bruno CLI cannot run this flow: pass a token with `--env-var parentAccessToken=<token>` instead, or let `dev-test.cs -- bru` create the parent and the token ([test environment](server-development.md#test-environment)).

## Add or change a request

Every endpoint change updates its request in the same change ([backend rules](../../.agents/rules/backend.md)):

- One `.yml` file per endpoint, in the folder named after the endpoint's OpenAPI tag; add `folder.yml` for a new folder.
- URL starts with `{{baseUrl}}`; `auth: inherit`.
- The body is a working example: `example.com` addresses, no real personal data. Use `{{$timestamp}}` where a value must be unique per call.
- `docs` lists the expected statuses.
- Check it against `local` with the CLI command above.

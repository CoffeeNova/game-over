# API requests

The [Bruno](https://www.usebruno.com/) collection in [`bruno/`](../../bruno) holds ready-made requests for calling the API by hand or once, from the Bruno app or from the terminal (people and AI agents). It has no tests or assertions. The API contract itself is [src/Server/Host/openapi/gameover-api-v1.json](../../src/Server/Host/openapi/gameover-api-v1.json).

The collection uses the OpenCollection YAML format: `opencollection.yml` at the root, one `.yml` file per request, one folder per OpenAPI tag ([format reference](https://docs.usebruno.com/opencollection-yaml/structure-reference)).

## Environments

| Environment | `baseUrl` | Notes |
|---|---|---|
| `local` | `http://localhost:5080` | The `GameOver.Host` launch profile ([local development](local-development.md#run-the-api)). For the API container of the compose `api` profile, add `--env-var baseUrl=http://localhost:5081` to the CLI command instead of editing the file |
| `dev` | `https://dev-api.invalid` | Placeholder until E01-F05 provisions dev; requests fail with a DNS error |
| `prod` | `https://prod-api.invalid` | Placeholder until E01-F05 provisions prod; requests fail with a DNS error |

## Bruno app

Open the collection folder `bruno/` in Bruno, then pick an environment in the environment selector.

## Bruno CLI

Prerequisite: Node.js. Run from `bruno/`: anywhere else the CLI stops with `You can run only at the root of a collection` (exit code 4). The version is pinned:

```
npx.cmd @usebruno/cli@4.4.0 run Registration/register-parent.yml --env local    # Windows
npx @usebruno/cli@4.4.0 run Registration/register-parent.yml --env local        # Linux, macOS
npx.cmd @usebruno/cli@4.4.0 run Health --env local                              # every request in a folder
```

A collection script prints `<status> <method> <url>` and the JSON body of every response. The exit code is 0 whenever a response arrived, including 4xx and 5xx; it is 1 when the request failed without a response (seen for a DNS error and a refused connection). Read the status line, not the exit code. `--env-var <name>=<value>` overrides an environment variable for one run.

The printed output and JSON reports contain everything the API returned, including tokens once endpoints return them. Do not paste them into issues, pull requests, or shared chats, and write reports outside the repository. To keep the full request and response, add `--reporter-json <file outside the repository>`. Options: [bru run](https://docs.usebruno.com/bru-cli/run/overview).

## Secrets

Requests read secrets (for example tokens for `dev` and `prod`) from `bruno/.env`, which is gitignored. Copy `bruno/.env.example` to `bruno/.env`, add `NAME=value` lines, and reference them in an environment file as `{{process.env.NAME}}` ([DotEnv file](https://docs.usebruno.com/secrets-management/dotenv-file)). Never put a secret value into an environment or request file: the repository is public. No secrets are needed yet.

## Add or change a request

Every endpoint change updates its request in the same change ([backend rules](../../.agents/rules/backend.md)):

- One `.yml` file per endpoint, in the folder named after the endpoint's OpenAPI tag; add `folder.yml` for a new folder.
- URL starts with `{{baseUrl}}`; `auth: inherit`.
- The body is a working example: `example.com` addresses, no real personal data. Use `{{$timestamp}}` where a value must be unique per call.
- `docs` lists the expected statuses.
- Check it against `local` with the CLI command above.

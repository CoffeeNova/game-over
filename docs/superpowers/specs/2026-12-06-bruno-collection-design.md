# Bruno API collection

Status: approved by the owner.

## Intent

People (Bruno app) and AI agents (Bruno CLI) need ready-made requests to call the Game Over API by hand or once, without writing `curl` lines or reading the OpenAPI document each time. The collection lives in this repository and grows with the API.

## Goals

- Every `/api/v1` endpoint and the health endpoints have a request with a working example body.
- Three environments: `local`, `dev`, `prod`. Switching environment is the only change needed to call another deployment.
- An agent can run a single request from the terminal with one documented command.
- Secrets (future tokens) never enter the repository.

## Non-goals

- Assertions, tests, or a smoke suite (owner decision: requests for manual and one-off calls only).
- E2E scenario automation (epic E15).
- Generating the collection from the OpenAPI document.
- Working `dev` and `prod` URLs: they do not exist yet.

## Anti-goals

- A secret or real personal data (real emails) committed in a request or environment file.
- A `package.json` or Node dependency added to the repository just for the CLI.

## Approaches

1. **Chosen by the owner:** hand-written collection in OpenCollection YAML, the default format for new collections since Bruno v3.1 ([docs](https://docs.usebruno.com/opencollection-yaml/overview), [blog](https://blog.usebruno.com/making-yaml-the-default-in-bruno-v3.1)). Good example bodies, readable diffs. Staying in sync with the OpenAPI document depends on a rule, not on CI.
2. Generate from `src/Server/Host/openapi/gameover-api-v1.json` with `bru import openapi`. Always matches the contract, but every run overwrites manual edits and example bodies are weaker. Dropped.
3. Import once, then maintain by hand. Same as 1; with one endpoint today there is nothing to gain. Dropped.

## Decisions

Decisions marked "builder's call" were not discussed with the owner.

- Location: `bruno/` at the repository root (builder's call), listed in the `AGENTS.md` repository layout.
- Format: OpenCollection YAML (`opencollection.yml` plus one `.yml` file per request). No `.bru` files.
- Folders mirror OpenAPI tags: `Health/` (`GET /health/live`, `GET /health/ready`) and `Registration/` (`POST /api/v1/registrations`).
- Example bodies use `example.com` addresses and an obviously fake password that passes the current password rules.
- Environments `environments/local.yml`, `dev.yml`, `prod.yml`, each with `baseUrl`. `local` is `http://localhost:5080` (the `GameOver.Host` launch profile); a comment or doc line says to use `5081` for the compose `api` profile. `dev` and `prod` hold a placeholder `baseUrl` with a TODO pointing to `docs/architecture/deployment.md` (builder's call).
- Secrets: `bruno/.env` is gitignored; `bruno/.env.example` is committed and lists the variable names with empty values. Requests reference them as `{{process.env.NAME}}`. No secret is needed today; the files set the pattern (builder's call).
- CLI: `npx.cmd @usebruno/cli@4.4.0` (Windows) or `npx @usebruno/cli@4.4.0`, run from `bruno/`, for example `bru run Registration/register-parent.yml --env local`. No `package.json` (builder's call). Bruno is MIT licensed and ships in no artifact, so ADR-0011 is not affected.
- Docs: new `docs/operations/api-requests.md` (how to open the collection in the app, run a request with the CLI, add a request, handle secrets); linked from `docs/operations/local-development.md` and from `AGENTS.md` Commands.
- Rule: `backend.md` API contract bullet gains "add or update the matching Bruno request in `bruno/`" for every endpoint change.
- Backlog: new story E01-F03-S07 "Bruno API collection" under E01-F03.

## Verification

- `local`: with the dev stack and the `GameOver.Host` profile running, each request runs through the CLI with `--env local` and returns the documented status (`/health/live` 200, `/health/ready` 200, registration 202 with a fresh email).
- The collection opens in the Bruno app without errors (manual, owner).
- `git status` after a run shows no new tracked files (no `.env`, no CLI output).
- `dev` and `prod`: not verifiable yet; only the files exist.

## Findings before planning

Checked with `@usebruno/cli@4.4.0` (latest on npm, MIT) on a throwaway YAML collection against a local stub server:

- `bru run <file>.yml --env <name>` works from the collection root; `bru run` does not print response bodies by default ([docs](https://docs.usebruno.com/bru-cli/run/overview)). A collection-level `after-response` script in `opencollection.yml` (`request.scripts`) that logs status, method, URL, and the JSON body prints them for every request. The collection uses it, so agents see the response.
- `bru run` exits with 0 even when the response is 400: without assertions, the exit code only reports whether the request was sent. Docs say so.
- `{{process.env.NAME}}` in a YAML environment file resolves from `bruno/.env` ([docs](https://docs.usebruno.com/secrets-management/dotenv-file)).
- The root `.gitignore` already ignores `.env` in every folder; no change needed.
- Root file shape (from `bru import openapi`): `opencollection: 1.0.0`, `info.name`, `bundled: false`, `extensions.bruno.ignore`. Folder file: `folder.yml` with `info.type: folder`.

## Left to the builder

- How to make the registration example unique per run: a fixed address returns 202 every time by design; a Bruno dynamic variable such as `{{$timestamp}}` in the local part is optional.

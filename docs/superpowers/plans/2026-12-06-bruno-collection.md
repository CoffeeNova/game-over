# Bruno API collection Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A hand-written Bruno collection in `bruno/` with `local`, `dev`, `prod` environments that people (Bruno app) and AI agents (Bruno CLI) use for manual and one-off API calls.

**Architecture:** OpenCollection YAML files, one per request, folders per OpenAPI tag. A collection-level after-response script prints every response so CLI users see it. Secrets come from a gitignored `bruno/.env` through `{{process.env.NAME}}`.

**Tech Stack:** Bruno app, `@usebruno/cli@4.4.0` through `npx`, YAML, Markdown.

**Spec:** `docs/superpowers/specs/2026-12-06-bruno-collection-design.md`

## Global Constraints

- English only; no em-dashes; no hard-wrapped Markdown paragraphs.
- OpenCollection YAML only, no `.bru` files.
- No secrets and no real personal data in committed files; example emails use `example.com`.
- No `package.json` or other Node files committed.
- CLI version pinned to `@usebruno/cli@4.4.0` everywhere it is written.
- No assertions or tests in requests (owner decision).
- Do not commit (owner policy).

## Review Focus

- Running a request from the repository root instead of `bruno/`: the docs must say the command runs from `bruno/` (CLI requirement).
- A 400 or 500 response still exits with 0: the docs must tell agents to read the printed status line, not the exit code.
- `dev` or `prod` selected today: the placeholder URL must fail fast and visibly (an `.invalid` host name), never hit a real host by accident.
- A `.env` created by a user must stay untracked: `git status` check in Task 1.
- 202 responses have an empty body: the shared script must not throw on it (checked in Task 1 with the registration request).

---

### Task 1: Collection, environments, requests

**Files:**
- Create: `bruno/opencollection.yml`
- Create: `bruno/environments/local.yml`, `bruno/environments/dev.yml`, `bruno/environments/prod.yml`
- Create: `bruno/.env.example`
- Create: `bruno/Health/folder.yml`, `bruno/Health/live.yml`, `bruno/Health/ready.yml`
- Create: `bruno/Registration/folder.yml`, `bruno/Registration/register-parent.yml`

**Interfaces:**
- Produces: environment names `local`, `dev`, `prod`; variable `baseUrl`; request paths `Health/live.yml`, `Health/ready.yml`, `Registration/register-parent.yml` (Task 2 documents them).

- [ ] **Step 1: Write `bruno/opencollection.yml`**

Shape from the spec's Findings: `opencollection: 1.0.0`, `info.name: Game Over API`, `bundled: false`, `extensions.bruno.ignore: [node_modules, .git]`, plus a collection-level script that prints every response:

```yaml
request:
  scripts:
    - type: after-response
      code: |-
        console.log(`${res.getStatus()} ${req.getMethod()} ${req.getUrl()}`);
        const body = res.getBody();
        if (body !== undefined && body !== null && body !== "")
          console.log(JSON.stringify(body, null, 2));
```

- [ ] **Step 2: Write the three environment files**

Each: `name: <env>` and one variable `baseUrl` with a `description`.
- `local`: `http://localhost:5080`; description says the compose `api` profile uses `http://localhost:5081`.
- `dev`: `https://dev-api.invalid`; description: placeholder until E01-F05 provisions dev, see `docs/architecture/deployment.md`.
- `prod`: `https://prod-api.invalid`; same description with prod and the custom domain.

- [ ] **Step 3: Write `bruno/.env.example`**

Comment lines only: copy to `bruno/.env` (gitignored), one `NAME=value` per line, reference as `{{process.env.NAME}}` in environment files; no variables are needed yet.

- [ ] **Step 4: Write the folders and requests**

`folder.yml` per folder: `info.name` (`Health`, `Registration`), `info.type: folder`, `request.auth: inherit`.
- `Health/live.yml`: `GET {{baseUrl}}/health/live`, seq 1, `docs`: process is up, no dependencies checked.
- `Health/ready.yml`: `GET {{baseUrl}}/health/ready`, seq 2, `docs`: ready to serve, includes the database check.
- `Registration/register-parent.yml`: name `Register parent`, `POST {{baseUrl}}/api/v1/registrations`, JSON body `{"email": "parent-{{$timestamp}}@example.com", "password": "example-password-2026"}`, `docs`: 202 always for valid input (also for a known email, by design), 400 with validation problem details otherwise, the verification email shows in Mailpit at http://localhost:8025 on `local`.
- All requests: `auth: inherit`, `settings.encodeUrl: true`. No `runtime` section.

- [ ] **Step 5: Verify against the local API**

Owner or implementer starts the dev stack and the `GameOver.Host` profile (`docs/operations/local-development.md`), then from `bruno/`:

```
npx.cmd @usebruno/cli@4.4.0 run Health/live.yml --env local
npx.cmd @usebruno/cli@4.4.0 run Health/ready.yml --env local
npx.cmd @usebruno/cli@4.4.0 run Registration/register-parent.yml --env local
npx.cmd @usebruno/cli@4.4.0 run Registration/register-parent.yml --env dev
```

Expected: printed status lines `200 GET .../health/live`, `200 GET .../health/ready`, `202 POST .../api/v1/registrations` with a distinct email in Mailpit per run and no script error for the empty 202 body; the `dev` run reports a failed request (DNS error for `.invalid`), not a call to a real host.

- [ ] **Step 6: Verify nothing untracked leaks**

Create `bruno/.env` with `DUMMY=1`, run one request, then `git status --short --untracked-files=all bruno`. Expected: only the files listed in this task; no `.env`, no report files. Delete `bruno/.env`.

### Task 2: Documentation, rule, backlog

**Files:**
- Create: `docs/operations/api-requests.md`
- Modify: `docs/operations/local-development.md` (one link line near the top, after "Build, test, and format commands are in ...")
- Modify: `AGENTS.md` (Repository layout: `bruno/` line; Commands: one line linking `docs/operations/api-requests.md`)
- Modify: `.agents/rules/backend.md` (API contract bullet)
- Modify: `docs/backlog/epics/E01-platform.md` (new story after E01-F03-S06)

**Interfaces:**
- Consumes: environment names, `baseUrl`, request paths from Task 1.

- [ ] **Step 1: Write `docs/operations/api-requests.md`**

Sections, each short and skimmable:
- What it is: the collection in `bruno/`, manual and one-off calls, no tests; source of truth for the contract stays `src/Server/Host/openapi/gameover-api-v1.json`.
- Bruno app: open collection folder `bruno/`, pick an environment.
- CLI (people and agents): prerequisite Node.js; run from `bruno/`: `npx.cmd @usebruno/cli@4.4.0 run <folder or file>.yml --env <local|dev|prod>` (`npx` outside Windows). Output prints `<status> <method> <url>` and the JSON body. The exit code is 0 whenever a response arrived, including 4xx and 5xx: read the status line. Link [bru run docs](https://docs.usebruno.com/bru-cli/run/overview).
- Environments table: `local` `http://localhost:5080` (5081 for the compose `api` profile), `dev` and `prod` placeholders until E01-F05.
- Secrets: copy `.env.example` to `.env`, reference as `{{process.env.NAME}}`; never put a secret into an environment or request file. Link [DotEnv docs](https://docs.usebruno.com/secrets-management/dotenv-file).
- Add a request: one `.yml` per endpoint in the folder named after its OpenAPI tag, `{{baseUrl}}` in the URL, a working example body, `docs` with expected statuses; update it in the same change as the endpoint.

- [ ] **Step 2: Update links, layout, and rule**

- `local-development.md`: "To call the API by hand or from an agent, see [API requests](api-requests.md)."
- `AGENTS.md` layout: `bruno/            Bruno API collection for manual calls` (align with neighbors); Commands: "Call the API: see `docs/operations/api-requests.md`."
- `backend.md` API contract bullet: append "Add or update the matching request in `bruno/` in the same change ([API requests](../../docs/operations/api-requests.md))."

- [ ] **Step 3: Add story E01-F03-S07**

Same shape as E01-F03-S06: `### E01-F03-S07 Bruno API collection`, `Milestone: M0 | Status: Done | Depends on: E01-F03-S06`, acceptance criteria (collection with `local`, `dev`, `prod`; every `/api/v1` endpoint and both health endpoints have a request; CLI prints responses; secrets only in gitignored `.env`; docs and `backend.md` rule), Notes: link to the spec, what was verified (only `local`), `dev`/`prod` placeholders pending E01-F05. Set status to Done only after Task 1 Step 5 passed.

- [ ] **Step 4: Verify docs**

`grep` the changed files for the em-dash character U+2014 (expect none) and check that every relative link resolves to an existing file.

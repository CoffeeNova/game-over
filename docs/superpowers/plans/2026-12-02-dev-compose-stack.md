# Development compose stack (E01-F03-S01) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** One compose command starts PostgreSQL and Mailpit for development, and the docs explain how Windows reaches a Linux Docker engine for the CLI and Testcontainers.

**Architecture:** A dev-only compose file under `deploy/compose/` with two services published on localhost. The API keeps running on the host with `dotnet run`. No C# changes.

**Tech Stack:** Docker Compose v2, `postgres:18-alpine`, `axllent/mailpit` (MIT, [repository](https://github.com/axllent/mailpit)).

**Spec:** `docs/superpowers/specs/2026-12-02-dev-compose-stack-design.md`

## Global Constraints

- English only, no em-dashes, no hard-wrapped Markdown paragraphs.
- YAML indent 2 spaces (`.editorconfig`), LF line endings, final newline.
- Images pinned by tag and index digest: `postgres:18-alpine@sha256:0115267ab5a509022df9319c77be365cef335adb71556c75f60f5360ee247e71`, `axllent/mailpit:v1.34.1@sha256:1c0beb8db617aa61841cfcbb166529a6c246f606059038e3b0bf08d609fbfb3d` (both multi-arch indexes, amd64 and arm64).
- Every port published on `127.0.0.1` only. No password, key, or connection secret in the repository.
- Memory limit on every container.
- Compose project name `gameover-dev`.
- The API connection string stays `Host=localhost;Port=5432;Username=postgres;Database=gameover`.
- No commits (owner policy).

## Review Focus

- The interim container `gameover-dev-db` still running on port 5432: `up` fails with "port is already allocated". The docs tell the reader to remove it once (Task 2).
- A developer on Windows with only the `wsl` docker context: CLI works, integration tests fail on `npipe://./pipe/docker_engine`. The docs must say `DOCKER_HOST` is required for Testcontainers (Task 2, verified by the failing-then-passing run).
- Data persistence: `down` keeps data, `down -v` deletes it. Verified in Task 1 Step 6.
- Running the compose command from a directory other than the repository root: `-f deploy/compose/...` is relative, so docs state "from the repository root", as the rest of `local-development.md` does.
- An exposed unauthenticated Docker TCP port: the docs warn that it is root-equivalent for any local process and bind only to `127.0.0.1`.

---

### Task 1: Compose file

**Files:**
- Create: `deploy/compose/docker-compose.dev.yml`

**Interfaces:**
- Produces: services `postgres` (port `127.0.0.1:5432`, database `gameover`, user `postgres`, trust auth, volume `postgres-data`) and `mailpit` (SMTP `127.0.0.1:1025`, UI and API `127.0.0.1:8025`). Command used by Task 2: `docker compose -f deploy/compose/docker-compose.dev.yml up -d`.

- [ ] **Step 1: Confirm the file is missing**

Run: `docker compose -f deploy/compose/docker-compose.dev.yml config`
Expected: error, file not found.

- [ ] **Step 2: Write the compose file**

Top-level `name: gameover-dev`. A comment header: dev only, not for production, trust auth on purpose. `postgres`: image above, environment `POSTGRES_HOST_AUTH_METHOD=trust` and `POSTGRES_DB=gameover`, port `127.0.0.1:5432:5432`, volume `postgres-data:/var/lib/postgresql` (the PostgreSQL 18 image data path; check the image's `VOLUME` with `docker image inspect` and use it), healthcheck `pg_isready -U postgres -d gameover` (interval 5s, retries 10), `deploy.resources.limits.memory: 256m`. `mailpit`: image above, ports `127.0.0.1:1025:1025` and `127.0.0.1:8025:8025`, `deploy.resources.limits.memory: 64m`. `restart: unless-stopped` is not set (dev stack starts on demand).

- [ ] **Step 3: Validate**

Run: `docker compose -f deploy/compose/docker-compose.dev.yml config --quiet`
Expected: exit code 0, no output.

- [ ] **Step 4: Start and check health**

Run: `docker compose -f deploy/compose/docker-compose.dev.yml up -d --wait`
Expected: both services `Healthy` or `Running`; `docker compose -f deploy/compose/docker-compose.dev.yml ps` shows ports bound to `127.0.0.1` only.

- [ ] **Step 5: API against the stack**

Run the PowerShell lines from `docs/operations/local-development.md` "Run the API" (unchanged), then `curl.exe -s -o NUL -w "%{http_code}" http://localhost:5080/health/ready`.
Expected: `200`. Stop the API afterwards.

- [ ] **Step 6: Mail and persistence**

Send: write a short RFC 5322 message (From, To `parent@example.test`, Subject `E01-F03-S01 check`, body) to a scratch file, then `curl.exe --url smtp://127.0.0.1:1025 --mail-from dev@gameover.local --mail-rcpt parent@example.test --upload-file <file>`.
Check: `curl.exe -s http://127.0.0.1:8025/api/v1/messages`.
Expected: JSON with `"total":1` and the subject.
Persistence: create a table with `docker compose ... exec postgres psql -U postgres -d gameover -c "create table e01_check(id int)"`, run `down`, `up -d --wait`, then `\dt` lists `e01_check`; `down -v`, `up -d --wait`, `\dt` lists no relations.
Finally `down -v`.

### Task 2: Documentation and backlog

**Files:**
- Modify: `docs/operations/local-development.md` ("Dev environment" section, new "Windows: reaching the Docker engine" section)
- Modify: `docs/backlog/epics/E01-platform.md` (E01-F03-S01 status and notes)

**Interfaces:**
- Consumes: commands and ports from Task 1.

- [ ] **Step 1: Rewrite "Dev environment"**

Replace the interim `docker run` block with: what the stack contains (PostgreSQL, Mailpit), the `up -d --wait`, `down`, `down -v` commands, the Mailpit UI URL `http://localhost:8025` and SMTP `localhost:1025`, and a one-time note to remove the interim container (`docker rm -f gameover-dev-db`). Prerequisites line keeps "Docker", linking to the new Windows section.

- [ ] **Step 2: Add "Windows: reaching the Docker engine"**

Two subsections:
- Docker Engine in WSL2 (verified): dockerd listens on `tcp://127.0.0.1:2375` through a systemd override (`/etc/systemd/system/docker.service.d/override.conf` with `ExecStart=/usr/bin/dockerd -H fd:// -H tcp://127.0.0.1:2375 --tls=false --containerd=/run/containerd/containerd.sock`), WSL2 forwards localhost to Windows, a Windows `docker` CLI (static binary or package manager) is installed. Set `DOCKER_HOST=tcp://localhost:2375` as a user environment variable (`[Environment]::SetEnvironmentVariable("DOCKER_HOST", "tcp://localhost:2375", "User")`). State that a docker context alone works for the CLI but not for Testcontainers, which then tries `npipe://./pipe/docker_engine` and fails. Warning paragraph: no TLS and no authentication; any local process can control Docker, which is root-equivalent in WSL; never bind it to anything but `127.0.0.1`.
- Docker Desktop: install with the WSL2 backend; the CLI and Testcontainers use the default named pipe; no `DOCKER_HOST`. Mark "not verified".

- [ ] **Step 3: Verify integration tests from PowerShell**

Run in a fresh PowerShell with `DOCKER_HOST` unset: `dotnet test --project tests/Server/Host/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj`.
Expected: fails with `Failed to connect to Docker endpoint at 'npipe://./pipe/docker_engine'`.
Run again with `$env:DOCKER_HOST = "tcp://localhost:2375"` set for the process.
Expected: all tests pass. Then `dotnet test --solution server.slnf` with the same variable: all pass.

- [ ] **Step 4: Walk the docs literally**

Follow `local-development.md` from top to "Run the API" exactly as written (PowerShell variants), on the dev stack.
Expected: `/health/ready` returns 200; Mailpit UI loads at `http://localhost:8025`.

- [ ] **Step 5: Update the story**

In `docs/backlog/epics/E01-platform.md`, E01-F03-S01: `Status: Done`. Add Notes: Mailpit v1.34.1 (MIT) and PostgreSQL pinned by digest; API and Caddy not in compose (owner decision, API Dockerfile comes with E01-F04-S05, Caddy with deploy stories); email verified with a `curl` SMTP message because the API has no email sending yet (E02-F01-S02); Windows verified with Docker Engine in WSL2 only, Docker Desktop documented but not verified (owner decision, to be checked on another machine); Testcontainers ignores the docker context and needs `DOCKER_HOST`.

- [ ] **Step 6: Final checks**

Run: `git status` and review the diff; grep the changed files for em-dash characters (U+2014).
Expected: only the compose file, the two docs, and the spec and plan are changed; no em-dashes. No C# changed, so CSharpier and the inspection gate are not needed.

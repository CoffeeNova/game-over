# Development compose stack (E01-F03-S01) design

## Intent

Replace the interim `docker run` dev database with one compose command that starts everything a developer needs besides the API itself, and document how a Windows machine reaches a Linux Docker engine, so that the CLI and Testcontainers integration tests work from PowerShell.

## Goals

- `deploy/compose/docker-compose.dev.yml` starts PostgreSQL and Mailpit with one documented command.
- The API, run with `dotnet run`, connects to the compose database with the existing connection string.
- A test email sent over SMTP appears in the Mailpit UI.
- Windows setup documented for Docker Engine in WSL2 (verified) and Docker Desktop (documented, not verified).

## Non-goals

- API and Caddy in compose (owner decision: option 1). The API keeps running with `dotnet run` for debugging and hot reload. The production API Dockerfile comes with E01-F04-S05; Caddy configuration with the deploy stories.
- SMTP settings or email sending in the API (E02-F01-S02).
- Verifying Docker Desktop (owner verifies later on another machine).

## Approaches

| Option | Trade-off | Outcome |
|---|---|---|
| 1. PostgreSQL and Mailpit only, API via `dotnet run` | Debugger and hot reload, no image rebuild; the stack is not complete in one command | Chosen |
| 2. API from a Dockerfile under a compose profile | Whole stack in one command; Dockerfile written before E01-F04-S05, which rewrites it | Rejected |
| 3. API from source in an SDK container | No Dockerfile; slow start, Windows `obj` folders break the Linux build (seen in E01-F01-S03) | Rejected |

## Design

Compose file `deploy/compose/docker-compose.dev.yml`, project name `gameover-dev`:

- `postgres`: `postgres:18-alpine` (the integration test image), pinned by digest. Trust authentication, no password, so no secret in the repository. Published on `127.0.0.1:5432`. Data in a named volume. Health check with `pg_isready`. Memory limit.
- `mailpit`: `axllent/mailpit`, pinned by digest, MIT license checked before adding. SMTP on `127.0.0.1:1025`, UI and API on `127.0.0.1:8025`. Memory limit.
- Commands: `docker compose -f deploy/compose/docker-compose.dev.yml up -d`; `down` stops; `down -v` resets data.

Documentation in `docs/operations/local-development.md`:

- The compose command replaces the interim `docker run`. The API connection string is unchanged.
- Windows with Docker Engine in WSL2: the CLI reaches the engine through a docker context or `DOCKER_HOST`; Testcontainers needs `DOCKER_HOST` (verified: with only the `wsl` context, Testcontainers connects to `npipe://./pipe/docker_engine` and fails; with `DOCKER_HOST=tcp://localhost:2375` the host integration tests pass). Warning: plain TCP without TLS, even on localhost, gives every local process root-equivalent control of Docker.
- Windows with Docker Desktop: documented, not verified.

## Verification

- Stack starts; the API with the documented variables answers 200 on `/health/ready`.
- A test email sent with `curl` over SMTP to `127.0.0.1:1025` is listed by the Mailpit API.
- Integration tests run from PowerShell with `DOCKER_HOST` pass.

## Calls made by the agent

- Digest pinning, memory limits, and localhost-only ports for dev images follow `deploy.md` even though it targets production.
- Named volume for PostgreSQL data, so data survives `down`; `down -v` resets.
- Caddy deferred: no panel and no TLS in dev yet.

## Left to the builder

- Exact memory limits and digests.
- Wording and structure of the Windows setup section.

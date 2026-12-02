# E01-F01-S05 Agent commands: plan

Story: [E01-F01-S05](../../backlog/epics/E01-platform.md#e01-f01-s05-agent-commands). Branch: `feature/e01-f01-s05-agent-commands`.

## Decisions (owner, 2026-12-02)

- Commands are plain `dotnet` and `docker` CLI calls. No wrapper scripts, no Python. Lines that set environment variables are shown for bash and PowerShell.
- Dev environment: an interim `docker run` of PostgreSQL until E01-F03-S01 adds the compose stack and replaces the command.
- Windows service: `dotnet run` of `GameOver.Windows.Service` (it runs as a console process today). Marked "Windows only" and not verified on a clean clone. E01-F03-S04 adds `--console`.
- Clean-clone verification runs on Linux only (SDK container).
- E01-F01-S04 status set to Done (merged in PR #1).
- IaC stays Bicep per ADR-0003; no change.

## Acceptance checks

1. `AGENTS.md` "Commands" lists: tool restore, build, test (fast loop, full, single project, inspection gate), format and format check, start and stop the dev database, run the API locally, run the Windows service.
2. On a fresh `git clone` inside `mcr.microsoft.com/dotnet/sdk:11.0` (Docker socket mounted for Testcontainers), every command except the Windows service exits 0: build and test of `linux.slnf` and `server.slnf`, `dotnet csharpier check .`, the dev database starts, the API starts against it, `/health/live` and `/health/ready` return 200.
3. No em-dashes, no hard-wrapped paragraphs in changed Markdown.

## Command design

- Prerequisites: .NET SDK from `global.json`, Docker (integration tests and dev database).
- Dev database: `postgres:18-alpine` (same image as the integration tests), container `gameover-dev-db`, port published on `127.0.0.1:5432` only, `POSTGRES_HOST_AUTH_METHOD=trust`. The connection string then has no password, so no secret goes into the repository, and trust is reachable only from the local machine.
- API: `ASPNETCORE_ENVIRONMENT=Development`, `ASPNETCORE_URLS=http://localhost:5080`, `Database__ConnectionString=Host=localhost;Port=5432;Username=postgres;Database=gameover`, then `dotnet run --project src/Server/Host/GameOver.Host`. Check with `curl http://localhost:5080/health/ready`.
- Test syntax follows Microsoft.Testing.Platform mode in `global.json` (`dotnet test --solution`, `dotnet test --project`); the exact form is confirmed during verification.

## Steps

1. Draft the "Commands" section in `AGENTS.md` (replace the placeholder only).
2. Verify on Linux (Docker Engine in WSL2): clone the repository into an SDK container and run each command. The API container shares the dev database container's network namespace, so the documented `localhost` connection string works unchanged. Fix the commands until all pass.
3. Backlog `docs/backlog/epics/E01-platform.md`: S05 Done with notes (interim dev database, Windows-only service command, verification scope); S04 Done; E01-F03-S01 acceptance criteria gain "replaces the interim dev database command in `AGENTS.md`".
4. Inspection gate is not required: the story changes no code.

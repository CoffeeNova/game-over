# Local development

How to run the system on a development machine. Build, test, and format commands are in [AGENTS.md](../../AGENTS.md#commands).

Run from the repository root. Prerequisites: the .NET SDK pinned in `global.json` and Docker. Commands that set environment variables are shown for bash and PowerShell, because the API reads configuration only from environment variables.

## Dev environment

Interim: PostgreSQL only, until E01-F03-S01 adds the compose stack. Trust authentication without a password, reachable only from this machine:

```
docker run -d --name gameover-dev-db -p 127.0.0.1:5432:5432 -e POSTGRES_HOST_AUTH_METHOD=trust -e POSTGRES_DB=gameover postgres:18-alpine
docker rm -f gameover-dev-db    # stop and delete
```

## Run the API

Run the API against the dev database, then check `http://localhost:5080/health/ready`:

```bash
export ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:5080
export Database__ConnectionString="Host=localhost;Port=5432;Username=postgres;Database=gameover"
dotnet run --project src/Server/Host/GameOver.Host
```

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"; $env:ASPNETCORE_URLS = "http://localhost:5080"
$env:Database__ConnectionString = "Host=localhost;Port=5432;Username=postgres;Database=gameover"
dotnet run --project src/Server/Host/GameOver.Host
```

## Run the Windows service

Console mode, Windows only. E01-F03-S04 adds `--console` and a dev config pointing to the local API:

```
dotnet run --project src/Windows/GameOver.Windows.Service
```

# Local run configuration for the API

Status: draft, awaiting owner approval.

## Intent

A new developer clones the repository, starts the dev compose stack, and runs or debugs `GameOver.Host` from Rider, Visual Studio, or `dotnet run` without looking up environment variables. Secrets will appear sooner or later; they must never be committed, and supplying one locally must be "put the secret into a file and run".

## Goals

- Non-secret local settings (environment, URL, dev connection string) are committed and picked up by Rider, Visual Studio, and `dotnet run` with no setup.
- A run profile for the `migrate` command as well.
- Local secrets live in a file outside the repository, so they cannot be committed by accident.
- Production and CI behavior unchanged.

## Non-goals

- Secrets for any environment other than a developer machine.
- Local run setup for the web panel host or the Windows service (separate stories when needed).
- Wrapper scripts (E01-F01-S05: commands are plain `dotnet` and `docker` calls).

## Anti-goals

- A secret value in the repository, including in `launchSettings.json`.
- A configuration file source active outside `Development`.
- Integration tests whose result depends on a developer's local secrets.

## Approaches

1. `.env.example` plus gitignored `.env`, wired into a shared Rider run configuration in `.run/`. All values in one file, no host change, but `dotnet run` and Visual Studio do not read `.env`, which needs a loader script.
2. **Chosen by the owner:** committed `Properties/launchSettings.json` for non-secret values plus .NET User Secrets for secrets, loaded by the host only in `Development`. Works the same in Rider, Visual Studio, and `dotnet run`; secrets live in the user profile, outside the repository. Cost: a narrow exception to "configuration only from environment variables", recorded in an ADR.
3. `launchSettings.json` plus a gitignored `.env` for secrets only. Two mechanisms, and Rider support for an env file on a launch settings profile is unverified. Dropped.

## Decisions

- `src/Server/Host/GameOver.Host/Properties/launchSettings.json`, committed, two profiles:
  - `GameOver.Host`: `ASPNETCORE_ENVIRONMENT=Development`, `applicationUrl` `http://localhost:5080`, `Database__ConnectionString=Host=localhost;Port=5432;Username=postgres;Database=gameover`, no browser launch.
  - `migrate`: same variables, `commandLineArgs` `migrate`.
- `GameOver.Host.csproj` gets a fixed `UserSecretsId`. The user secrets configuration provider ships in the ASP.NET Core shared framework, so no new package.
- `UseEnvironmentConfigurationOnly` adds the user secrets source only when the environment is `Development`, before the environment variable sources, so an environment variable still wins over a secret (same precedence as the ASP.NET Core default builder, [app secrets](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets)). The method is renamed to say what it does now (builder's call on the name).
- Integration tests must not read a developer's secrets. `WebApplicationFactory` most likely runs the host in `Development` by default (hypothesis; confirm during implementation, for example by asserting the environment name in a test). `GameOverFactory` sets a non-`Development` environment explicitly.
- New ADR-0019 "Local development configuration": the exception (user secrets, `Development` only, never in images), why, and the alternatives above. `backend.md` rule and `overview.md` (line 261) get a pointer to it; ADR-0018's "reads only environment variables" stays true for deployed environments.
- Docs: `docs/operations/local-development.md` "Run the API" and "Apply migrations" become "start compose, run the `GameOver.Host` or `migrate` profile"; the shell variants stay for terminals without launch profiles; a short "Local secrets" section shows `dotnet user-secrets set <Key> <Value> --project src/Server/Host/GameOver.Host` and where the file lives. The `.env` file created earlier is deleted.
- Backlog: new story E01-F03-S06 "API run profiles and local secrets" under E01-F03 (one-command start).

## Tests

- Unit or integration: in `Development` a value from the user secrets source is visible in configuration; in `Production` it is not; an environment variable overrides a user secret.
- `GameOverFactory` host environment is not `Development`.
- Manual: Debug the `GameOver.Host` profile in Rider on a fresh clone with compose running, `GET /health/ready` returns 200; run the `migrate` profile, exit code 0.

## Left to the builder

- How to test the user secrets source without writing into the real user profile (for example a test-only `UserSecretsId` or asserting on the configuration sources).
- The exact new method name.

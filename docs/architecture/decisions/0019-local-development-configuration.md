# ADR-0019: Local development configuration

Status: Accepted

Design: [spec](../../superpowers/specs/2026-12-06-local-run-configuration-design.md).

## Context

The API reads configuration only from environment variables ([backend.md](../../../.agents/rules/backend.md), [ADR-0018](0018-azure-container-apps-shared-vm-postgresql.md)). On a developer machine this meant looking up and setting every variable by hand before running or debugging the API. Secrets will be needed locally sooner or later (token signing keys, client secrets, SMTP credentials); they must never be committed, and the repository is public.

## Decision

- `src/server/host/GameOver.Host/Properties/launchSettings.json` is committed with the non-secret local values and two profiles: `GameOver.Host` (API on `http://localhost:5080`) and `migrate`. Rider, Visual Studio, and `dotnet run` set these as environment variables of the process; the host still reads only environment variables from them. The file is not part of published output or images.
- Local secrets live in .NET User Secrets ([app secrets](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets)), `UserSecretsId` `gameover-host`, in the user profile outside the repository. The host adds this source only when the environment is `Development`, before the environment variable sources, so an environment variable overrides a secret.
- Integration tests run the host in the `Testing` environment (`WebApplicationFactory` defaults to `Development`), so a developer's secrets never affect test results.
- Deployed environments are unchanged: they never run in `Development` and read only environment variables.

## Alternatives

- Committed `.env.example` plus a gitignored `.env` wired into a shared Rider run configuration: one file for all values and no host change, but `dotnet run` and Visual Studio do not read `.env`, which needs a loader script.
- `launchSettings.json` plus a gitignored `.env` for secrets only: two mechanisms, and Rider support for an env file on a launch settings profile is not verified.

## Consequences

- A fresh clone runs and debugs the API after starting the dev compose stack, with no setup. Since E02-F05-S02 the stack needs one command first: the Zitadel bootstrap's `init` creates the untracked `deploy/compose/.env` with Zitadel's masterkey and admin password, and its `apply` writes the identity provider values into User Secrets, including those of the panel host (`UserSecretsId` `gameover-web-host`) ([local development](../../operations/local-development.md#identity-provider)).
- A narrow exception to "configuration only from environment variables": one file source, only in `Development`, outside the repository.
- Secrets in User Secrets are stored in plain text in the user profile; acceptable for development values only, never for production secrets.
- `WebApplicationFactory` turns on DI scope and build validation only in `Development`; the test factory turns them on explicitly for `Testing`.

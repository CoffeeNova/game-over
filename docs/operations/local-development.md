# Local development

How to run the system on a development machine. Build, test, and format commands are in [AGENTS.md](../../AGENTS.md#commands). To call the API by hand or from an agent, see [API requests](api-requests.md).

Run `dotnet` commands from `src/`, the .NET workspace ([ADR-0021](../architecture/decisions/0021-repository-layout.md)), and `docker compose` and `bash build/...` commands from the repository root. Prerequisites: the .NET SDK pinned in [src/global.json](../../src/global.json) and a Linux Docker engine with Docker Compose (on Windows see [Windows: reaching the Docker engine](#windows-reaching-the-docker-engine)). Commands that set environment variables are shown for bash and PowerShell, because the API reads configuration only from environment variables.

## Dev environment

[`deploy/compose/docker-compose.dev.yml`](../../deploy/compose/docker-compose.dev.yml) starts the services the API needs and applies migrations with the API image built from your working tree ([`deploy/docker/api.Dockerfile`](../../deploy/docker/api.Dockerfile)). For debugging, run the API on the host (see below); the `api` profile runs the same image in a container. All ports are published on `127.0.0.1` only.

| Service | Address | Purpose |
|---|---|---|
| PostgreSQL 18 | `localhost:5432`, database `gameover`, user `postgres`, no password (trust authentication) | Application database |
| Mailpit | SMTP `localhost:1025`, web UI [http://localhost:8025](http://localhost:8025) | Mail catcher: accepts every email and shows it in the UI; nothing is delivered |
| `migrate` | none | One-shot: applies the migrations of all modules on every `up`, then exits |
| `api` (profile `api`) | [http://localhost:5081](http://localhost:5081) | The API image of your working tree, to check the image itself; starts after `migrate` succeeded |

```
docker compose -f deploy/compose/docker-compose.dev.yml up -d --wait --build    # start, rebuild the API image
docker compose -f deploy/compose/docker-compose.dev.yml wait migrate            # block until migrations are applied
docker compose -f deploy/compose/docker-compose.dev.yml --profile api up -d --wait --build    # also run the API container
docker compose -f deploy/compose/docker-compose.dev.yml --profile api down      # stop, keep data
docker compose -f deploy/compose/docker-compose.dev.yml --profile api down -v   # stop and delete data
```

`--wait` does not wait for `migrate` to finish (a running container without a health check counts as ready), so run `wait migrate` before using the database; it exits with the exit code of `migrate`. The first `--build` takes about a minute; later builds reuse the Docker layer cache. Drop `--build` to start with the image built last time.

If you used the earlier interim database, remove it once, because it holds port 5432: `docker rm -f gameover-dev-db`.

If your local database was created before the switch to snake_case names ([ADR-0020](../architecture/decisions/0020-snake-case-database-naming.md)), recreate it once: the regenerated `Initial` migrations do not upgrade the old PascalCase tables. Run `docker compose -f deploy/compose/docker-compose.dev.yml --profile api down -v`, then start the stack and `wait migrate` as above. Database tables and columns are snake_case, so SQL needs no quotes: `SELECT * FROM identity.users;`.

## Apply migrations

The API never migrates on its own. The dev stack applies migrations through the `migrate` service on every `up` (see above). To apply them without the container, for example after adding a migration while the stack runs, run the `migrate` launch profile (Rider and Visual Studio list it too); running it again when nothing is pending changes nothing:

```
dotnet run --project server/host/GameOver.Host --launch-profile migrate
```

Without launch profiles, set the variables yourself:

```bash
export Database__ConnectionString="Host=localhost;Port=5432;Username=postgres;Database=gameover"
export Identity__EmailVerification__PublicBaseUrl=http://localhost:5080
export Notifications__Smtp__Host=localhost Notifications__Smtp__Security=None Notifications__Smtp__SenderAddress=no-reply@gameover.local
dotnet run --project server/host/GameOver.Host --no-launch-profile -- migrate
```

```powershell
$env:Database__ConnectionString = "Host=localhost;Port=5432;Username=postgres;Database=gameover"
$env:Identity__EmailVerification__PublicBaseUrl = "http://localhost:5080"
$env:Notifications__Smtp__Host = "localhost"; $env:Notifications__Smtp__Security = "None"; $env:Notifications__Smtp__SenderAddress = "no-reply@gameover.local"
dotnet run --project server/host/GameOver.Host --no-launch-profile -- migrate
```

The command exits with 0 on success, a non-zero code on any failure, and 2 for an unknown command. Deploys run the same command as a one-shot job before the API starts.

The `migrate` and `cleanup` commands build the same host as the API and validate all its start-validated options, so they need the settings without defaults even though they do not use them: `Identity__EmailVerification__PublicBaseUrl`, `Notifications__Smtp__Host`, and `Notifications__Smtp__SenderAddress` (see [Run the API](#run-the-api)). The `migrate` and `cleanup` launch profiles and the compose file already set them. A deployed job needs them too ([deployment](../architecture/deployment.md) section 1).

## Run the cleanup job

`cleanup` deletes expired data and exits: unverified accounts older than 7 days that have no valid verification link, expired pending registrations, and send-log rows older than one day ([ADR-0022](../architecture/decisions/0022-scheduled-jobs-as-container-jobs.md)). In Azure it runs hourly as a container job; locally you run it by hand with the `cleanup` launch profile (Rider and Visual Studio list it too):

```
dotnet run --project server/host/GameOver.Host --launch-profile cleanup
```

Without launch profiles, set the same variables as for `migrate` and pass `cleanup` instead. It exits with 0 on success and a non-zero code on any failure. Running it again right after deletes nothing more.

## Run the API

With the dev stack running, run or debug the `GameOver.Host` launch profile ([launchSettings.json](../../src/server/host/GameOver.Host/Properties/launchSettings.json)), then check `http://localhost:5080/health/ready`. Rider and Visual Studio list the profile; from a terminal:

```
dotnet run --project server/host/GameOver.Host
```

The profile sets `ASPNETCORE_ENVIRONMENT=Development`, the URL, the dev connection string, and every optional setting below with its default value; change a value there to try it locally. Without launch profiles, set the variables yourself:

```bash
export ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:5080
export Database__ConnectionString="Host=localhost;Port=5432;Username=postgres;Database=gameover"
export Identity__EmailVerification__PublicBaseUrl=http://localhost:5080
export Notifications__Smtp__Host=localhost Notifications__Smtp__Security=None Notifications__Smtp__SenderAddress=no-reply@gameover.local
dotnet run --project server/host/GameOver.Host --no-launch-profile
```

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"; $env:ASPNETCORE_URLS = "http://localhost:5080"
$env:Database__ConnectionString = "Host=localhost;Port=5432;Username=postgres;Database=gameover"
$env:Identity__EmailVerification__PublicBaseUrl = "http://localhost:5080"
$env:Notifications__Smtp__Host = "localhost"; $env:Notifications__Smtp__Security = "None"; $env:Notifications__Smtp__SenderAddress = "no-reply@gameover.local"
dotnet run --project server/host/GameOver.Host --no-launch-profile
```

Required settings (no default; the host does not start without a valid value):

| Variable | Meaning |
|---|---|
| `Identity__EmailVerification__PublicBaseUrl` | Base address of the links in verification emails, never taken from the request's `Host` header. An origin only (scheme, host, optional port): no path other than `/`, no query, fragment, or user information. `https` except in Development and Testing |
| `Notifications__Smtp__Host` | SMTP server host. Locally: `localhost` (Mailpit) |
| `Notifications__Smtp__SenderAddress` | The `From` address of every email. Must be an email address |

Optional settings:

| Variable | Default | Meaning |
|---|---|---|
| `Identity__Registration__MinimumResponseTime` | `00:00:00` (disabled) | An accepted registration is not answered earlier than this. From `00:00:00` to `00:00:05`; other values stop the startup. See [security](../architecture/security-and-privacy.md) section 4 |
| `Identity__EmailVerification__PerAccountCap` | `3` | Most emails one account gets within `PerAccountWindow`. A registration over the limit still answers `202` but stores and sends nothing. Zero or more |
| `Identity__EmailVerification__PerAccountWindow` | `00:10:00` | Rolling window of `PerAccountCap`. Must be positive |
| `Identity__EmailVerification__GlobalHourlyCap` | `50` | Most emails the environment sends per hour. A registration over the cap still answers `202` but stores and sends nothing. Zero or more |
| `Identity__EmailVerification__GlobalDailyCap` | `200` | Same, per day. Zero or more |
| `Notifications__Smtp__Port` | `1025` | SMTP port, 1 to 65535. The launch profiles set `1025` (Mailpit) |
| `Notifications__Smtp__Security` | `StartTls` | `None`, `StartTls`, or `SslOnConnect`. The launch profiles and the compose file set `None` for Mailpit, which has no TLS |
| `Notifications__Smtp__UserName` | none | Optional SMTP user name. Leave it unset for no authentication; an empty value can trigger authentication, so the launch profiles do not set it |
| `Notifications__Smtp__Password` | empty | SMTP password. A secret: User Secrets locally (`Notifications:Smtp:Password`, see [Local secrets](#local-secrets)), Key Vault in Azure; never in `launchSettings.json` |
| `Notifications__Smtp__SenderName` | `Game Over` | Display name of the sender |
| `Notifications__Smtp__Timeout` | `00:00:30` | Timeout of each SMTP operation, from `00:00:01` to `00:10:00` |

Emails are queued in memory (capacity 1000; a full queue drops the message and logs a warning) and sent by a background worker with the `Notifications__Smtp__Timeout` SMTP timeout and up to 3 attempts (waits of 1 s and 5 s). Logs carry only the email kind, a message ID, and the SMTP status code.

Never add `Include Error Detail` or `Log Parameters` to `Database__ConnectionString`: both are off by default ([Npgsql connection string parameters](https://www.npgsql.org/doc/connection-string-parameters.html)) and would put personal data such as emails into logs.

## Read emails in Mailpit

With the dev stack running and the API configured as above, every email the API sends lands in Mailpit at [http://localhost:8025](http://localhost:8025); nothing is delivered.

1. Register: `POST http://localhost:5080/api/v1/registrations` with a new email (the Bruno request `Registration/register-parent` does it).
2. Open the newest message in Mailpit. The verification link looks like `http://localhost:5080/verify-email?token=...&locale=en-US` (`locale` is the registration's language, which the page uses before the browser's); its base is `Identity__EmailVerification__PublicBaseUrl`. The `api` service of the compose file sets it to `http://localhost:5081`, so links from that container point there.
3. Open the link in a browser and press Confirm. Opening it alone changes nothing; the first Confirm shows the success page, and a second Confirm for the same link shows the invalid-link page.

The language of the email and the page follows the registration's `locale` or the request's `Accept-Language`; the page uses the browser's language. Scenarios: [email-verification.md](test-scenarios/e2e/server/email-verification.md).

## Local secrets

Settings that are secret go into .NET User Secrets, never into the repository or `launchSettings.json` ([ADR-0019](../architecture/decisions/0019-local-development-configuration.md)). Use the configuration key with `:` as the separator:

```
dotnet user-secrets set <Section>:<Key> <Value> --project server/host/GameOver.Host
dotnet user-secrets list --project server/host/GameOver.Host
```

The values are stored in plain text in `%APPDATA%\Microsoft\UserSecrets\gameover-host\secrets.json` (Windows) or `~/.microsoft/usersecrets/gameover-host/secrets.json` (Linux, macOS); you can also edit that file directly. The host reads it only when `ASPNETCORE_ENVIRONMENT` is `Development`, and an environment variable with the same key (`<Section>__<Key>`) overrides it. Integration tests run in the `Testing` environment and never read it.

## Add a migration

Each module keeps its migrations in `src/server/modules/<module>/GameOver.<Module>.Infrastructure/Persistence/Migrations`. After changing a module's entities or their configuration, with `Database__ConnectionString` set as above (no connection is made):

```
dotnet ef migrations add <Name> --project server/modules/<module>/GameOver.<Module>.Infrastructure --startup-project server/host/GameOver.Host --context <Module>DbContext --output-dir Persistence/Migrations
```

Migrations must keep the previous release working (expand/contract): see the migration rules in [backend.md](../../.agents/rules/backend.md).

## Update the OpenAPI document

Every build of `GameOver.Host` (also through `server.slnf` or `linux.slnf`) regenerates the API contract [src/server/host/openapi/gameover-api-v1.json](../../src/server/host/openapi/gameover-api-v1.json) from the endpoints under `/api/v1` ([ADR-0017](../architecture/decisions/0017-independent-web-panel.md)). No database or environment variables are needed. Commit the file together with the endpoint change: the `API contract` workflow fails when the committed file differs from a fresh build.

Within `/api/v1` only additive changes pass. To check a change against `main` before pushing, install [oasdiff](https://github.com/oasdiff/oasdiff/releases/tag/v1.41.0) (the version pinned in `.github/workflows/api-contract.yml`) on `PATH` and run from Git Bash or Linux:

```
git fetch origin
bash build/check-openapi-breaking.sh origin/main
```

Exit code 0 means no breaking change. An intended breaking change needs `/api/v2` or the owner's approval through the pull request label `api-breaking-approved`.

## Run the Windows service

Console mode, Windows only. E01-F03-S04 adds `--console` and a dev config pointing to the local API:

```
dotnet run --project windows/GameOver.Windows.Service
```

## Check dependency licenses

The `Licenses` CI job checks every NuGet package of `GameOver.slnx`, including transitive ones, against [build/license-allowlist.json](../../build/license-allowlist.json) ([ADR-0011](../architecture/decisions/0011-license-agpl.md)). Run the same check locally after adding or updating a package:

```
dotnet tool restore
dotnet restore GameOver.slnx
dotnet nuget-license -i GameOver.slnx -t -a ../build/license-allowlist.json -override ../build/license-overrides.json -o Markdown -err
```

No rows and exit code 0 mean the check passed. On a failure, choose another package. If the tool cannot read the license (for example only a dead license URL), read the license yourself and add an entry with the exact version and a reason to [build/license-overrides.json](../../build/license-overrides.json). Drop `-a ...` and `-err` to list all packages with their licenses.

## Windows: reaching the Docker engine

The dev stack and the integration tests (Testcontainers) need a Linux Docker engine. Two options on Windows; Docker Engine in WSL2 is the default.

### Docker Engine in WSL2 (default, verified)

1. Install Docker Engine and the Compose plugin inside a WSL2 distribution (for example Ubuntu) following the [Docker Engine install guide](https://docs.docker.com/engine/install/ubuntu/).
2. Let dockerd also listen on TCP on the loopback address. Create `/etc/systemd/system/docker.service.d/override.conf` in WSL:
   ```
   [Service]
   ExecStart=
   ExecStart=/usr/bin/dockerd -H fd:// -H tcp://127.0.0.1:2375 --tls=false --containerd=/run/containerd/containerd.sock
   ```
   Then run `sudo systemctl daemon-reload && sudo systemctl restart docker`. WSL2 forwards `localhost` ports to Windows.
3. Install a Windows `docker` CLI with the Compose plugin (static binaries from [download.docker.com](https://download.docker.com/win/static/stable/x86_64/) or a package manager).
4. Point Windows tools at the engine with a user environment variable, then open a new terminal:
   ```powershell
   [Environment]::SetEnvironmentVariable("DOCKER_HOST", "tcp://localhost:2375", "User")
   ```
   `DOCKER_HOST` is required. A docker context (`docker context create wsl --docker host=tcp://localhost:2375`) is enough for the `docker` CLI, but Testcontainers ignores it, tries `npipe://./pipe/docker_engine`, and every integration test fails with `Failed to connect to Docker endpoint`.

Warning: this TCP endpoint has no TLS and no authentication. Every process on this machine can control Docker, which is equivalent to root in the WSL distribution. Bind it to `127.0.0.1` only, never to `0.0.0.0` or a network address.

Troubleshooting: `error getting credentials - err: exec: "docker-credential-wincred": executable file not found` on `docker compose up` or `docker pull` means `%USERPROFILE%\.docker\config.json` sets `"credsStore": "wincred"` (often left by an uninstalled Docker Desktop or Rancher Desktop) but the helper is not installed. Remove that line, or install `docker-credential-wincred`.

### Docker Desktop (not verified)

Install Docker Desktop with the WSL2 backend. The `docker` CLI and Testcontainers use its default named pipe; do not set `DOCKER_HOST`. Check its [license terms](https://docs.docker.com/subscription/desktop-license/) for your use.

# Local development

How to run the system on a development machine. Build, test, and format commands are in [AGENTS.md](../../AGENTS.md#commands). To call the API by hand or from an agent, see [API requests](api-requests.md).

Run `dotnet` commands from `src/`, the .NET workspace ([ADR-0021](../architecture/decisions/0021-repository-layout.md)), and `docker compose` and `bash build/...` commands from the repository root. Prerequisites: the .NET SDK pinned in [src/global.json](../../src/global.json) and a Linux Docker engine with Docker Compose (on Windows see [Windows: reaching the Docker engine](#windows-reaching-the-docker-engine)). Commands that set environment variables are shown for bash and PowerShell, because the API reads configuration only from environment variables.

## Dev environment

[`deploy/compose/docker-compose.dev.yml`](../../deploy/compose/docker-compose.dev.yml) starts the services the API needs and applies migrations with the API image built from your working tree ([`deploy/docker/api.Dockerfile`](../../deploy/docker/api.Dockerfile)). For debugging, run the API on the host (see below); the `api` profile runs the same image in a container. All ports are published on `127.0.0.1` only.

| Service | Address | Purpose |
|---|---|---|
| PostgreSQL 18 | `localhost:5432`, database `gameover`, user `postgres`, no password (trust authentication) | Application database; also holds Zitadel's database `zitadel` |
| Mailpit | SMTP `localhost:1025`, web UI [http://localhost:8025](http://localhost:8025) | Mail catcher: accepts every email and shows it in the UI; nothing is delivered |
| `migrate` | none | One-shot: applies the migrations of all modules on every `up`, then exits |
| `api` (profile `api`) | [http://localhost:5081](http://localhost:5081) | The API image of your working tree, to check the image itself; starts after `migrate` succeeded |
| `identity-proxy` (Traefik) | [http://localhost:8080](http://localhost:8080) | Reverse proxy in front of Zitadel and Login V2; the only published port of the identity provider. See [Identity provider](#identity-provider) |
| `zitadel` | through the proxy, console [http://localhost:8080/ui/console](http://localhost:8080/ui/console) | Parent and device identity provider ([ADR-0024](../architecture/decisions/0024-external-identity-provider.md)) |
| `zitadel-login` | through the proxy, [http://localhost:8080/ui/v2/login](http://localhost:8080/ui/v2/login) | Zitadel's Login V2: sign-in and registration pages |
| `zitadel-bootstrap-volume` | none | One-shot: hands the token volumes to the Zitadel user, then exits |

Once per clone, before the first `up`, create the untracked `deploy/compose/.env` with Zitadel's masterkey and admin password (from `src/`; it keeps an existing file). The file lives in the main checkout, also when you run the script from a worktree, so `docker compose` commands run in a worktree need `--env-file <main checkout>/deploy/compose/.env`:

```
dotnet run ../deploy/compose/scripts/zitadel-bootstrap.cs -- init
```

```
docker compose -f deploy/compose/docker-compose.dev.yml up -d --wait --build    # start, rebuild the API image
docker compose -f deploy/compose/docker-compose.dev.yml --profile api up -d --wait --build    # also run the API container
docker compose -f deploy/compose/docker-compose.dev.yml --profile api down      # stop, keep data
docker compose -f deploy/compose/docker-compose.dev.yml --profile api down -v   # stop and delete data
```

`--wait` returns once the migrations are applied and Zitadel, Login V2, and the proxy are healthy: about a minute on the first start, while Zitadel creates its database. `mailpit` starts only after `migrate` succeeded, so a failed `migrate` makes `up` fail with `service "migrate" didn't complete successfully` (`docker compose -f deploy/compose/docker-compose.dev.yml logs migrate` shows why). Without that dependency, Docker Compose 5.1 reports an error when `migrate` exits while `--wait` still waits for other services, and `docker compose wait migrate` finds no container once it has exited. The first `--build` takes about a minute; later builds reuse the Docker layer cache. Drop `--build` to start with the image built last time. Every `docker compose` command for this file, `down` included, needs `deploy/compose/.env`.

If you used the earlier interim database, remove it once, because it holds port 5432: `docker rm -f gameover-dev-db`.

If your local database was created before the switch to snake_case names ([ADR-0020](../architecture/decisions/0020-snake-case-database-naming.md)), recreate it once: the regenerated `Initial` migrations do not upgrade the old PascalCase tables. Run `docker compose -f deploy/compose/docker-compose.dev.yml --profile api down -v`, then start the stack as above. Database tables and columns are snake_case, so SQL needs no quotes: `SELECT * FROM identity.parents;`.

If your local database still has the Identity tables from before 2026-12-11 (`identity.users`, `identity.user_logins`, `identity.pending_registrations`, ...), drop the schema once: Identity's migrations were replaced by a new `Initial` that does not upgrade them. Run `docker compose -f deploy/compose/docker-compose.dev.yml exec postgres psql -U postgres -d gameover -c "DROP SCHEMA identity CASCADE"`, then apply migrations (below). This deletes the local parent accounts; the users in Zitadel stay, and `POST /api/v1/parents` creates their parents again.

## Apply migrations

The API never migrates on its own. The dev stack applies migrations through the `migrate` service on every `up` (see above). To apply them without the container, for example after adding a migration while the stack runs, run the `migrate` launch profile (Rider and Visual Studio list it too); running it again when nothing is pending changes nothing:

```
dotnet run --project server/host/GameOver.Host --launch-profile migrate
```

Without launch profiles, set the variables yourself. These examples use the provider audience and parent client ID written to User Secrets by the [bootstrap](#identity-provider):

```bash
export ASPNETCORE_ENVIRONMENT=Development IdentityProvider__Authority=http://localhost:8080 IdentityProvider__AllowInsecureHttp=true
export Database__ConnectionString="Host=localhost;Port=5432;Username=postgres;Database=gameover"
export Notifications__Smtp__Host=localhost Notifications__Smtp__Security=None Notifications__Smtp__SenderAddress=no-reply@gameover.local
dotnet run --project server/host/GameOver.Host --no-launch-profile -- migrate
```

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"; $env:IdentityProvider__Authority = "http://localhost:8080"; $env:IdentityProvider__AllowInsecureHttp = "true"
$env:Database__ConnectionString = "Host=localhost;Port=5432;Username=postgres;Database=gameover"
$env:Notifications__Smtp__Host = "localhost"; $env:Notifications__Smtp__Security = "None"; $env:Notifications__Smtp__SenderAddress = "no-reply@gameover.local"
dotnet run --project server/host/GameOver.Host --no-launch-profile -- migrate
```

The command exits with 0 on success, a non-zero code on any failure, and 2 for an unknown command. Deploys run the same command as a one-shot job before the API starts.

The `migrate` and `cleanup` commands build the same host as the API and validate all its start-validated options, so they need the settings without defaults even though they do not use them: `IdentityProvider__Authority`, `IdentityProvider__Audience`, `IdentityProvider__ParentClientId`, `Notifications__Smtp__Host`, and `Notifications__Smtp__SenderAddress` (see [Run the API](#run-the-api)). The launch profiles and [bootstrap](#identity-provider) provide the local values; the compose file supplies placeholders. A deployed job needs them too ([deployment](../architecture/deployment.md) section 1).

## Run the cleanup job

`cleanup` runs every registered cleanup job and exits ([ADR-0022](../architecture/decisions/0022-scheduled-jobs-as-container-jobs.md)). The Devices job `devices-pairings` deletes unconfirmed pairing requests at least one hour past expiry and confirmed ones at least 24 hours past confirmation. The Devices job `devices-accounts` deletes device accounts 90 days after they were removed from the PC. The job `families-outbox` delivers integration events that are at least 5 minutes old and still stored, because a handler failed or the API stopped before delivery ([ADR-0031](../architecture/decisions/0031-transactional-outbox.md)); every module has such a job, and it does nothing in a module without an outbox table. In Azure it is to run as a container job; locally you run it by hand with the `cleanup` launch profile (Rider and Visual Studio list it too):

```
dotnet run --project server/host/GameOver.Host --launch-profile cleanup
```

Without launch profiles, set the same variables as for `migrate` and pass `cleanup` instead. A failed job does not stop the others: the command runs them all, logs `Cleanup <job> failed with <exception type>` and the stack trace without the exception message (or `Cleanup <job> failed for <n> rows.` when a job reports failed rows), and exits with 1. It exits with 0 when every job succeeded. `devices-pairings` also fails when the identity provider did not answer for a pairing whose identity must be deactivated; the next run repeats it. A `<schema>-outbox` job fails when an event could not be delivered. Running it again right after deletes nothing more.

## Run the API

With the dev stack running and the [identity provider bootstrap](#identity-provider) applied, run or debug the `GameOver.Host` launch profile ([launchSettings.json](../../src/server/host/GameOver.Host/Properties/launchSettings.json)), then check `http://localhost:5080/health/ready`. Rider and Visual Studio list the profile; from a terminal:

```
dotnet run --project server/host/GameOver.Host
```

The profile sets `ASPNETCORE_ENVIRONMENT=Development`, the URL, the dev connection string, the provider authority, and optional settings; the bootstrap writes the provider audience and parent client ID to User Secrets. Without launch profiles, set the variables yourself, including the provider authority; the examples use the audience and parent client ID written by the bootstrap:

```bash
export ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:5080
export Database__ConnectionString="Host=localhost;Port=5432;Username=postgres;Database=gameover"
export IdentityProvider__Authority=http://localhost:8080 IdentityProvider__AllowInsecureHttp=true
export Notifications__Smtp__Host=localhost Notifications__Smtp__Security=None Notifications__Smtp__SenderAddress=no-reply@gameover.local
dotnet run --project server/host/GameOver.Host --no-launch-profile
```

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"; $env:ASPNETCORE_URLS = "http://localhost:5080"
$env:Database__ConnectionString = "Host=localhost;Port=5432;Username=postgres;Database=gameover"
$env:IdentityProvider__Authority = "http://localhost:8080"; $env:IdentityProvider__AllowInsecureHttp = "true"
$env:Notifications__Smtp__Host = "localhost"; $env:Notifications__Smtp__Security = "None"; $env:Notifications__Smtp__SenderAddress = "no-reply@gameover.local"
dotnet run --project server/host/GameOver.Host --no-launch-profile
```

Required settings (no default; the host does not start without a valid value):

| Variable | Meaning |
|---|---|
| `IdentityProvider__Authority` | Provider issuer URL. Absolute and HTTPS unless `IdentityProvider__AllowInsecureHttp` is `true`. The launch profiles use `http://localhost:8080` |
| `IdentityProvider__Audience` | Expected access token audience, the Zitadel project ID. The bootstrap writes it to User Secrets |
| `IdentityProvider__ParentClientId` | Expected parent token client ID, the Zitadel `web-panel` client ID. The bootstrap writes it to User Secrets |
| `Notifications__Smtp__Host` | SMTP server host. Locally: `localhost` (Mailpit) |
| `Notifications__Smtp__SenderAddress` | The `From` address of every email. Must be an email address |

Optional settings:

| Variable | Default | Meaning |
|---|---|---|
| `Proxy__TrustedNetworks__0` | unset | First trusted proxy CIDR range; add more with consecutive indexes. With none configured, forwarded client addresses are ignored. Azure values and ingress verification are covered by E01-F05 |
| `Devices__Pairing__MaxPending` | `2000` | Maximum pending, unexpired pairing requests. Must be at least `1`. Start requests at the limit receive `503` with `Retry-After: 60`. The API, `migrate`, and `cleanup` profiles validate it at startup. |
| `IdentityProvider__Management__ServiceAccountKey` | unset | Zitadel service account JSON key. A secret in User Secrets locally; checked at startup when set (empty counts as unset) and required only for provider management operations |
| `IdentityProvider__AllowInsecureHttp` | `false` | Allows plain `http` for the provider authority, discovery, and userinfo endpoints, and allows `IdentityProvider__BackchannelAddress`. Local runs only: the launch profiles and the compose `api` service set `true`; leave it unset in deployed environments, where startup then requires `https` |
| `IdentityProvider__BackchannelAddress` | unset | Origin (no path, query, fragment, or user information) where the API calls the provider when the issuer address does not reach it, as inside the compose network. Requests to the issuer's origin go there with the issuer's host in the `Host` header, so issuer and endpoints stay unchanged. The compose `api` service sets `http://identity-proxy:8080`. Startup rejects it unless `IdentityProvider__AllowInsecureHttp` is `true`; unset on the host and in Azure |
| `Notifications__Smtp__Port` | `1025` | SMTP port, 1 to 65535. The launch profiles set `1025` (Mailpit) |
| `Notifications__Smtp__Security` | `StartTls` | `None`, `StartTls`, or `SslOnConnect`. The launch profiles and the compose file set `None` for Mailpit, which has no TLS |
| `Notifications__Smtp__UserName` | none | Optional SMTP user name. Leave it unset for no authentication; an empty value can trigger authentication, so the launch profiles do not set it |
| `Notifications__Smtp__Password` | empty | SMTP password. A secret: User Secrets locally (`Notifications:Smtp:Password`, see [Local secrets](#local-secrets)), Key Vault in Azure; never in `launchSettings.json` |
| `Notifications__Smtp__SenderName` | `Game Over` | Display name of the sender |
| `Notifications__Smtp__Timeout` | `00:00:30` | Timeout of each SMTP operation, from `00:00:01` to `00:10:00` |

Emails are queued in memory (capacity 1000; a full queue drops the message and logs a warning) and sent by a background worker with the `Notifications__Smtp__Timeout` SMTP timeout and up to 3 attempts (waits of 1 s and 5 s). Logs carry only the email kind, a message ID, and the SMTP status code.

Never add `Include Error Detail` or `Log Parameters` to `Database__ConnectionString`: both are off by default ([Npgsql connection string parameters](https://www.npgsql.org/doc/connection-string-parameters.html)) and would put personal data such as emails into logs.

## Run the panel host

The panel host (`GameOver.Web.Host`) serves the web panel, signs parents in, and forwards `/api` and `/hubs` to the API ([ADR-0016](../architecture/decisions/0016-web-panel-bff.md)). With the dev stack running, the [bootstrap](#identity-provider) applied, and the API running on `http://localhost:5080`:

```
dotnet run --project web/host/GameOver.Web.Host
```

Open [http://localhost:5090](http://localhost:5090). To sign in, open [http://localhost:5090/auth/login](http://localhost:5090/auth/login). Always use `localhost`, not `127.0.0.1`: the redirect addresses are registered for it.

The host reads environment variables, and User Secrets (`gameover-web-host`) in `Development`. It checks all values at startup and names the wrong key:

| Variable | Default | Meaning |
|---|---|---|
| `Oidc__Authority` | none | Provider issuer URL, `https` unless `Oidc__AllowInsecureHttp` is `true`. The bootstrap writes it to User Secrets |
| `Oidc__ClientId`, `Oidc__ClientSecret` | none | The confidential client `web-panel`. The bootstrap writes them to User Secrets |
| `Oidc__AudienceScope` | none | The scope that puts the API's audience into the access token. The bootstrap writes it to User Secrets |
| `Oidc__AllowInsecureHttp` | `false` | Allows plain `http` for the provider. Local runs only; the launch profile sets `true` |
| `Panel__Origin` | none | The address of the panel in the browser, without a path: `https`, or `http` for a loopback host. Redirect addresses and the `Origin` check use it. The launch profile sets `http://localhost:5090` |
| `Api__BaseAddress` | none | The API's address without a path, `https` unless `Api__AllowInsecureHttp` is `true`. The launch profile sets `http://localhost:5080` |
| `Api__AllowInsecureHttp` | `false` | Sends access tokens to the API unencrypted. Local runs only; the launch profile sets `true` |

For work on the panel and its host alone, `web.slnf` builds only them, their tests, and the shared projects they use.

## Test environment

For testing the server by hand without touching your development data: a separate, empty database `gameover_test`, the API of the current checkout, verified parents, and simulated PCs. It needs the [identity provider set up](#set-up) once and Node.js for the Bruno CLI. Agents use it through the skill [manual-test](../../.agents/skills/manual-test/SKILL.md). From `src/`, also in a worktree:

```
dotnet run ../deploy/compose/scripts/dev-test.cs -- <command>
```

| Command | What it does |
|---|---|
| `up` | Starts what is missing of the dev stack, creates `gameover_test`, builds the API from the current checkout, applies the migrations, and starts the API on `http://localhost:5080`. Run it again to rebuild and restart the API; the data stays |
| `parent [--no-family]` | Creates a parent with a verified email, an account, and a family, without a browser or an email |
| `fake-device [--parent <n>]` | Pairs a simulated PC with the family of a parent. To the server a PC is a key and a device record; no Windows runs |
| `fake-device --start-only` | Only starts a pairing and prints its ID and the code that a PC would show. The parent who confirms it decides the family |
| `fake-device --finish <n>` | Gets the token of a PC whose pairing was confirmed |
| `bru <request> [--parent <n>] [--device <n>] [--var <name>=<value>]... [--collection <folder>]` | Runs one request of the [Bruno collection](api-requests.md) with valid tokens, which it renews itself. `baseUrl` and `identityProviderUrl` cannot be changed, so the tokens stay on this machine |
| `cleanup` | Runs the [cleanup job](#run-the-cleanup-job) against `gameover_test` |
| `status` | Shows the environment, its parents, and its PCs |
| `down` | Removes the API process, the database, and the Zitadel users it created, and stops the services that `up` started. It keeps the user of a PC that the database `gameover` knows too, in case a copy of it was loaded into `gameover_test` |

`<n>` counts from 1 in the order of creation; the default is the last one created. Exit codes: 0 success, 1 failure, 2 wrong usage; `bru` and `cleanup` return the code of the program they run.

- One environment per machine: the containers, ports, and database are shared by all worktrees, so `up` from another checkout is refused until `down`. Port 5080 is also the port of the `GameOver.Host` launch profile: stop that API first.
- The state, the published API, and `api.log` are in `.scratch/dev-test/` of the main checkout. `state.json` holds tokens and private keys of the test users: never print or share it.
- `down` stops the services that did not run before the first `up`. If you started using the dev stack after that, start it again.
- If the state folder is lost, `down` still removes the users of the PCs and drops the database, but the parents stay. In the [console](#use), delete the users named `dev-test-...`.

Security: `parent` signs in with the token of `login-client`, the service account of Login V2, which can sign in as any user of this local Zitadel without a password. The token must never exist outside a development machine.

## Read emails in Mailpit

With the dev stack running, every email lands in Mailpit at [http://localhost:8025](http://localhost:8025); nothing is delivered. Today only Zitadel sends emails (verification codes at registration, password reset), through the SMTP settings the bootstrap applies. The API's Notifications module has no caller since the built-in registration was removed.
## Identity provider

Parents and devices sign in with Zitadel ([ADR-0024](../architecture/decisions/0024-external-identity-provider.md)). The dev compose runs Zitadel v4.22.0, its Login V2, and a Traefik proxy; only the proxy is published, on `127.0.0.1:8080`, and Zitadel's external address is `http://localhost:8080`. Zitadel keeps all its state in the database `zitadel` of the `postgres` service, so `down -v` resets it together with the application data.

### Set up

From `src/`, with Docker running:

1. `dotnet run ../deploy/compose/scripts/zitadel-bootstrap.cs -- init` creates `deploy/compose/.env` with a random masterkey (`ZITADEL_MASTERKEY`), console admin password (`ZITADEL_ADMIN_PASSWORD`), and Login V2 cookie secret (`ZITADEL_LOGIN_COOKIE_SECRET`). The file is git-ignored. `init` only adds the settings that are missing and never changes a line that exists, so run it again after an update that needs a new setting. It refuses to generate a masterkey or admin password while the Docker volume `gameover-dev_zitadel-bootstrap` exists, because Zitadel already ran and a new value does not fit its data: see [When .env is lost](#when-env-is-lost).
2. Start the stack (see [Dev environment](#dev-environment)). On the first start Zitadel creates its database, the organization `GameOver`, the console user `admin`, and two machine users with tokens in Docker volumes: `bootstrap` (instance owner, used only by the next step) and `login-client` (used by Login V2).
3. `dotnet run ../deploy/compose/scripts/zitadel-bootstrap.cs -- apply` configures the instance and writes the generated values into User Secrets (table below). Run it again whenever you like: it changes only what differs and prints `unchanged` for the rest.
4. `apply` also writes the API's audience, parent client ID, and service account key into `deploy/compose/.env` (`IDENTITY_PROVIDER_AUDIENCE`, `IDENTITY_PROVIDER_PARENT_CLIENT_ID`, `IDENTITY_PROVIDER_SERVICE_ACCOUNT_KEY`) for the compose `api` service. Recreate it afterwards: `docker compose -f ../deploy/compose/docker-compose.dev.yml --profile api up -d --build api`. Without these entries the service starts with placeholders and rejects parent tokens.
5. `apply` also writes `bruno/.env` (git-ignored) with `IDENTITY_PROVIDER_PROJECT_ID`, `WEB_PANEL_CLIENT_ID`, and `WEB_PANEL_CLIENT_SECRET` for the Bruno `Identity provider` requests. Other lines in that file stay as they are. Bruno reads these values from it, so after a new bootstrap nothing needs copying by hand.

`apply` sets:

- Instance: access tokens 15 minutes, refresh tokens 14 days idle, lockout off, "Ignore unknown usernames" on, password complexity (at least 8 characters with a digit; the product policy cannot be expressed in Zitadel), SMTP to Mailpit (`mailpit:1025`, sender `no-reply@gameover.local`), allowed languages `en`, `ru`, `es`, `pt`, `zh`, `it`, `fr` with `en` as default. Zitadel has no regional tags: `pt` is used for `pt-BR` and `zh` (Simplified Chinese) for `zh-Hans`.
- Project `GameOver`; its ID is the API audience. A parent or device token carries it in `aud` when the client asks for the scope `urn:zitadel:iam:org:project:id:<project ID>:aud`.
- Confidential client `web-panel` of the panel host: authorization code with PKCE (the client sends `S256`), client secret by HTTP Basic, refresh tokens, JWT access tokens, redirect URIs `http://localhost:5090/signin-oidc` (panel host) and `https://oauth.usebruno.com/callback` (Bruno System Browser sign-in), post-logout redirect URI `http://localhost:5090/signout-callback-oidc`. Dev mode is on because the URIs use `http`.
- Machine user `gameover-api` for the API's calls to the management API, with the role `ORG_USER_MANAGER` in the organization `GameOver` only (create, change, and delete users, their keys and metadata, and end their sessions) and one JSON key. Keys other than the one in User Secrets are removed.

For parent API calls, request `openid profile email urn:zitadel:iam:org:project:id:<project ID>:aud` from `web-panel`. The API reads the verified flag from the access token or userinfo; without `email` a missing flag is treated as false. Without `profile` the parent's login (the first name) is not copied. Both the API on the host and the compose `api` container accept parent tokens. Inside the container `http://localhost:8080` is the container itself, so it reaches Zitadel through `IdentityProvider__BackchannelAddress` and reads the audience and client ID from `deploy/compose/.env` (step 4 above).

### Generated values in User Secrets

`apply` writes these with `dotnet user-secrets set ... --id <id>` ([Local secrets](#local-secrets)). It keeps a stored client secret or key that still matches Zitadel, and creates a new one only when it is missing: delete the entry and run `apply` again to rotate it.

| User Secrets ID | Key | Value |
|---|---|---|
| `gameover-host` (API) | `IdentityProvider:Authority` | `http://localhost:8080` |
| `gameover-host` | `IdentityProvider:Audience` | ID of the project `GameOver` |
| `gameover-host` | `IdentityProvider:ParentClientId` | Client ID of `web-panel` |
| `gameover-host` | `IdentityProvider:Management:ServiceAccountKey` | JSON key of the machine user `gameover-api` (secret) |
| `gameover-web-host` (panel host) | `Oidc:Authority` | `http://localhost:8080` |
| `gameover-web-host` | `Oidc:Audience` | ID of the project `GameOver`, for the e2e tests; the panel host does not read it |
| `gameover-web-host` | `Oidc:AudienceScope` | `urn:zitadel:iam:org:project:id:<project ID>:aud`, the scope that puts the API's audience into the access token |
| `gameover-web-host` | `Oidc:ClientId` | Client ID of `web-panel` |
| `gameover-web-host` | `Oidc:ClientSecret` | Client secret of `web-panel` (secret) |

If your `gameover-web-host` secrets have no `Oidc:AudienceScope` yet, run `apply` again: the panel host does not start without it.

### Use

- Console: [http://localhost:8080/ui/console](http://localhost:8080/ui/console), user `admin@gameover.localhost`, password `ZITADEL_ADMIN_PASSWORD` from `deploy/compose/.env`.
- Registration and sign-in run on Login V2. Registration asks for first and last name (required by Login V2 v4.22.0, no setting turns it off), then sends a verification code to Mailpit; sign-in continues only after the code is entered.
- The proxy allows 1 request per 10 seconds per client IP on every password step (`POST` to a Login V2 page with `password` in its path, and the Session API) and answers `429` beyond it; reset requests and set-password submissions count as password steps. Wait 10 seconds between password attempts. `/ui/login` (Login V1) answers `403`. Scenarios: [identity-provider.md](test-scenarios/e2e/server/identity-provider.md).
- Healthchecks run every 60 seconds, and every 5 seconds until a container is healthy ([ADR-0024](../architecture/decisions/0024-external-identity-provider.md): each Zitadel check starts the whole binary).

### Troubleshooting

- `required variable ZITADEL_MASTERKEY is missing a value`: run the `init` step.
- Never change `ZITADEL_MASTERKEY` while Zitadel's data exists: Zitadel cannot read its encrypted secrets with another key. The symptom is `zitadel-login` exiting with `Errors.Token.Invalid (AUTH-7fs1e)` in its logs, because the token files in the Docker volumes were encrypted with the old key. See [When .env is lost](#when-env-is-lost).
- Removing containers (in Docker Desktop or with `docker rm`) does not remove volumes: the database and the token files stay, and so do their old keys.
- `apply` fails with `docker exited with 1`: the stack is not running, or it was started from another directory with another project name.

### When .env is lost

Restore the old file if you have it. Otherwise the Zitadel data has to go, because no new masterkey fits it. This deletes the application database, the Zitadel users, and the token volumes. `docker compose` needs the three variables even for `down`, so give them dummy values for that one command (bash, then PowerShell):

```bash
ZITADEL_MASTERKEY=x ZITADEL_ADMIN_PASSWORD=x ZITADEL_LOGIN_COOKIE_SECRET=x docker compose -f deploy/compose/docker-compose.dev.yml --profile api down -v
```

```powershell
$env:ZITADEL_MASTERKEY = "x"; $env:ZITADEL_ADMIN_PASSWORD = "x"; $env:ZITADEL_LOGIN_COOKIE_SECRET = "x"
docker compose -f deploy/compose/docker-compose.dev.yml --profile api down -v
Remove-Item Env:ZITADEL_MASTERKEY, Env:ZITADEL_ADMIN_PASSWORD, Env:ZITADEL_LOGIN_COOKIE_SECRET
```

Then run `init`, start the stack, and run `apply` as in [Set up](#set-up). Deploying new code never needs this: `up -d --wait --build` keeps the volumes.

## Run the server e2e tests

The suite runs the [server scenarios](test-scenarios/e2e/README.md) against the built API image, PostgreSQL, Mailpit, and the real Zitadel. It needs the stack for itself, so the scenarios run only with the environment variable `E2E_RUN=true`:

- It writes test users and families into the dev database.
- The `SRV-PAIR-09` tests stop Zitadel and start it again, once per test. Nobody else can sign in meanwhile.
- One pairing waits for its real expiry, up to 10 minutes. The whole suite takes about 23 minutes.
- Run only one e2e suite on the stack at a time, also from other worktrees. The proxy limits password steps per address, and each run paces only its own.

Start the stack with the overlay [`docker-compose.e2e.yml`](../../deploy/compose/docker-compose.e2e.yml). It lets the API trust `X-Forwarded-For`, so each simulated PC has its own network address; without it the API limits the tests after 20 pairings. Run the block from `src/`:

```
dotnet run ../deploy/compose/scripts/zitadel-bootstrap.cs -- init
docker compose -f ../deploy/compose/docker-compose.dev.yml -f ../deploy/compose/docker-compose.e2e.yml up -d --wait --build
dotnet run ../deploy/compose/scripts/zitadel-bootstrap.cs -- apply
docker compose -f ../deploy/compose/docker-compose.dev.yml -f ../deploy/compose/docker-compose.e2e.yml --profile api up -d --wait --build
dotnet test --project tests/e2e/GameOver.Server.E2ETests/GameOver.Server.E2ETests.csproj -e E2E_RUN=true
```

`init` and `apply` keep what exists, so the order is the same for a new and an existing stack. Add `--filter "Name~SRV_DEV"` to run one area. `dotnet test --solution linux.slnf` runs only the helper tests of the project; `server.slnf` leaves the project out.

Scenario tests are inconclusive when `E2E_RUN` is not `true`, when required settings are missing, or when the provider, Mailpit, or the API is unreachable, and the message names the reason; helper tests still run. In GitHub Actions the same state fails them. The first run downloads Chromium if necessary. Password steps are paced to respect the proxy rate limit. Other setup failures fail the run.

A run that was killed during an outage test can leave Zitadel stopped. Start it again:

```
docker compose -f deploy/compose/docker-compose.dev.yml start zitadel
```

Environment variables override the `gameover-web-host` User Secrets written by the bootstrap:

| Setting | Default or source |
|---|---|
| `E2E__Api__BaseUrl` | `http://localhost:5081` |
| `E2E__IdentityProvider__Authority` | `http://localhost:8080` |
| `E2E__Mailpit__BaseUrl` | `http://localhost:8025` |
| `Oidc:ClientId` | `gameover-web-host` User Secrets |
| `Oidc:ClientSecret` | `gameover-web-host` User Secrets |
| `Oidc:Audience` | `gameover-web-host` User Secrets, the project ID |

Use `Oidc__ClientId`, `Oidc__ClientSecret`, and `Oidc__Audience` to override the corresponding secret keys through environment variables.

### Nightly run

The workflow [`e2e.yml`](../../.github/workflows/e2e.yml) builds the images from the commit under test and runs the suite every night at 02:17 UTC. It does not run on pull requests and is not a required check. Start it by hand in GitHub under Actions, `Server e2e`, `Run workflow`, or with `gh workflow run e2e.yml`. A failed test names its scenario ID; a failed run keeps the service logs for 7 days as the artifact `service-logs`.

GitHub sends the failure mail of a scheduled run to [whoever last changed its cron line](https://docs.github.com/en/actions/concepts/workflows-and-actions/notifications-for-workflow-runs), and [disables a schedule in a public repository after 60 days without activity](https://docs.github.com/en/actions/reference/workflows-and-actions/events-that-trigger-workflows#schedule); enable it again on the workflow's page.

## Local secrets

Settings that are secret go into .NET User Secrets, never into the repository or `launchSettings.json` ([ADR-0019](../architecture/decisions/0019-local-development-configuration.md)). Use the configuration key with `:` as the separator:

```
dotnet user-secrets set <Section>:<Key> <Value> --project server/host/GameOver.Host
dotnet user-secrets list --project server/host/GameOver.Host
```

The values are stored in plain text in `%APPDATA%\Microsoft\UserSecrets\gameover-host\secrets.json` (Windows) or `~/.microsoft/usersecrets/gameover-host/secrets.json` (Linux, macOS); you can also edit that file directly. The host reads it only when `ASPNETCORE_ENVIRONMENT` is `Development`, and an environment variable with the same key (`<Section>__<Key>`) overrides it. Integration tests run in the `Testing` environment and never read it.

## Add a migration

Each module keeps its migrations in `src/server/modules/<module>/GameOver.<Module>.Infrastructure/Data/Migrations`. After changing a module's entities or their configuration, with `Database__ConnectionString` set as above (no connection is made):

```
dotnet ef migrations add <Name> --project server/modules/<module>/GameOver.<Module>.Infrastructure --startup-project server/host/GameOver.Host --context <Module>DbContext --output-dir Data/Migrations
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

Console mode against the local API, Windows only, from an elevated terminal: the data root `%ProgramFiles%\GameOver\data\` is accessible only to SYSTEM and administrators, and the service creates it when it is missing ([ADR-0030](../architecture/decisions/0030-windows-client-local-storage.md)). In console mode the device credential is bound to the developer account, so the installed service cannot read a credential written in console mode and treats the device as not paired. Start the dev compose stack and the API first (profile `GameOver.Host`, `http://localhost:5080`), then run from `src/`:

```
dotnet run --project windows/GameOver.Windows.Service --launch-profile GameOver.Windows.Service
```

The launch profile (also used by Rider and Visual Studio) passes `--console --environment Development`, so the service reads `appsettings.Development.json`, which points `Server:BaseUrl` to `http://localhost:5080`. At startup the service calls `GET /health/live` once and logs one of:

```
GameOver server reachable: status 200 in 106.2821 ms.
GameOver server unreachable: ConnectionFailed, status (null).
```

An unreachable server never stops the service. The check runs once, so restart the service after starting the API.

`Server:BaseUrl` is required and has no default: without a value the service does not start in `Production`, and the error names the key. Outside `Development` it must be `https`. Override it in `%ProgramFiles%\GameOver\data\appsettings.machine.json` (`{ "Server": { "BaseUrl": "https://..." } }`) or with `--Server:BaseUrl=...`.

Arguments after `--` replace the `commandLineArgs` of the profile, so `dotnet run ... --launch-profile GameOver.Windows.Service -- --console` runs in `Production` and fails with the `Server:BaseUrl` message. Repeat all arguments you need (`--console --environment Development`).

`Sessions:RefreshInterval` sets how often the service reads the Windows sessions besides reading them on each session notification: 30 seconds as a service, 5 seconds in console mode, which gets no notifications. A configured value wins in both modes; it must be from `00:00:01` to `00:01:00`.

Console mode starts no agent: run `GameOver.Windows.Agent` from the IDE.

Logs go to the console and to `%ProgramFiles%\GameOver\data\logs\`. Environment variables are not read.

### Install as a service

Runs the service under the Service Control Manager the way it runs on a child's PC. Needs an elevated terminal (Run as administrator) and the .NET 11 runtime. Run from `src/`:

```
dotnet run ../deploy/windows/dev-install.cs -- install
dotnet run ../deploy/windows/dev-install.cs -- uninstall [--purge]
```

`install` builds both projects first (a compile error leaves the installed service running), creates or checks the data root `%ProgramFiles%\GameOver\data\` (a failure here leaves the installed service running too), disables an installed service so that no recovery restart happens during the publish, stops it if it runs, publishes the service to `%ProgramFiles%\GameOver\service\` and the agent to `%ProgramFiles%\GameOver\agent\`, registers the service `GameOver` as LocalSystem with automatic start, sets restart-on-failure recovery (restart after 5 s, 5 s, and 30 s, count reset after a day), and starts it. When the data root is a link, has another owner, or has changed permissions, `install` stops with the reason: check the folder and restore its permissions, or run `uninstall --purge` and install again. The service starts the agent in every signed-in session. Running `install` again updates the installation in place. If it fails after the service was disabled, the service stays disabled until an `install` succeeds.

`install` can print that the service is running although it fails right after: Windows shows it as running before it is ready, and restarts it after a failure. The reason is in the Application event log: `Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'GameOver.Windows.Service' } -MaxEvents 5 | ForEach-Object { $_.TimeCreated; $_.Properties.Value }` (`Message` can be empty).

`uninstall` stops and deletes the service, deletes the `service\` and `agent\` folders, and removes the Event Log source. It keeps `%ProgramFiles%\GameOver\data\` (logs, `appsettings.machine.json`, the local database `gameover.db`, `service.lock`, and the device credential) and prints that; `--purge` deletes the whole `%ProgramFiles%\GameOver\`. Without an installation, `uninstall` succeeds and says so.

Working with files in `%ProgramFiles%\GameOver\data\`:

- Read the logs from an elevated terminal, for example `Get-Content "$env:ProgramFiles\GameOver\data\logs\service-*.log" -Tail 50`. Do not open the folder in File Explorer: its Continue button [adds your account to the folder permissions permanently](https://learn.microsoft.com/en-us/troubleshoot/windows-server/windows-security/dont-have-permission-access-folder), and the service then refuses to start ("permissions changed").
- To undo that, run `icacls "$env:ProgramFiles\GameOver\data" /remove:g "<account>" /T` in an elevated terminal, then check with `icacls "$env:ProgramFiles\GameOver\data" /T` that only SYSTEM and Administrators are listed for the folder and everything in it. Keep `/T`: the button can change the files and subfolders too, and the service checks only the folder itself.
- Create `appsettings.machine.json` in the folder or copy it there, never move it: a file moved within the same volume keeps its old permissions instead of taking those of the folder.

The script is temporary: the MSI replaces it.

## Windows test VM

A Hyper-V VM for checks that need a real Windows with several accounts: the [Windows sessions checklist](test-scenarios/windows-sessions.md) and the [service host checklist](test-scenarios/windows-service-host.md). Agents drive it with PowerShell Direct and keyboard input, without a console window.

Requirements: Windows Pro or Enterprise with Hyper-V, about 70 GB free, and membership in Hyper-V Administrators (once, in an elevated terminal, then sign out and in):

```
Add-LocalGroupMember -SID S-1-5-32-578 -Member "$env:USERDOMAIN\$env:USERNAME"
```

### Set up

VM files live in one folder outside the repository, `$vm` in the commands below. Set it in each shell, for example `$vm = 'D:\HyperV\gameover-win11'`. Keep the disk and checkpoints on an SSD (`Move-VMStorage` moves an existing VM): on a hard disk the guest is so slow that sign-ins time out.

1. Download the 64-bit English (United States) Windows 11 Enterprise ISO (not LTSC) from the [Evaluation Center](https://www.microsoft.com/en-us/evalcenter/download-windows-11-enterprise). Mount it and check that `Get-AuthenticodeSignature <drive>:\setup.exe` is `Valid` and signed by Microsoft.
2. Write an `autounattend.xml` that partitions the disk (EFI, MSR, Windows), installs image index 1, hides the OOBE pages and the online account screens, and creates the local accounts `parent` (Administrators), `child-a` and `child-b` (Users). Generate random passwords, keep them only in `$vm\accounts.txt`, and put the answer file on a second ISO (IMAPI2 needs no extra tool and no elevation). Delete that ISO after the installation.
3. Create and start the VM, then press a key for "Press any key to boot from CD or DVD":

```
New-VM -Name gameover-win11 -Generation 2 -MemoryStartupBytes 6GB -Path "$vm\vm" -NewVHDPath "$vm\disk.vhdx" -NewVHDSizeBytes 64GB
Set-VM -Name gameover-win11 -ProcessorCount 4 -StaticMemory -AutomaticCheckpointsEnabled $false
Set-VMKeyProtector -VMName gameover-win11 -NewLocalKeyProtector
Enable-VMTPM -VMName gameover-win11
$dvd = Add-VMDvdDrive -VMName gameover-win11 -Path <windows.iso> -Passthru
Add-VMDvdDrive -VMName gameover-win11 -Path <answer.iso>
Set-VMFirmware -VMName gameover-win11 -EnableSecureBoot On -FirstBootDevice $dvd
Start-VM gameover-win11
```

4. In the guest, turn off automatic updates, connect the adapter to `Default Switch`, activate the evaluation (`slmgr /ato`; without it the licence counts as expired and Windows shuts down regularly), and disconnect the adapter.
5. Check with `Invoke-Command -VMName gameover-win11` that only `parent` and the disabled built-in account are in `Administrators`. Remove the DVD drives, shut the guest down, and take the checkpoint: `Checkpoint-VM -Name gameover-win11 -SnapshotName clean`.

### Use

- Start every run from the checkpoint: `Restore-VMSnapshot -VMName gameover-win11 -Name clean`.
- Keyboard input goes through [`Msvm_Keyboard`](https://learn.microsoft.com/en-us/windows/win32/hyperv_v2/msvm-keyboard) (`TypeText`, `TypeKey`, `PressKey`, `ReleaseKey`, `TypeCtrlAltDel`); commands inside a user's session run as scheduled tasks with an interactive principal.
- Console cases need a basic session: `Set-VMHost -EnableEnhancedSessionMode $false`. Enhanced session mode uses Remote Desktop Services, so it is meant only for the remote desktop cases. The setting applies to every VM on the PC; restore the previous value afterwards.
- The evaluation lasts 90 days from activation; then set the VM up again.
- Delete the VM: `Stop-VM gameover-win11 -TurnOff`, `Remove-VM gameover-win11`, then delete the `$vm` folder.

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

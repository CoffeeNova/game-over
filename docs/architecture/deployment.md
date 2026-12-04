# Deployment and Scaling

## 1. MVP topology

One Azure VM (Standard_B2pts_v2, ARM64, Ubuntu Server LTS) running Docker Compose:

| Container | Image | Exposed |
|---|---|---|
| `caddy` | Official Caddy image | 80, 443 (public) |
| `web` | Built in CI, `linux/arm64`: parent panel host (SPA files and backend for frontend, [ADR-0016](decisions/0016-web-panel-bff.md)) | Internal network only |
| `api` | Built in CI, `linux/arm64` | Internal network only |
| `postgres` | Official PostgreSQL image | Internal network only |
| `backup` | Small job image: `pg_dump`, encrypt, upload to Blob | None |

The VM uses an ARM64 CPU, so every image must be built or available for `linux/arm64`. CI builds multi-arch images (`linux/amd64` and `linux/arm64`) so the same images run on any cloud.

Persistent data: PostgreSQL data and Caddy certificates in named Docker volumes on the OS disk.

## 2. Provisioning

- Azure resources (resource group, VM, disk, public IP, network security group, storage account) are defined in Bicep under `/deploy/azure`.
- The VM is configured with cloud-init under `/deploy/cloud-init` (Docker, swap, unattended upgrades, firewall, non-root deploy user). Cloud-init is portable to other clouds.
- Application stack: `/deploy/compose/docker-compose.yml` and `/deploy/compose/Caddyfile`. Secrets come from an environment file on the VM, never from the repository.

## 3. CI/CD (GitHub Actions)

- On pull request (and on push to `main`, which keeps the build cache warm): workflow `.github/workflows/ci.yml`. Today it runs seven parallel jobs: unit and integration tests of `linux.slnf` on Ubuntu (integration tests use PostgreSQL via Testcontainers), unit and integration tests of the Windows-only test projects on Windows after building `windows.slnf`, a CSharpier formatting check (E01-F04-S03; code style and analyzer rules fail the build itself), a dependency license check of every NuGet package (E01-F04-S04, [ADR-0011](decisions/0011-license-agpl.md#license-check)), and the code inspection gate on the full `GameOver.slnx` on Ubuntu (E01-F04-S06, [ADR-0015](decisions/0015-code-inspection.md)).
- API contract: workflow `.github/workflows/api-contract.yml` (E01-F04-S07, [ADR-0017](decisions/0017-independent-web-panel.md)) on pull requests, label changes, and `main`. It builds the host, fails when the committed OpenAPI document `src/Server/Host/openapi/gameover-api-v1.json` is stale, and on pull requests fails on breaking changes against the base branch (oasdiff) unless the label `api-breaking-approved` is set.
- Images: workflow `.github/workflows/images.yml` (E01-F04-S05). On pull requests and on `main` it builds the API image from [`deploy/docker/api.Dockerfile`](../../deploy/docker/api.Dockerfile) for `linux/amd64` and `linux/arm64` (cross-compiled on the amd64 runner, no emulation) and scans both with Grype. Any critical finding fails the run, also when no fix exists; exceptions only with owner approval in `build/vulnerability-ignores.yaml`. The job summary lists all findings. On `main`, after a passing scan, a separate job with `packages: write` pushes `ghcr.io/<owner>/gameover-api` tagged with the full commit SHA and `main`. Grype's database updates on its own, so `main` can turn red without a code change (accepted by the owner); the fix is a base image digest bump or an approved ignore entry.
- On merge to main: build and push multi-arch images to GitHub Container Registry, deploy to the VM over SSH (`docker compose pull && docker compose up -d`), run database migrations as a one-shot container before the API starts, smoke test `/health`. The previous API keeps running while migrations apply; a failed migration stops the deploy. Rollback switches to the previous image tag without down migrations, which is safe because migrations are backward compatible ([ADR-0002](decisions/0002-postgresql.md)).
- Windows client: build, sign (see [cost-model.md](cost-model.md)), produce MSI, publish MSI and an update manifest that Caddy serves from `/downloads`.

## 4. Operations

- Health: `/health/live` and `/health/ready` endpoints; external free uptime monitor (to be selected).
- Logs: structured JSON to stdout, Docker log rotation, no personal data in logs.
- Backups: nightly encrypted `pg_dump` to Blob Storage, 14-day retention, monthly restore test documented in a runbook.
- Updates: OS security updates unattended; container base images refreshed weekly by CI.
- Runbooks in `/docs/operations/` (created in the platform epic): deploy, rollback, restore, rotate secrets, move to another cloud.

## 5. Moving to another cloud

1. Provision a Linux VM with cloud-init from `/deploy/cloud-init`.
2. Copy the environment file, restore the latest backup into the new PostgreSQL container.
3. Start the compose stack, switch DNS.

Blob Storage for backups is the only Azure-specific dependency; it is accessed through an S3-compatible or pluggable storage abstraction in the backup job.

## 6. Scaling stages

| Stage | Indicative trigger | Change | Code changes |
|---|---|---|---|
| 0 | MVP | One VM | None |
| 1 | Memory or CPU pressure on the VM | Larger VM (owner approval for budget) | None |
| 2 | Need for more than one API instance or higher availability | PostgreSQL on its own VM (container) or managed PostgreSQL (needs owner approval, not a container); API on Azure Container Apps or Kubernetes with 2+ replicas; Redis backplane for SignalR | Configuration only |
| 3 | Realtime traffic dominates | Realtime module as a separate container; message broker (for example RabbitMQ or Redis Streams) replaces in-memory integration events | New adapter for events; module code unchanged |

Invariants that keep these stages cheap: stateless API, environment-based configuration, idempotent background jobs with database-based locking, modules that never read each other's tables, migrations decoupled from API startup.

# Container images (E01-F04-S05)

## Intent

Every server-side component runs in a container ([AGENTS.md](../../../AGENTS.md), [deployment.md](../../architecture/deployment.md)). This story produces the API image that the deploy pipeline (E01-F06) and the memory spike (E01-F02-S01) run, proves it builds for both architectures of the target VMs, keeps images with critical vulnerabilities out of the registry, and moves the dev stack toward running everything in containers (owner: the API outside dev compose was a temporary decision).

## Goals

- A multi-stage `Dockerfile` builds the API image (`GameOver.Host`) for `linux/amd64` and `linux/arm64`, non-root, base images pinned by digest.
- A new workflow builds and scans the image on every pull request (no push) and on `main` (push to GitHub Container Registry after a passing scan) with tags: full commit SHA and `main`.
- Grype fails the workflow on any critical finding; the full report is in the job summary.
- Dev compose runs `migrate` from the image as a one-shot service on every `up`, and an `api` service from the image under the `api` profile.

## Non-goals

- A `healthcheck` command in the host (chiseled images have no shell or `curl`, so compose cannot health-check the API yet). Left to the deploy or observability stories.
- Weekly base image refresh ([deployment.md](../../architecture/deployment.md) section 4) and automated digest updates (Dependabot or Renovate): separate story.
- Images for the web panel and Caddy (E09, deploy stories).
- Image signing, SBOM attestation.

## Constraints

- [deploy.md](../../../.agents/rules/deploy.md): multi-arch, non-root, pinned base image digests, minimal runtime images; actions pinned by full commit SHA with a version comment; least-privilege `permissions`; every job and step has an explicit plain-words `name`; memory limits on every container; ports only on `127.0.0.1` in dev; no secrets in images, compose files, or the repository.
- [ADR-0011](../../architecture/decisions/0011-license-agpl.md): every tool and base image under an allowed license. Grype is Apache-2.0, `anchore/scan-action` MIT, the `docker/*` actions Apache-2.0 (GitHub API, 2026-12-03). .NET images: MIT (.NET runtime) on Ubuntu.
- Budget: GHCR is free for public packages and its container storage and bandwidth are currently free ([GitHub Packages billing](https://docs.github.com/en/billing/concepts/product-billing/github-packages)). Azure Container Registry Basic costs $0.1666/day, about $5/month, in West Europe ([Azure Retail Prices API](https://prices.azure.com/api/retail/prices), 2026-12-03); rejected, already listed in [cost-model.md](../../architecture/cost-model.md).
- `GameOver.Host` does not enable `InvariantGlobalization`, so the runtime needs ICU; family time zones need tzdata.
- The host reads configuration only from environment variables; `migrate` is the first argument (exit 0 success, non-zero failure, 2 unknown command).

## Approaches

1. **Multi-stage `Dockerfile` (chosen, owner decision).** Compose can `build:` from it, so dev runs the code of the current branch. The digest pin is one visible `FROM` line; `deploy.md` already covers `deploy/**`. About 30 lines to maintain.
2. **SDK container publishing** (`dotnet publish /t:PublishContainer`). No Dockerfile, multi-arch built in. Compose cannot build from it, so dev would run a publish command first or pull the `main` image from GHCR and run `main` code instead of the branch. Rejected.

Scanner: **Grype** through `anchore/scan-action` (owner decision) over Trivy, whose action tags and binary were compromised in March 2026 ([GHSA-69fq-xp46-6x23](https://github.com/aquasecurity/trivy/security/advisories/GHSA-69fq-xp46-6x23)).

Registry: **GHCR** (owner question answered by price, see Constraints).

## Design

### Dockerfile

- Path `deploy/docker/api.Dockerfile` (owner decision: all images in one place; later `panel.Dockerfile` and the backup job image go next to it). Build context the repository root (needs `global.json`, `nuget.config`, `Directory.Build.props`, `Directory.Packages.props`, and the referenced projects).
- Ignore file per image: `deploy/docker/api.Dockerfile.dockerignore`, which BuildKit uses instead of a root `.dockerignore` for this Dockerfile. It excludes `bin/`, `obj/`, `TestResults/`, `.git/`, and everything not needed by the host build (at least `tests/`, `src/Windows/`, `src/Web/`, `docs/`). Hypothesis to verify during the build: both `docker buildx build -f` and compose pick it up. If not, fall back to a root `.dockerignore` and record the finding.
- Build stage: `FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0@sha256:<index digest>`; restore, then `dotnet publish src/Server/Host/GameOver.Host -c Release -a $TARGETARCH --no-self-contained -o /app`. Cross-compiling for arm64 on the amd64 runner avoids QEMU emulation. The SDK image must satisfy `global.json` (`11.0.100`, `latestPatch`).
- Runtime stage: `FROM mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-extra@sha256:<index digest>` (Ubuntu 26.04 chiseled with ICU and tzdata, no shell, no package manager). `COPY --from=build /app .`, `USER $APP_UID` (the image's non-root `app` user, UID 1654), `ENTRYPOINT ["dotnet", "GameOver.Host.dll"]`. The API listens on 8080 (`ASPNETCORE_HTTP_PORTS` default of the image).
- Both pins are multi-arch index digests, with a comment naming the tag.

### Workflow `.github/workflows/images.yml`

- `name: Images`. Triggers: pull requests to `main`, pushes to `main`, manual runs. Concurrency like `ci.yml` (a new push to a pull request cancels its older run; `main` runs are never cancelled).
- Workflow `permissions: contents: read`. The job (or step set) that pushes gets `packages: write`, only for pushes to `main`.
- Flow: build both platforms, scan, then push only on `main` and only after the scan passed, so a vulnerable image never reaches the registry. Layer cache through the GitHub Actions cache backend of buildx.
- Image `ghcr.io/<owner, lowercased>/gameover-api`. Tags: full 40-character commit SHA and `main`.
- Scan: Grype through `anchore/scan-action` pinned by SHA, with an explicit Grype version. Fails on severity `critical`, including findings without a fix. Both platforms are scanned. A second, non-failing pass writes the full report (all severities) into `$GITHUB_STEP_SUMMARY`, also after a failed check (like `List licenses` in `ci.yml`).
- Exceptions: `build/vulnerability-ignores.yaml` in Grype's ignore-rule format, each entry with the vulnerability ID, the package, and a reason comment with a link to the advisory. Empty at the start. An entry is added only with the owner's explicit approval (owner decision); agents never add one on their own. The rule goes into [deploy.md](../../../.agents/rules/deploy.md).
- Drift accepted (owner decision): Grype's database updates on its own, so a run on `main` can turn red without a code change. The fix is a base image digest bump or an owner-approved ignore entry.
- Step names follow `deploy.md` (`Check out repository`, `Set up Docker Buildx`, `Build image`, `Scan image for critical vulnerabilities`, `List vulnerabilities`, `Log in to GitHub Container Registry`, `Push image`). `timeout-minutes: 15`.

### Dev compose (`deploy/compose/docker-compose.dev.yml`)

- `migrate`: `build:` with context `../..` and the Dockerfile above, `image: gameover-api:dev`, `command: ["migrate"]`, `Database__ConnectionString=Host=postgres;Port=5432;Username=postgres;Database=gameover`, `depends_on: postgres: condition: service_healthy`, `restart: "no"`, memory limit. Runs on every default `up`.
- `api`: `profiles: [api]`, same image, `depends_on: migrate: condition: service_completed_successfully`, same connection string, `ASPNETCORE_ENVIRONMENT=Development`, ports `127.0.0.1:5081:8080` (no clash with `dotnet run` on 5080), memory limit.
- No secrets: PostgreSQL keeps trust authentication.
- Trade-off accepted: the first `up` builds the image (about a minute); later builds use the Docker layer cache.

## Left to the builder

- Exact Dockerfile layering for restore caching (copying project files before sources), and the exact `.dockerignore` list.
- How to scan both platforms of a multi-platform build (for example build each platform into an OCI archive or load each into the local engine, then scan each), as long as both are scanned before any push.
- Whether build, scan, and push are one job or a build-and-scan job plus a push job; `packages: write` stays limited to the push on `main`.
- Memory limits of `migrate` and `api` (within the 1 GiB stack budget of [cost-model.md](../../architecture/cost-model.md) section 3).
- Whether `docker compose up -d --wait` treats the exited one-shot `migrate` as success. If it does not, adjust the documented command and record the finding.

## Verification

- Locally, first: `docker buildx build --platform linux/amd64,linux/arm64` succeeds; `docker inspect` of each platform image shows a non-root `User`; Grype (pinned version, run as a container) reports no critical finding. If it reports one, stop and ask the owner (ignore entry or another base image) before the workflow and compose work. The runtime image `aspnet:11.0-resolute-chiseled-extra` exists for amd64 and arm64 (MCR tag list, 2026-12-03).
- Dev compose: `up` runs `migrate` to exit 0; a second `up` runs it again with nothing pending; `--profile api up` answers 200 on `http://localhost:5081/health/ready`.
- `actionlint` on `images.yml` if available.
- On GitHub, pull request: first `Images` run green; a throwaway commit adding a package with a known critical vulnerability to the host (for example `System.Text.Encodings.Web` 4.7.1, CVE-2021-26701) fails at the scan step naming it; reverted before merge; final run green. The throwaway commit may also suppress NU1904 (NuGet audit, an error under `TreatWarningsAsErrors`) so the build reaches the scan (builder's call; not merged). If that still does not reach the scan, prove the failure by scanning a known-vulnerable public image instead. Run links go into the story notes.
- After merge on `main`: image pushed with SHA and `main` tags, both platforms in the manifest. Package visibility in GHCR checked (hypothesis to confirm: the first push may create the package as private; if so, the owner switches it to public once).

## Docs to update

- `E01-platform.md`: S05 status Done, notes (design link, decisions, verification runs). E01-F03-S01 note on API not in compose superseded.
- `docs/architecture/deployment.md` section 3: the `Images` workflow.
- `docs/operations/local-development.md`: compose `migrate` and the `api` profile; `dotnet run -- migrate` stays as the alternative.
- `docs/architecture/cost-model.md`: the GHCR line (free for public packages, link).
- `.agents/rules/deploy.md`: vulnerability ignore entries only with owner approval.
- ADR-0011: Grype, `anchore/scan-action`, `docker/*` actions, and the .NET base images in the verified list.

# Container images Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A multi-arch, non-root API image built from `deploy/docker/api.Dockerfile`, scanned by Grype on every pull request and on `main`, pushed to GHCR from `main` only after a passing scan, and run by dev compose as a one-shot `migrate` service plus an `api` service under the `api` profile.

**Architecture:** Multi-stage Dockerfile: the SDK stage runs on the build platform and cross-publishes for `$TARGETARCH`; the runtime stage is the chiseled ASP.NET image with only a `COPY`, so no QEMU is needed. A new workflow `.github/workflows/images.yml` builds each platform into the local engine, scans each with `anchore/scan-action`, and on `main` pushes the multi-platform image from the build cache. Compose builds the same Dockerfile.

**Tech Stack:** Docker BuildKit and Buildx, GitHub Actions, Grype v0.122.1 (Apache-2.0) through `anchore/scan-action` v7.4.3 (MIT), GHCR, Docker Compose.

**Spec:** `docs/superpowers/specs/2026-12-03-container-images-design.md`

## Global Constraints

- [deploy.md](../../../.agents/rules/deploy.md): multi-arch (`linux/amd64`, `linux/arm64`), non-root, base images pinned by digest, actions pinned by full commit SHA with a version comment, least-privilege `permissions`, every job and step has an explicit plain-words `name`, memory limit on every container, dev ports only on `127.0.0.1`, no secrets in images, compose files, or the repository.
- Base images (multi-arch index digests, MCR, 2026-12-03):
  - `mcr.microsoft.com/dotnet/sdk:11.0@sha256:df45bb838cf806ad4436aac1bf2246187824dd6b87c7c6d08b35238a33a57112`
  - `mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-extra@sha256:7155f29d8f7a7e45497d1b47ff8ea880919f1a8879d02368cd63bec71ef8d5f0`
- Actions (new): `docker/setup-buildx-action@f87e5991a6d7451dcb8d9637bfbc97413f497069 # v4.4.1`, `docker/login-action@8aa5831fb8d48d8f76594c7ddde61ae58019f550 # v4.8.0`, `docker/build-push-action@c3c9e263c25d99ce0380d002d59b67737d91b0dc # v7.4.0`, `anchore/scan-action@11983a512817154c80a9db660c1a184be7513ed6 # v7.4.3` (also its `download-grype` sub-action at the same SHA). Reuse `actions/checkout` from `ci.yml`.
- Grype version `v0.122.1`, set explicitly (`grype-version` input; local runs use the `anchore/grype:v0.122.1` image).
- Fail on severity `critical`, `only-fixed: false`. Ignore file `build/vulnerability-ignores.yaml`; entries only with the owner's explicit approval. If a scan finds a critical, stop and ask the owner.
- Image `ghcr.io/<repository owner, lowercased>/gameover-api`, tags: full 40-character `github.sha` and `main`. Push only on `push` to `main`, only after both platform scans passed.
- Dev image `gameover-api:dev`; `api` on `127.0.0.1:5081:8080`.
- YAML indent 2 spaces (`.editorconfig`). Markdown: no hard wraps, no em-dashes.
- No commits, pushes, or pull requests without the owner's explicit go (Task 5 asks first).

## Review Focus

- The runtime image must start, not only build: chiseled without ICU would crash on first culture use, so `migrate` against PostgreSQL and `/health/ready` are run from the image (Task 2 Steps 4 and 6).
- The arm64 image must carry arm64 metadata and be published with `-a $TARGETARCH`, not a copy of the amd64 output (Task 1 Steps 1 and 4).
- A vulnerable image must never reach GHCR: the push job `needs` the scan job and runs only on `main`, so a failed scan skips it (Task 3 Step 2, observed in Task 5 Step 3).
- The full report must still appear after a failed scan (`if: always()` on the listing steps), and the listing must never decide the job outcome (Task 3 Step 2, Task 5 Step 3).
- `docker compose up -d --wait` with a one-shot service: the default command in the docs must succeed on a fresh and on an already migrated database (Task 2 Steps 4 and 5).

---

### Task 1: Dockerfile and local image

**Files:**
- Create: `deploy/docker/api.Dockerfile`
- Create: `deploy/docker/api.Dockerfile.dockerignore`
- Create: `build/vulnerability-ignores.yaml`

**Interfaces:**
- Produces: a Dockerfile buildable with context `.` (repository root) and `-f deploy/docker/api.Dockerfile`; entrypoint `dotnet GameOver.Host.dll`, so `docker run <image> migrate` runs the migrate command. Ignore file read by Grype through `--config` / the action's `config` input.

- [ ] **Step 1: Write `deploy/docker/api.Dockerfile`.** Build stage `FROM --platform=$BUILDPLATFORM` the pinned SDK image; `ARG TARGETARCH`; copy `global.json`, `nuget.config`, `Directory.Build.props`, `Directory.Packages.props`, `src/Server/`, `src/Shared/`; `RUN --mount=type=cache,target=/root/.nuget/packages dotnet publish src/Server/Host/GameOver.Host/GameOver.Host.csproj -c Release -a $TARGETARCH --no-self-contained -p:UseAppHost=false -o /app`. Runtime stage `FROM` the pinned chiseled-extra image (no `--platform`), `WORKDIR /app`, `COPY --from=build /app .`, `USER $APP_UID`, `ENTRYPOINT ["dotnet", "GameOver.Host.dll"]`. A comment above each `FROM` names the tag behind the digest; a header comment points to the spec. No `RUN` in the runtime stage. If `-a amd64` is rejected by the SDK, map `amd64` to `x64` in the `RUN` line and note it.

- [ ] **Step 2: Write `deploy/docker/api.Dockerfile.dockerignore`.** Exclude `**/bin/`, `**/obj/`, `**/TestResults/`, `.git/`, `.github/`, `tests/`, `src/Windows/`, `src/Web/`, `docs/`, `deploy/`, `spikes/`. Write `build/vulnerability-ignores.yaml` with a header comment (Grype ignore rules; entries only with owner approval, each with vulnerability ID, package, reason, advisory link) and `ignore: []`.

- [ ] **Step 3: Build both platforms locally.**
  Run: `docker buildx build --platform linux/amd64 -f deploy/docker/api.Dockerfile -t gameover-api:amd64 --load .` and the same with `linux/arm64` and tag `gameover-api:arm64`.
  Expected: both succeed. The build log's context transfer is small (a few MB, not hundreds), which shows the per-Dockerfile ignore file is used. If it is not used, move the list to a root `.dockerignore`, delete the per-Dockerfile file, and note it for the story.

- [ ] **Step 4: Check user and architecture.**
  Run: `docker image inspect gameover-api:amd64 gameover-api:arm64 --format "{{.Architecture}} {{.Config.User}}"`
  Expected: `amd64 1654` and `arm64 1654` (non-root `app`).
  Run: `docker run --rm --entrypoint dotnet gameover-api:amd64 --list-runtimes`
  Expected: lists `Microsoft.AspNetCore.App 11.0.x`.

- [ ] **Step 5: Scan locally (stop point).**
  Run, for each tag: `docker run --rm -v /var/run/docker.sock:/var/run/docker.sock -v /mnt/c/Repository/game-over/build:/cfg:ro anchore/grype:v0.122.1 gameover-api:amd64 --config /cfg/vulnerability-ignores.yaml --fail-on critical` (the socket and `/mnt/c` paths are on the WSL2 engine host; on Docker Desktop use the Windows path form).
  Expected: exit 0, no `Critical` rows. On any critical: stop, report the findings to the owner, wait for the decision (ignore entry or another base image) before Task 2.

### Task 2: Dev compose services and local development docs

**Files:**
- Modify: `deploy/compose/docker-compose.dev.yml`
- Modify: `docs/operations/local-development.md`

**Interfaces:**
- Consumes: Task 1 Dockerfile (`context: ../..`, `dockerfile: deploy/docker/api.Dockerfile`, relative to the compose file directory).

- [ ] **Step 1: Add `migrate`.** `build` (context and dockerfile above), `image: gameover-api:dev`, `command: ["migrate"]`, `environment: Database__ConnectionString: "Host=postgres;Port=5432;Username=postgres;Database=gameover"`, `depends_on: postgres: condition: service_healthy`, `restart: "no"`, memory limit `256m`. Update the header comment: the stack now includes the API image.

- [ ] **Step 2: Add `api`.** `profiles: [api]`, same `build` and `image`, `depends_on: migrate: condition: service_completed_successfully`, environment: same connection string plus `ASPNETCORE_ENVIRONMENT: Development`, `ports: ["127.0.0.1:5081:8080"]`, memory limit `256m`. Share the `build`/`image`/connection string through a YAML extension field (`x-api-image: &api-image`) instead of repeating them.

- [ ] **Step 3: Validate the file.**
  Run: `docker compose -f deploy/compose/docker-compose.dev.yml config --quiet` and the same with `--profile api`.
  Expected: exit 0, no output.

- [ ] **Step 4: Fresh database.**
  Run: `docker compose -f deploy/compose/docker-compose.dev.yml down -v`, then `docker compose -f deploy/compose/docker-compose.dev.yml up -d --wait --build`, then `docker compose -f deploy/compose/docker-compose.dev.yml ps -a migrate --format "{{.State}} {{.ExitCode}}"`.
  Expected: `up` exits 0; `migrate` shows `exited 0`; `docker compose ... logs migrate` shows the migrations applied. If `--wait` fails because of the exited one-shot, find the working command (for example `up -d --wait postgres mailpit` followed by `up migrate`, or `--wait` dropped), use it in the docs, and record the finding for the story notes.

- [ ] **Step 5: Second run is a no-op.**
  Run the same `up` command again.
  Expected: exit 0, `migrate` exits 0 again, its log shows nothing pending.

- [ ] **Step 6: API profile.**
  Run: `docker compose -f deploy/compose/docker-compose.dev.yml --profile api up -d --build`, then `curl -s -o NUL -w "%{http_code}" http://localhost:5081/health/ready` (PowerShell: `curl.exe`).
  Expected: `200`. Then `docker compose ... --profile api down`.

- [ ] **Step 7: Update `docs/operations/local-development.md`.** Dev environment section: the table gets `migrate` (one-shot, applies migrations on every `up`) and `api` (`--profile api`, `http://localhost:5081`, image of the current branch, for checking the image; `dotnet run` stays the way to debug). Commands include `--build` where the image must be rebuilt after code changes. "Apply migrations" section: compose runs them on `up`; `dotnet run -- migrate` stays as the alternative. Remove the sentence that the API runs only on the host.

### Task 3: Images workflow

**Files:**
- Create: `.github/workflows/images.yml`
- Modify: `.agents/rules/deploy.md`

**Interfaces:**
- Consumes: Task 1 Dockerfile and `build/vulnerability-ignores.yaml`.

- [ ] **Step 1: Workflow header.** `name: Images`; `on`: `pull_request` to `main`, `push` to `main`, `workflow_dispatch`; workflow `permissions: contents: read`; `concurrency` like `ci.yml` with group prefix `images-`; two jobs, both `runs-on: ubuntu-latest`, `timeout-minutes: 15`:
  - `scan:` with `name: Build and scan API image`, workflow permissions only.
  - `push:` with `name: Push API image`, `needs: scan`, `if: github.event_name == 'push' && github.ref == 'refs/heads/main'`, job `permissions: contents: read, packages: write` (write access exists only in this job and only on `main`).

- [ ] **Step 2: Steps, in order.** Job `scan`:
  1. `Check out repository`.
  2. `Set up Docker Buildx`.
  3. `Build amd64 image` and `Build arm64 image`: `docker/build-push-action`, `context: .`, `file: deploy/docker/api.Dockerfile`, one `platforms` value each, `load: true`, `tags: gameover-api:amd64` / `:arm64`, `cache-from: type=gha` and `cache-to: type=gha,mode=max`.
  4. `Scan amd64 image for critical vulnerabilities` and `Scan arm64 image for critical vulnerabilities`: `anchore/scan-action`, `image`, `fail-build: true`, `severity-cutoff: critical`, `only-fixed: false`, `grype-version: v0.122.1`, `config: build/vulnerability-ignores.yaml`, `output-format: table`. The arm64 scan has `if: always()` and the same `steps.<build>.outcome == 'success'` guard, so both platforms are reported even when the first scan fails.
  5. `Install Grype for the report` (`anchore/scan-action/download-grype`, same SHA, `grype-version: v0.122.1`, `if: always()`) and `List vulnerabilities` (`if: always()` and both builds succeeded): runs Grype on both images with `--config build/vulnerability-ignores.yaml -o table`, appends `## Vulnerabilities (amd64)` / `(arm64)` sections to `$GITHUB_STEP_SUMMARY`, and ends with `|| true` so it never decides the outcome.

  Job `push`: `Check out repository`, `Set image name` (writes `IMAGE=ghcr.io/${GITHUB_REPOSITORY_OWNER,,}/gameover-api` to `$GITHUB_ENV`), `Set up Docker Buildx`, `Log in to GitHub Container Registry` (`docker/login-action`, `registry: ghcr.io`, `username: ${{ github.actor }}`, `password: ${{ secrets.GITHUB_TOKEN }}`), `Push image` (`docker/build-push-action`, same context and file, `platforms: linux/amd64,linux/arm64`, `push: true`, tags `${{ env.IMAGE }}:${{ github.sha }}` and `${{ env.IMAGE }}:main`, `cache-from: type=gha`). The build is served from the cache the scan job wrote, so it produces the scanned layers.

- [ ] **Step 3: Lint.**
  Run: `actionlint .github/workflows/images.yml` if available (`docker run --rm -v /mnt/c/Repository/game-over:/repo -w /repo rhysd/actionlint:latest` otherwise).
  Expected: no findings. If neither works, say so in the report.

- [ ] **Step 4: Rule in `.agents/rules/deploy.md`.** One bullet: images are scanned by Grype in `.github/workflows/images.yml` and fail on critical findings; an entry in `build/vulnerability-ignores.yaml` needs the owner's explicit approval, never added by an agent on its own, each entry with ID, package, reason, and advisory link.

### Task 4: Documentation

**Files:**
- Modify: `docs/architecture/deployment.md` (section 3)
- Modify: `docs/architecture/cost-model.md` (GHCR row)
- Modify: `docs/architecture/decisions/0011-license-agpl.md` (verified list)
- Modify: `docs/backlog/epics/E01-platform.md` (S05; S01 note)

- [ ] **Step 1: `deployment.md` section 3.** Replace "the image vulnerability scan comes with the images (E01-F04-S05)" with the `Images` workflow: on pull requests build both platforms and scan with Grype (fail on critical, owner-approved ignores in `build/vulnerability-ignores.yaml`); on `main` the same, then push to `ghcr.io/<owner>/gameover-api` with SHA and `main` tags. Dockerfile at `deploy/docker/api.Dockerfile`.
- [ ] **Step 2: `cost-model.md`.** GHCR row: `$0`, public packages free and container storage and bandwidth currently free ([GitHub Packages billing](https://docs.github.com/en/billing/concepts/product-billing/github-packages), retrieved 2026-12-03); drop "free limits for private images not verified".
- [ ] **Step 3: ADR-0011.** One line in the verified list: Container images (E01-F04-S05, verified 2026-12-03 from GitHub license metadata): Grype (Apache-2.0), `anchore/scan-action` (MIT), `docker/setup-buildx-action`, `docker/build-push-action`, `docker/login-action` (Apache-2.0); .NET base images `dotnet/sdk` and `dotnet/aspnet` (.NET MIT, on Ubuntu).
- [ ] **Step 4: `E01-platform.md`.** S05: amend acceptance criteria (build and scan also on pull requests; push only on `main` after the scan; `api` service under the `api` profile), status stays Todo until Task 5; notes with the design link and owner decisions (Dockerfile over SDK container publishing, Grype over Trivy with the GHSA link, GHCR over ACR by price, scans on pull requests, ignores only with owner approval, drift on `main` accepted, Dockerfile in `deploy/docker/`, `-extra` image for ICU and tzdata) and the local verification findings (ignore file behavior, `--wait` behavior, `-a amd64`). S01 note line 128: add that the API image joined dev compose in E01-F04-S05 (owner: the earlier exclusion was temporary).

### Task 5: Verification on GitHub (owner go required)

- [ ] **Step 1: Ask the owner** for permission to commit, push the branch `feature/e01-f04-s05-container-images`, and open a pull request. Do nothing in this task without it.
- [ ] **Step 2: First run.** Expected: `Images` green, both scans pass, `Push API image` skipped, summary lists vulnerabilities for both platforms; `CI` green.
- [ ] **Step 3: Planted critical.** Throwaway commit: add `System.Text.Encodings.Web` 4.7.1 (CVE-2021-26701) to `GameOver.Host` (central version in `Directory.Packages.props`), with `<NoWarn>$(NoWarn);NU1904</NoWarn>` in the host project if restore fails on the audit. Expected: `Images` fails at `Scan amd64 image for critical vulnerabilities` naming the package; the arm64 scan and `List vulnerabilities` still run; `Push API image` skipped. If the build never reaches the scan, plant by scanning a known-vulnerable public image in a throwaway step instead. Revert; the next run is green. (`Licenses` may also fail on the plant; that is fine for a throwaway commit.)
- [ ] **Step 4: Story notes and status.** Add run links to S05 notes, set S05 status Done. After the owner merges: check that `main` pushed both tags with both platforms (`docker buildx imagetools inspect ghcr.io/<owner>/gameover-api:main`) and the package visibility; report a private package to the owner (one-time switch to public).

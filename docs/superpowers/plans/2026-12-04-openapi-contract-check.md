# OpenAPI Contract Check Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `GameOver.Host` generates a committed OpenAPI document for `/api/v1` at build time, and a CI workflow fails on a stale document or on a breaking change against the PR's base branch unless the PR has the `api-breaking-approved` label.

**Architecture:** `Microsoft.AspNetCore.OpenApi` describes the endpoints, filtered to `/api/v1`; `Microsoft.Extensions.ApiDescription.Server` writes `src/Server/Host/openapi/gameover-api-v1.json` on every host build. The new workflow `.github/workflows/api-contract.yml` rebuilds the host, checks `git diff`, and runs a pinned oasdiff binary against the document from the base branch. The document is never served at runtime.

**Tech Stack:** .NET 11, `Microsoft.AspNetCore.OpenApi`, `Microsoft.Extensions.ApiDescription.Server`, oasdiff (Apache-2.0), GitHub Actions.

**Spec:** [docs/superpowers/specs/2026-12-04-openapi-contract-check-design.md](../specs/2026-12-04-openapi-contract-check-design.md)

## Global Constraints

- Read `AGENTS.md`, `.agents/rules/backend.md`, `csharp.md`, `csharp-style.md`, `deploy.md`, and `.editorconfig` before editing. JSON and YAML indent 2, C# 4; CSharpier formats C#.
- Document path: `src/Server/Host/openapi/gameover-api-v1.json`; document name `v1`; `info.title` "Game Over API"; `info.version` `v1`.
- Only routes under `/api/v1` appear in the document. Never call `MapOpenApi`; the document is not served in any environment.
- Label name: `api-breaking-approved`. Workflow name `API contract`, job name `API contract`.
- oasdiff: latest release at implementation time, `linux_amd64` binary, verified by SHA-256 from the release's checksums file; license Apache-2.0 confirmed from the repository's `LICENSE` at that tag.
- New NuGet packages must be MIT or otherwise on `build/license-allowlist.json`; versions go into `Directory.Packages.props`.
- Actions pinned by full commit SHA with a version comment, `permissions: contents: read`, every job and step named.
- No production check is weakened to make generation work (`DatabaseOptions` validation stays).
- Do not commit, push, create branches on the remote, create labels, or open PRs without the owner's explicit go.
- No em-dashes; no hard-wrapped Markdown paragraphs.

## Review Focus

- A PR whose base branch has no document yet (this story's own PR): breaking step must pass and say so in the summary, not crash on `git show`. Covered in Task 3, step 3.
- An author who builds only `server.slnf` or runs `dotnet test` without building the host: the file is still regenerated because the host is part of both; the freshness failure message must tell them the exact command. Covered in Task 3, step 3 (planted stale file).
- A new untracked document (for example `gameover-api-v2.json` not committed): `git diff` alone misses untracked files; the freshness step also checks `git status --porcelain`. Covered in Task 3, step 3.
- `Program.cs` guard: the generator's invocation must not be rejected as an unknown command, and `GameOver.Host foo` must still exit 2. Covered in Task 2 tests if Task 1 shows the guard needs a change.
- Docker image build for arm64: generation must not break `dotnet publish -a arm64` on an amd64 builder. Covered in Task 2, step 7.

---

### Task 1: Spike (throwaway)

Answers the spike items of the spec on a scratch copy; nothing from it is kept except the findings.

**Files:**
- Modify (scratch only, reverted): `src/Server/Host/GameOver.Host/*`, `Directory.Packages.props`
- Modify (kept): spec, new section `## Spike (2026-12-04)` with the findings

**Interfaces:**
- Produces for Task 2: the exact MSBuild properties or `OpenApiGenerateDocumentsOptions` that set output directory and file name; whether generation needs a generator-only connection string and how it is passed; whether the `Program.cs` guard needs a change; whether the Dockerfile needs `-p:OpenApiGenerateDocuments=false`; the API to resolve a document in tests (expected: keyed `IOpenApiDocumentProvider` or equivalent in .NET 11); the oasdiff version, download URL, and SHA-256; whether OpenAPI 3.1 works with oasdiff.

- [ ] **Step 1:** Add both packages (latest 11.0.x, check license in the `.nuspec`), `AddOpenApi("v1")` with a `ShouldInclude` filter on `RelativePath` starting with `api/v1/`, two dummy endpoints (`/api/v1/spike` with a request and response DTO, `/spike-outside`). Build `server.slnf` with no `Database__ConnectionString` set.
- [ ] **Step 2:** Record: does the build produce a document; file name and location; error text if it fails; whether only `/api/v1/spike` appears; the OpenAPI version emitted. Fix with a generator-only option if needed (spec spike items 1, 2, 4).
- [ ] **Step 3:** Measure an incremental `dotnet build server.slnf` (touch one host file) before and after adding generation, three runs each. Threshold: about 10 s added (spike item 6).
- [ ] **Step 4:** Run `docker buildx build --platform linux/arm64 -f deploy/docker/api.Dockerfile .` and note whether generation breaks it (spike item 3).
- [ ] **Step 5:** Download oasdiff, verify checksum, and run `oasdiff breaking base.json rev.json --fail-on ERR` for: removed response field, changed field type, new required request field, removed endpoint (each must exit non-zero, `ERR`); new optional response field (exit 0). Run `oasdiff changelog` once and keep a sample of its Markdown output (spike item 5).
- [ ] **Step 6:** If any stop condition of the spec applies (generation needs more than generator-only configuration, or build time above the threshold), stop and report to the owner. Otherwise write the findings into the spec, revert all scratch changes (`git restore`, delete dummy files), and confirm `git status` shows only the spec change.

### Task 2: Generate the document in the host

**Files:**
- Modify: `Directory.Packages.props` (two `PackageVersion` entries)
- Modify: `src/Server/Host/GameOver.Host/GameOver.Host.csproj` (package references, generation properties from Task 1)
- Create: `src/Server/Host/GameOver.Host/OpenApi/OpenApiBootstrap.cs`
- Modify: `src/Server/Host/GameOver.Host/Bootstrap/HostBootstrap.cs` (call the new registration)
- Modify (only if Task 1 says so): `src/Server/Host/GameOver.Host/Program.cs`, `deploy/docker/api.Dockerfile`
- Create (generated): `src/Server/Host/openapi/gameover-api-v1.json`
- Test: `tests/Server/Host/GameOver.Host.IntegrationTests/OpenApiTests.cs`

**Interfaces:**
- Consumes: Task 1 findings.
- Produces: `internal static class OpenApiBootstrap` with `extension(IServiceCollection services) { public IServiceCollection AddGameOverOpenApi() }`; constants `DocumentName = "v1"`, `RoutePrefix = "api/v1/"`. The committed file at the path in Global Constraints, used by Task 3.

- [ ] **Step 1: Write failing tests** in `OpenApiTests.cs` (NUnit, Shouldly, `GameOverFactory` with `PostgresFixture.ConnectionString`):
  - `OpenApiDocument_IsNotServed_AtRuntime`: GET `/openapi/v1.json` returns `404`.
  - `OpenApiDocument_ContainsOnlyApiV1Routes`: the test adds, via `ConfigureTestServices`, an `IStartupFilter` that maps `GET /api/v1/test-included` and `GET /test-excluded`; it resolves the `v1` document through the API found in Task 1 and asserts `Paths` contains `/api/v1/test-included` and does not contain `/test-excluded`.
  - `OpenApiDocument_HasTitleAndVersion`: `Info.Title` is `"Game Over API"`, `Info.Version` is `"v1"`.
  - Only if `Program.cs` changes: `Program_ExitsWithTwo_WhenCommandIsUnknown` (process run of the built host with `foo`, exit code 2) and a test that the generator's invocation is accepted.
- [ ] **Step 2:** Run `dotnet test --project tests/Server/Host/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~OpenApiTests"` (Docker running). Expected: FAIL (document service not registered).
- [ ] **Step 3:** Add the packages and generation properties; implement `AddGameOverOpenApi()` with `AddOpenApi(DocumentName, ...)`: `ShouldInclude` keeps descriptions whose `RelativePath` starts with `RoutePrefix` (ordinal), a document transformer sets title and version. Call it from `AddGameOverHost`. Apply the `Program.cs` and Dockerfile changes only if Task 1 requires them.
- [ ] **Step 4:** Run the tests from step 2. Expected: PASS.
- [ ] **Step 5:** `dotnet build server.slnf`; confirm `src/Server/Host/openapi/gameover-api-v1.json` exists, has `"title": "Game Over API"`, and empty `paths`. Building again leaves `git status` unchanged for the file (deterministic output).
- [ ] **Step 6:** Run `dotnet test --solution server.slnf`, `dotnet test --project tests/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`, `dotnet csharpier format` on changed files, and the inspection gate `dotnet test --project tests/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: all green, no warnings.
- [ ] **Step 7:** `docker buildx build --platform linux/amd64,linux/arm64 -f deploy/docker/api.Dockerfile .` succeeds.
- [ ] **Step 8:** `dotnet tool restore && dotnet restore GameOver.slnx && dotnet nuget-license -i GameOver.slnx -t -a build/license-allowlist.json -override build/license-overrides.json -o Markdown -err` passes with the new packages.

### Task 3: API contract workflow

**Files:**
- Create: `.github/workflows/api-contract.yml`

**Interfaces:**
- Consumes: the document path and the build behavior from Task 2; oasdiff version, URL, and SHA-256 from Task 1.
- Produces: workflow `API contract`, job `API contract`, steps named as below; the label `api-breaking-approved` read from `github.event.pull_request.labels`.

- [ ] **Step 1: Write the workflow.** Triggers: `pull_request` without a branch filter (so PRs into throwaway branches run too) with `types: [opened, synchronize, reopened, labeled, unlabeled]`; `push` to `main`; `workflow_dispatch`. `permissions: contents: read`, `concurrency` like `ci.yml`, `timeout-minutes: 15`, same pinned checkout, setup-dotnet, and NuGet cache actions and key as `ci.yml`. Checkout with `fetch-depth: 0` (or a targeted fetch of the base ref). Steps:
  1. `Check out repository`, `Set up .NET SDK`, `Cache NuGet packages`.
  2. `Build API host`: `dotnet build src/Server/Host/GameOver.Host/GameOver.Host.csproj`.
  3. `Check OpenAPI document is up to date`: fail if `git status --porcelain -- src/Server/Host/openapi/` is non-empty; print `git diff` and the message "Build the host (dotnet build server.slnf) and commit src/Server/Host/openapi/."
  4. `Install oasdiff` (PR only): download the pinned tarball, `sha256sum -c`, put the binary on `PATH`.
  5. `Check breaking changes` (PR only): `git show "origin/$BASE_REF:src/Server/Host/openapi/gameover-api-v1.json"` into a temp file; if missing, write "No OpenAPI document on the base branch; nothing to compare." to `$GITHUB_STEP_SUMMARY` and exit 0. Otherwise run `oasdiff breaking base rev --fail-on ERR` with output appended to the summary; if it fails and the PR has the label, write "Breaking changes approved with label api-breaking-approved." and exit 0. Pass `base_ref` and the label check through `env`, never by expanding `${{ }}` inside the script.
  6. `List contract changes` (PR only, `if: always()` after a successful build, `continue-on-error: true`): `oasdiff changelog base rev --format markdown` into the summary.
- [ ] **Step 2:** Run `actionlint` on the file (via `docker run rhysd/actionlint` if not installed). Expected: no findings.
- [ ] **Step 3:** Run the step scripts locally in Git Bash with planted inputs, setting `BASE_REF`, the label variable, and `GITHUB_STEP_SUMMARY` to a temp file: missing base document (exit 0, message), removed field without label (non-zero), the same with label (0, message), additive change (0), edited `gameover-api-v1.json` after a build (freshness step non-zero, shows the diff), new untracked file in `openapi/` (non-zero).
- [ ] **Step 4:** Confirm the Review Focus cases above are among the step 3 runs.

### Task 4: Documentation

**Files:**
- Modify: `docs/architecture/decisions/0017-independent-web-panel.md`
- Modify: `docs/architecture/decisions/0011-license-agpl.md`
- Modify: `.agents/rules/backend.md`
- Modify: `docs/operations/local-development.md`
- Modify: `docs/architecture/deployment.md` (line 27 area)

- [ ] **Step 1:** ADR-0017 Decision: document covers only `/api/v1`, path `src/Server/Host/openapi/gameover-api-v1.json`, not served at runtime, compared against the PR's base branch with oasdiff, exception only through the `api-breaking-approved` label (only triage or write access can set it); SignalR hubs are not covered by the document. Consequences: workflow `api-contract.yml`.
- [ ] **Step 2:** ADR-0011 License check section: oasdiff (Apache-2.0) is a CI tool fetched as a pinned binary, outside NuGet, checked by hand.
- [ ] **Step 3:** `backend.md`, one bullet: an endpoint change commits the regenerated `src/Server/Host/openapi/gameover-api-v1.json`; within `/api/v1` only additive changes ([ADR-0017](../../docs/architecture/decisions/0017-independent-web-panel.md)); never call `MapOpenApi`.
- [ ] **Step 4:** `local-development.md`: new section `## Update the OpenAPI document` (regenerated by any host build; commit it) and how to run oasdiff locally against `main` (`git show origin/main:<path> > /tmp/base.json`, `oasdiff breaking /tmp/base.json <path> --fail-on ERR`).
- [ ] **Step 5:** `deployment.md`: add the `API contract` workflow next to `ci.yml` and `images.yml`.
- [ ] **Step 6:** Check all touched Markdown for em-dashes (character U+2014, for example `grep -nP '\x{2014}'`) and hard wraps. Expected: none.

### Task 5: Verification on GitHub and story closure (needs the owner's go)

**Files:**
- Modify: `docs/backlog/epics/E01-platform.md` (S07 status and notes)
- Modify: spec, if results differ from the design

- [ ] **Step 1:** With the owner's go: push the story branch, open the PR. Expected: `API contract` green, summary says no base document. Other workflows green.
- [ ] **Step 2:** Create the label `api-breaking-approved` (owner's go, `gh label create`).
- [ ] **Step 3:** Throwaway branch A from the story branch: dummy endpoint `GET /api/v1/contract-probe` returning a record with two fields, plus the regenerated document. Push A (no PR).
- [ ] **Step 4:** Throwaway PR B into A removing one response field: `API contract` fails naming the removed property. Add the label: rerun green with the change in the summary. Remove the label: fails again.
- [ ] **Step 5:** Throwaway PR C into A adding an optional response field: green. Push a commit to C that edits the document by hand: freshness step fails showing the diff.
- [ ] **Step 6:** Close B and C, delete branches A, B, C (owner's go).
- [ ] **Step 7:** Update `E01-platform.md`: S07 `Status: Done`; notes with design link, spike results, workflow summary, owner decisions (label, `/api/v1` only, not served at runtime, file name), SignalR not covered, run links from steps 1, 4, 5, and the owner action: add `API contract` to the required checks of `Protect main`.

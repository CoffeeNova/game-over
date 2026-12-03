# Pull Request Build Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A GitHub Actions workflow `CI` that builds and tests every pull request to `main` on Linux and Windows and fails on any warning or failing test.

**Architecture:** One workflow file with two parallel jobs. `linux` builds and tests `linux.slnf`, integration tests included. `windows` builds `windows.slnf` and runs only the test projects that cannot run on Linux.

**Tech Stack:** GitHub Actions, .NET SDK from `global.json`, Microsoft.Testing.Platform `dotnet test`, Testcontainers on the Ubuntu runner's Docker.

**Spec:** `docs/superpowers/specs/2026-12-03-pull-request-build-design.md`

## Global Constraints

- Workflow file `.github/workflows/ci.yml`, `name: CI`.
- Triggers: `pull_request` to `main`, `workflow_dispatch`.
- `permissions: contents: read`; `concurrency: group: ci-${{ github.event.pull_request.number || github.ref }}`, `cancel-in-progress: true`.
- Actions pinned by full commit SHA with a version comment:
  - `actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1`
  - `actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73 # v6.1.0` with `global-json-file: global.json`
  - `actions/cache@55cc8345863c7cc4c66a329aec7e433d2d1c52a9 # v6.1.0`
- NuGet cache: path `~/.nuget/packages`, key `nuget-${{ runner.os }}-${{ hashFiles('global.json', 'Directory.Packages.props', '**/Directory.Build.props', '**/*.csproj') }}`, restore key `nuget-${{ runner.os }}-`.
- YAML indentation 2 spaces (`.editorconfig`). No em-dashes. No hard-wrapped Markdown paragraphs.
- Commits signed off (`git commit -s`, CONTRIBUTING.md DCO), Conventional Commits subject.

## Review Focus

- A failing test must fail its job (exit code from `dotnet test` with MTP is non-zero). Proven by a planted failing test in Task 2.
- A compiler warning must fail the job (`TreatWarningsAsErrors`). Proven by a planted warning in Task 2.
- Integration tests must actually run on Linux, not be skipped: the job log lists `GameOver.Host.IntegrationTests` and `GameOver.BuildingBlocks.IntegrationTests` with passed tests, not zero.
- Windows test projects that have no tests yet must not fail the job (exit code 8 is ignored by `tests/Directory.Build.props`); the `--project` path form must also pick that up.
- `--no-build` test runs must use the same configuration as the build step (both default Debug); a mismatch shows as "project not built" errors.

---

### Task 1: Workflow file and pinning rule

**Files:**
- Create: `.github/workflows/ci.yml`
- Modify: `.agents/rules/deploy.md` (frontmatter `paths`, one new bullet)

- [ ] **Step 1: Write `.github/workflows/ci.yml`**

Two jobs, both: checkout, setup-dotnet, cache (values from Global Constraints).
- `linux` (`runs-on: ubuntu-latest`, display name `Linux`): `dotnet build linux.slnf`, then `dotnet test --solution linux.slnf --no-build`.
- `windows` (`runs-on: windows-latest`, display name `Windows`): `dotnet build windows.slnf`, then `dotnet test --project tests/Windows/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj --no-build` and `dotnet test --project tests/Windows/GameOver.Windows.Agent.UnitTests/GameOver.Windows.Agent.UnitTests.csproj --no-build` as separate steps. A comment states that the other `windows.slnf` tests run in the Linux job.
- Set `DOTNET_NOLOGO: true` and `DOTNET_CLI_TELEMETRY_OPTOUT: true` at workflow level.

- [ ] **Step 2: Update `.agents/rules/deploy.md`**

`paths: "deploy/**, build/**, .github/**, **/Dockerfile, **/docker-compose*.yml"` (single comma-separated string). New bullet after the images bullet: `- GitHub Actions: pin every action by full commit SHA with a version comment (`uses: actions/checkout@<sha> # v7.0.1`); least-privilege `permissions`.`

- [ ] **Step 3: Lint the workflow**

Run: `docker run --rm -v "${PWD}:/repo" -w /repo rhysd/actionlint:latest -color`
Expected: no output, exit code 0.

- [ ] **Step 4: Run the Linux job commands locally**

Run (PowerShell, `DOCKER_HOST` set as in local-development.md): `docker run --rm -v "${PWD}:/src:ro" -v /var/run/docker.sock:/var/run/docker.sock -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal mcr.microsoft.com/dotnet/sdk:11.0 sh -c "mkdir /w && cd /src && tar --exclude=bin --exclude=obj --exclude=TestResults --exclude=.git -cf - . | tar -xf - -C /w && cd /w && dotnet build linux.slnf && dotnet test --solution linux.slnf --no-build"`
Expected: build with 0 warnings, all tests pass, integration test projects report passed tests.

- [ ] **Step 5: Run the Windows job commands locally**

Run: `dotnet build windows.slnf`, then the two `dotnet test --project ... --no-build` commands from Step 1.
Expected: build with 0 warnings; both test commands exit 0.

### Task 2: Prove the workflow on GitHub

**Interfaces:**
- Consumes: `.github/workflows/ci.yml` from Task 1.

- [ ] **Step 1: Commit Task 1 and the spec and plan, push, open a draft PR**

`git commit -s -m "ci: Add pull request build workflow"`; `git push -u origin feature/e01-f04-s01-pr-build`; `gh pr create --draft --base main` with title `ci: Add pull request build workflow`.
Expected: both jobs `Linux` and `Windows` green.

- [ ] **Step 2: Planted failing test**

Add `Planted_Fails_WhenCiChecksFailures` (Assert `1.ShouldBe(2);`) to `tests/Shared/Policy/GameOver.Shared.Policy.UnitTests/`, commit `test: Plant failing test (revert before merge)`, push.
Expected: `Linux` job fails at the test step.

- [ ] **Step 3: Planted warning**

Revert Step 2 commit. Add an unused local variable (`var unused = 1;`, CS0219) in a method of `src/Windows/GameOver.Windows.Service`, commit `test: Plant compiler warning (revert before merge)`, push.
Expected: `Windows` job fails at the build step with CS0219 reported as an error.

- [ ] **Step 4: Remove the plants**

Revert Step 3 commit, push. Expected: both jobs green. Record run URLs of Steps 1 to 4 for the story notes.

### Task 3: Documentation and story status

**Files:**
- Modify: `docs/backlog/epics/E01-platform.md` (S01 and S02)
- Modify: `docs/architecture/deployment.md` section 3
- Modify: `docs/architecture/decisions/0014-clean-architecture-modules.md` line 85

- [ ] **Step 1: Backlog**

S01: status Done; acceptance line 172 reworded to: Linux job builds and tests `linux.slnf`; Windows job builds `windows.slnf` and runs the tests that cannot run on Linux. Notes: lean Windows job and `ci.yml` name (owner decisions), SHA pinning rule (owner decision, `deploy.md`), runners free for public repositories (link), planted failure run URLs. S02: status Done; note that integration tests run in the S01 Linux job (owner decision) with the run URL.

- [ ] **Step 2: Architecture docs**

`deployment.md` section 3: heading drops "assumed"; pull request bullet names `.github/workflows/ci.yml` and lists what runs today (build and tests on Linux and Windows) versus later stories (lint E01-F04-S03, license check S04, inspection S06; image scan with S05). ADR-0014 line 85: the Windows CI job builds `windows.slnf` and runs only the Windows-only test projects.

- [ ] **Step 3: Commit and push docs; mark PR ready for review**

`git commit -s -m "docs: Record pull request build in backlog and architecture"`, push, `gh pr ready`.
Expected: both jobs green on the final commit.

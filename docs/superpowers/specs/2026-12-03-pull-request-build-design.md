# Pull request build (E01-F04-S01, E01-F04-S02)

## Intent

Every pull request to `main` is built and tested automatically, so a broken build, a compiler warning, or a failing test is caught before merge. Needed for M0.

## Goals

- A GitHub Actions workflow on pull requests: a Linux job and a Windows job.
- The workflow fails on any compiler warning or failing test.
- Integration tests (PostgreSQL via Testcontainers, health endpoints) run in the Linux job, which also completes E01-F04-S02 (owner decision).

## Non-goals

- Formatting and analyzer checks (E01-F04-S03), license check and DCO (E01-F04-S04), images and builds on `main` (E01-F04-S05), inspection gate (E01-F04-S06).

## Approaches

1. **Linux job for everything that builds on Linux, plus a lean Windows job (chosen, owner decision).** The Windows job builds `windows.slnf` and runs only the tests Linux cannot run. Covers the `net11.0-windows` projects and future Windows API tests without running the shared tests twice.
2. **Linux and Windows jobs each running their full solution filter**, as the story text says. Runs `Shared` and `Windows.UnitTests` twice for no extra coverage.
3. **Linux only**, with `EnableWindowsTargeting` to compile the Windows projects. Leaves Windows API tests (P/Invoke, sessions, pipes, DPAPI) without CI. Rejected.

Standard GitHub-hosted runners, Windows included, are free for public repositories ([GitHub Actions billing](https://docs.github.com/en/billing/concepts/product-billing/github-actions)), so the cost model is unaffected.

## Design

File `.github/workflows/ci.yml`, `name: CI` (owner decision: later pull request checks from E01-F04-S03, S04, and S06 become jobs of this workflow; images and deployment get their own workflows):

- Triggers: `pull_request` to `main`, `push` to `main` (added after review so the NuGet cache saved on `main` is readable by pull requests), `workflow_dispatch`.
- `permissions: contents: read`; `concurrency` per pull request or ref, cancelling in-progress runs only for pull requests. `timeout-minutes: 15` per job.
- Both jobs: checkout, `actions/setup-dotnet` with `global-json-file: global.json`, NuGet package cache (`actions/cache` on the NuGet packages folder, key from the hash of `global.json`, `Directory.Packages.props`, `**/*.csproj`, `**/Directory.Build.props`; builder's call if `setup-dotnet` caching works without lock files).
- Revised after PR review (owner decision): four parallel jobs, `Linux unit`, `Linux integration`, `Windows unit`, `Windows integration`; see the E01-F04-S01 notes in the backlog. The two bullets below describe the first version.
- `linux` job on `ubuntu-latest`: `dotnet build linux.slnf`, then `dotnet test --solution linux.slnf --no-build`. Docker is preinstalled on the runner, so Testcontainers needs no setup.
- `windows` job on `windows-latest`: `dotnet build windows.slnf`, then `dotnet test --project ... --no-build` for `GameOver.Windows.IntegrationTests` and `GameOver.Windows.Agent.UnitTests` only (the other tests in `windows.slnf` already run on Linux).
- Warnings fail the build through `TreatWarningsAsErrors` in `Directory.Build.props`; no extra flags.
- Third-party actions pinned by full commit SHA with a version comment (`actions/checkout@<sha> # v5.0.0`), the workflow counterpart of pinned image digests. Approved by the owner; recorded in `.agents/rules/deploy.md` with its `paths` extended to `.github/**`.

## Verification

- Locally: run the exact build and test commands of both jobs on Windows (Linux job commands in the SDK container, as in earlier stories), and lint the YAML with `actionlint` if available.
- On GitHub: the agent pushes the branch and opens a pull request (owner approved). A planted warning and a planted failing test in throwaway commits prove the workflow fails; both are reverted before merge.

## Docs to update

- `E01-platform.md`: S01 and S02 status Done with notes; S01 acceptance text adjusted to the lean Windows job (owner decision).
- Any doc that describes CI as future work (found by search during implementation).

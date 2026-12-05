# OpenAPI contract check (E01-F04-S07)

## Intent

The API is the contract between the backend and any client ([ADR-0017](../../architecture/decisions/0017-independent-web-panel.md)). The web panel and the API deploy independently, so a change that breaks an existing `/api/v1` client must not reach `main` unnoticed. Today nothing generates or checks a contract: the API has no OpenAPI document and no `/api/v1` endpoints yet.

## Goals

- `GameOver.Host` generates its OpenAPI document at build time with `Microsoft.AspNetCore.OpenApi` and `Microsoft.Extensions.ApiDescription.Server`. The document is committed at `src/Server/Host/openapi/gameover-api-v1.json`. A local build of the host rewrites the file, so an author commits it together with the API change.
- A CI job fails when the committed document differs from the generated one and shows the diff.
- The same job fails on a breaking change against the document on the pull request's base branch (removed endpoint, removed or renamed field, new required request field, changed type) and passes additive changes.
- An intended breaking change passes only with the PR label `api-breaking-approved` (owner decision). With the label, the breaking changes are still listed in the job summary, but the job does not fail. Only users with triage or write access can add labels, so a contributor cannot approve their own change.

## Non-goals

- Serving the document at runtime. `MapOpenApi` is not called in any environment (owner decision: the spec must not be available in production). The document exists only as the committed file.
- Swagger UI, Scalar, or any other API explorer.
- Client code generation from the document.
- Real `/api/v1` endpoints. They come with their own stories; until then `paths` is empty.
- A breaking-change check on push to `main`: every change reaches `main` through a checked pull request.

## Anti-goals

- A check that a contributor can silence from inside their own pull request (for example an ignore file edited in the same PR).
- Any change to the production image or startup behavior of the API beyond the build-time generation.

## Decisions

- Scope (owner decision): the document contains only routes under `/api/v1`, filtered by route prefix in the document options. OpenIddict (`/connect/*`), server-rendered sign-in pages, health checks, and SignalR hubs stay out. A future `/api/v2` gets its own document `gameover-api-v2.json`.
- File name (owner decision): `src/Server/Host/openapi/gameover-api-v1.json`; document name `v1`, `info.title` "Game Over API", `info.version` `v1`. The generator names the file after the assembly by default; the spike finds the option that sets this name.
- SignalR: not covered. OpenAPI cannot describe hub methods and nudge messages; a hub contract check needs another tool (for example AsyncAPI or a contract test) and is noted in the story as open. No backlog item unless the owner asks.
- Tool: [oasdiff](https://github.com/oasdiff/oasdiff), Apache-2.0 (on the ADR-0011 allowlist). It runs only in CI and locally, is never shipped, and is not a NuGet package, so `nuget-license` does not see it; its license is checked by hand and recorded in ADR-0011. Installed as the pinned release binary for `linux_amd64`, verified against the release's SHA-256 checksum. The license and version are checked again when the binary is pinned.
- Breaking check: `oasdiff breaking <base> <revision> --fail-on ERR`. The base is `src/Server/Host/openapi/gameover-api-v1.json` from the PR's base branch (`git show origin/<base_ref>:...`). If the base branch has no document yet (the first PR, this story's own), the step reports that in the summary and passes.
- Additive changes: `oasdiff changelog` writes all changes to the job summary, so a reviewer sees the contract change without reading JSON.
- Separate workflow `.github/workflows/api-contract.yml` (`name: API contract`), my call: it needs `pull_request` types `labeled` and `unlabeled`, and putting them on `ci.yml` would rerun every CI job when any label changes. It also runs on `push` to `main` and `workflow_dispatch` (freshness check only). Permissions: `contents: read` (labels are read from the event payload). Follows [deploy.md](../../../.agents/rules/deploy.md): actions pinned by SHA, every job and step named.
- Freshness check: build `GameOver.Host`, then `git diff --exit-code -- src/Server/Host/openapi/` (plus a check for an untracked file). The log shows the diff; the failure message tells the author to build the host and commit the file.
- Document version: the .NET 11 default, OpenAPI 3.2 (spike: oasdiff reads it).
- Enforcement (my call): plain `pull_request` trigger without path filters, so the check reports on every PR. The job name `API contract` joins the required status checks of the `Protect main` ruleset, which today lists the other CI jobs. That a PR could edit the workflow itself is the same accepted gap as for every other check: only the owner commits today, and review covers external contributions.
- Owner actions after merge: add `API contract` to the ruleset's required checks and create the `api-breaking-approved` label (the builder may create the label with `gh` when the owner gives the go).

## Spike first

These assumptions decide the details and are verified before the rest is built:

1. Build-time generation runs without a database and without environment variables. `Program.cs` reads only environment variables, and `DatabaseOptions` uses `ValidateOnStart`; the generator builds the host but may not start it. If it fails, the fix goes into how the host is configured during generation (for example a placeholder connection string set only for the generator via `OpenApiGenerateDocumentsOptions`), never a weakened production check.
2. `Program.cs` rejects an unknown first argument that does not start with `-`. Confirm the generator's arguments pass that guard.
3. The API image build (`deploy/docker/api.Dockerfile`) publishes with `-a $TARGETARCH` on the build platform. The generator runs the built app, which may fail for arm64 on an amd64 builder. If so, the Dockerfile disables generation (`-p:OpenApiGenerateDocuments=false`); the committed file is not needed in the image.
4. The `/api/v1` filter works: a dummy endpoint outside `/api/v1` (spike only) does not appear in the document, one inside does.
5. oasdiff reads the generated document and reports a removed field, a type change, and a new required request field as `ERR` and a new optional field as non-breaking.
6. Build-time generation adds acceptable time to host builds: at most about 10 seconds on an incremental build of `server.slnf` (my threshold, measured before and after).

Fallbacks (my calls): if item 2 fails, the guard in `Program.cs` learns to accept the generator's invocation narrowly, with a test, and still rejects mistyped commands. If item 1 needs more than a generator-only configuration, or item 6 exceeds the threshold, stop and bring it to the owner: the alternative (opt-in generation through a build property or a script) changes the author's workflow and the CI freshness step.

## Spike results (2026-12-04)

Run on Windows with SDK 11.0.100, `Microsoft.AspNetCore.OpenApi` and `Microsoft.Extensions.ApiDescription.Server` 11.0.0, oasdiff v1.41.0 (`linux_amd64` in a Debian container), on throwaway changes that were reverted.

1. Generation without a database fails: the generator (`dotnet-getdocument`, entry assembly `GetDocument.Insider`) starts the host, and `ValidateOnStart` on `DatabaseOptions` throws because `Database__ConnectionString` is missing. The generator passes only `--environment` to the app, no variables. Fix that works: when the entry assembly is `GetDocument.Insider` ([documented](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi#customizing-run-time-behavior-during-build-time-document-generation) way to detect build-time generation), the host adds an in-memory `Database:ConnectionString` placeholder. The production check stays unchanged; the API never runs under that entry assembly.
2. The `Program.cs` guard does not reject the generator's invocation; no change needed.
3. The cross-architecture publish in `api.Dockerfile` fails for arm64 (`Could not load file or assembly 'GameOver.Host'`, 0x8007000B). With `-p:OpenApiGenerateDocuments=false` on `dotnet publish`, both platforms build.
4. `ShouldInclude` on `RelativePath` starting with `api/v1/` keeps `/api/v1/spike` and drops `/spike-outside`. Output path and name: `OpenApiDocumentsDirectory` set to `$(MSBuildProjectDirectory)/../openapi` and `OpenApiGenerateDocumentsOptions` set to `--file-name gameover-api-v1` (the file name option produced `<name>.json` for the default `v1` document). Default title is `GameOver.Host | v1`, version `1.0.0`, so a transformer must set them.
5. .NET 11 emits OpenAPI **3.2.0**, not 3.1. oasdiff reads it. `oasdiff breaking --fail-on ERR` reports as `error`: removed required response property, response property type change, new required request property, removed path (`api-path-removed-without-deprecation`), and a rename (as removal of the old required property). New optional response and request properties pass. Removing an optional (nullable) response property is only `info` (`response-optional-property-removed`); raised to `err` through `--severity-levels` with a committed file, so every removed field fails, as the story requires. `oasdiff changelog --format markdown` produces a readable summary.
6. Incremental `server.slnf` build after touching a host file: about 11.4 s with generation versus 9.7 s without (three runs each), so about 1.7 s added, under the 10 s threshold. The generator target is incremental on the host assembly only (found in the branch review: a module-only change or a deleted document left the file stale), so the host deletes the generator cache before each generation; re-measured, generation still adds about 1 to 2 s per build.
7. In-process access for tests: `Microsoft.AspNetCore.OpenApi` 11.0.0 exposes `IOpenApiDocumentProvider.GetOpenApiDocumentAsync`.
8. oasdiff v1.41.0: license Apache-2.0 (`LICENSE` at the tag), `oasdiff_1.41.0_linux_amd64.tar.gz` SHA-256 `96365453163118e6503eb71742643d9ee67f91aedbaadd1a1ce9c6213e3b71c7` from the release's `checksums.txt`.

Consequences for the design: OpenAPI version stays at the .NET default (3.2); the Dockerfile disables generation; the severity file is `build/openapi-severity-levels.txt`.

## Verification

- Locally: build, tests, formatting, the inspection gate, and the architecture tests pass; a manual edit of `gameover-api-v1.json` makes the freshness command fail; oasdiff locally against planted documents behaves as in spike item 5.
- On GitHub (needs the owner's go for commit, push, and pull requests), all throwaway, none merged:
  1. This story's PR: `API contract` green (no base document on `main` yet, reported in the summary).
  2. Throwaway branch A from the story branch: adds a dummy endpoint with a response DTO and its regenerated document (request-side rules were covered by the spike, item 5). Pushed as a branch only.
  3. Throwaway PR B into A, removing a response field: `API contract` fails naming the change. Adding the `api-breaking-approved` label reruns it green with the change in the summary. Removing the label fails it again.
  4. Throwaway PR C into A, adding an optional response field: green.
  5. A commit on B or C with a stale `gameover-api-v1.json`: freshness step fails showing the diff.
  Record run links in the story notes; close the PRs and delete the branches afterwards.

## Docs to update

- `E01-platform.md`: S07 status Done, notes with spike results, design link, run links.
- ADR-0017: the exception mechanism is the `api-breaking-approved` label; base is the PR's base branch; the document is not served at runtime.
- ADR-0011: oasdiff (Apache-2.0) as a CI tool outside NuGet, checked by hand.
- `.agents/rules/backend.md`: an endpoint change commits the regenerated `src/Server/Host/openapi/gameover-api-v1.json`; only additive changes within `/api/v1`; never call `MapOpenApi`.
- `docs/operations/local-development.md`: how the document is regenerated and how to run oasdiff locally.
- `docs/architecture/deployment.md` (CI job list), if it lists workflows.

## Left to the builder

- Exact oasdiff version (latest release at implementation time) and the step layout inside the job.
- Wording of failure messages and summary sections.
- Whether the freshness check builds only `GameOver.Host` or `server.slnf`.

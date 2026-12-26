# E01 Platform foundation

Goal: a repository, build, and hosting platform that one developer and AI agents can work in safely, within $20/month for dev and prod ([ADR-0018](../../architecture/decisions/0018-azure-container-apps-shared-vm-postgresql.md)).

Architecture: [overview](../../architecture/overview.md), [deployment](../../architecture/deployment.md), [cost model](../../architecture/cost-model.md).

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E01-F01 | Solution skeleton | `.editorconfig`, solution and project structure per the repository layout, module skeletons, shared projects, architecture tests that enforce module boundaries, AGENTS.md commands | MVP | Must | |
| E01-F02 | Hosting cost and sizing spike | Run the API in the dev Container Apps environment at min 1 replica under simulated load of 10 families for at least 3 days; record billed meters, peak memory, p95 latency, and panel cold start in the cost model; escalate to owner if prod plus dev exceed $20/month; must finish before prod is created | MVP | Must | E01-F05, E01-F06, E11-F01, E06-F06, E09-F11 |
| E01-F03 | Local development environment | Docker Compose for dev, one-command start, Windows client pointing to local API | MVP | Must | E01-F01 |
| E01-F04 | CI pipeline | Build, unit and integration tests (Testcontainers), formatting check, code inspection gate, vulnerability scan, multi-arch images to GitHub Container Registry, OpenAPI contract check | MVP | Must | E01-F01 |
| E01-F05 | Azure infrastructure | Bicep for `gameover-dev` and `gameover-prod` in North Europe (Container Apps environment, apps, jobs including the hourly `cleanup` job of E02-F01-S02 per ADR-0022, Key Vault, managed identity, Log Analytics, Application Insights, backup storage in prod), budgets; runbook for `proxy_group` and the VM (NSG rules, DNS label, PostgreSQL compose in `deploy/vm/`, CA and certificates, databases and roles) per ADR-0018. Verify that the environment's outbound IPs fall inside the NSG service tag `AzureCloud.NorthEurope` (widen to `AzureCloud` if not) and check the ingestion of the existing `DefaultWorkspace-...-NEU`, which shares the free 5 GB log allowance. Only dev is provisioned at first; the prod resource group is deployed before the first external family joins, after E01-F02-S01, never earlier | MVP | Must | E01-F04 |
| E01-F06 | Deployment pipeline | CD workflow with per-environment federated credentials and GitHub environments, `migrate` job before the app update, the `cleanup` job updated before `api` and rolled back after it (ADR-0031), smoke test, promotion of the same tag from dev to prod with owner approval, rollback by image tag or revision without down migrations (ADR-0002); `web` and `api` deploy and roll back independently (ADR-0017) | MVP | Must | E01-F04, E01-F05 |
| E01-F07 | Backups and restore | Nightly `backup` job in prod: encrypted `pg_dump` to Blob Storage, 14-day lifecycle plus 7-day soft delete (fully gone within 21 days); monthly restore test into `gameover_restore_test`, never into dev | MVP | Must | E01-F05 |
| E01-F08 | Observability | OpenTelemetry SDK with the exporter chosen in the host composition, Application Insights with daily caps, structured logs without personal data, health probes, free external uptime monitor, alert email to owner, client error reports endpoint | MVP | Must | E01-F06 |
| E01-F09 | Operations runbooks | Deploy, rollback, restore, rotate secrets and certificates, VM-side and `proxy_group` setup, move to another cloud, account recovery support process | MVP | Should | E01-F06, E01-F07 |

Notes on E01-F05 (from E02-F01-S02, [ADR-0022](../../architecture/decisions/0022-scheduled-jobs-as-container-jobs.md)): the `migrate` and `cleanup` jobs run the API image and validate all start-validated options, so each needs the API's settings without defaults too: `IdentityProvider__Authority`, `IdentityProvider__Audience`, `IdentityProvider__ParentClientId`, `Notifications__Smtp__Host`, `Notifications__Smtp__SenderAddress` (and the SMTP password from Key Vault). Set `Notifications__Smtp__Port` and `Notifications__Smtp__Security` explicitly in production: the defaults are the Mailpit port 1025 with StartTls. The pairing cleanup job needs a database role that can delete eligible rows; test a non-zero exit when the job cannot reach the database.

Notes on E01-F05 (from E04-F01-S01): set `Devices__Pairing__MaxPending` for the API and jobs (default 2000). Configure `Proxy:TrustedNetworks` for `api`, preferring the Container Apps infrastructure range; use `0.0.0.0/0` only as a fallback. Confirm the ingress hop count and that the container cannot be reached around the ingress. Verify on `dev` that the limiter sees the client IP and ignores a client-sent `X-Forwarded-For`.

Notes on E01-F05 (from E04-F01-S02): bring back a per-network failed-attempt limit for pairing preview and confirm once the panel host forwards the client address through a trusted proxy. Until then the API sees the panel host's address, so a network partition would be one bucket shared by all parents. Also confirm the hourly cleanup job can reach the identity provider, because the pairing compensation calls it.

Notes on E01-F05 (from E04-F01-S04, [ADR-0022](../../architecture/decisions/0022-scheduled-jobs-as-container-jobs.md)): set `replicaTimeout` 1800 and `replicaRetryLimit` 0 on the `cleanup` job, and alert on failed `cleanup` executions. A run fails when any job or any pairing release failed, so every hourly run with pairings to release fails during an identity provider outage.

Notes on E01-F05 (from E01-F01-S09, [ADR-0031](../../architecture/decisions/0031-transactional-outbox.md)): the `cleanup` job also delivers integration events, so its database role needs the data rights of the application role in every publishing and subscribing schema, and its image must never be older than that of `api`. Until the scheduled job exists in `dev`, failed events are not retried there.

Notes on running two or more `api` replicas (from E04-F01-S02, owner decision of 2026-12-22): move the rate limit counters to a store shared by all replicas before adding the second one. All limits are in memory per instance (pairing start, poll, preview, confirm, and device client reports), so N replicas allow up to N times each limit. No story is needed while prod runs one replica ([scaling stages](../../architecture/deployment.md#6-scaling-stages)).

Notes on E01-F03: E01-F03-S03 (Dev seed data, a `seed-dev` host command) was dropped before implementation (owner decision of 2026-12-23); the ID is not reused. It predates [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md): parents sign in at Zitadel, so rows in our database alone give no usable parent, and the API should not get code that creates people at the provider only for development. If creating a test parent by hand slows down the panel work (E09), plan a development script next to `deploy/compose/scripts/zitadel-bootstrap.cs` instead.

## Stories

### E01-F01-S01 Repository basics
Milestone: M0 | Status: Done | Depends on: none

Repository files every later story relies on.

Notes: the CSharpier check in CI is wired by E01-F04-S03. A repository `nuget.config` limits package sources to nuget.org, so machine-level feeds never affect the build.

Acceptance criteria:
- `LICENSE` with the full AGPL-3.0 text ([ADR-0011](../../architecture/decisions/0011-license-agpl.md)); `README.md` with project summary, license, and links to `docs/` and `AGENTS.md`.
- `CONTRIBUTING.md`: contributions under AGPL-3.0-or-later with DCO sign-off (`Signed-off-by`), link to the dependency license rules.
- `.editorconfig` (C#, XAML/AXAML, Razor, JSON, YAML, Markdown, Bicep), `.gitignore`, `.gitattributes` (LF for scripts and YAML, CRLF not forced).
- `global.json` pins the .NET 11 SDK feature band ([ADR-0012](../../architecture/decisions/0012-dotnet-11-csharp-15.md)); `Directory.Build.props` enables nullable, implicit usings, analyzers, `TreatWarningsAsErrors`; `Directory.Packages.props` enables central package management.
- `.config/dotnet-tools.json` pins CSharpier; `.csharpierrc` sets `printWidth: 120`; `dotnet tool restore` followed by `dotnet csharpier check .` passes and runs in CI ([csharp-style.md](../../../.agents/rules/csharp-style.md)).
- `dotnet build` of the empty solution succeeds on Windows and Linux.

### E01-F01-S02 Server solution structure
Milestone: M0 | Status: Done | Depends on: E01-F01-S01

Acceptance criteria:
- Projects per [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md): API host; building blocks `Domain` (including `IError` and shared error records), `Contracts`, `Application`, `Infrastructure`, `Api`; for each module (Identity, Families, Devices, Policies, Usage, Security, Notifications, Realtime) only the layers it needs among `Domain`, `Application`, `Infrastructure`, `Api`, `Contracts`; `Shared/Contracts`. Solution folders mirror directories; `server.slnf` builds on Linux.
- Tests under `tests/` mirror modules: one unit test project and one integration test project per module.
- Each module exposes a registration entry point (services, endpoints, its own `DbContext` with its own PostgreSQL schema) called by the host.
- Mediator source generator wired in the host; a sample command in one module passes through the logging and transaction behaviors (test). The two open points of ADR-0014 (internal handlers across assemblies, error detection in the transaction behavior) are resolved and the outcome recorded in the ADR.
- Generic `IRepository<T>`, `IReadRepository<T>`, and `IUnitOfWork` implemented in `BuildingBlocks` with Ardalis.Specification and an evaluator without `IgnoreQueryFilters`; integration test against PostgreSQL.
- API serves `/health/live` (process up) and `/health/ready` (database reachable); integration test covers both.
- Configuration bound from environment variables only; startup fails fast with a clear message when a required setting is missing (tested).

Notes:
- Realtime has only `Application` and `Api` (no tables, no callers). Module test projects start empty; `tests/Directory.Build.props` ignores the zero-tests exit code.
- `Devices/Diagnostics/Ping` is a sample command for the pipeline tests; remove it with the first real Devices slice and move its tests to that slice.
- Domain events use an own dispatcher (`IDomainEventHandler<TEvent>`), not Mediator; see the resolved open points in ADR-0014.
- Linux verification needs Docker access for Testcontainers: `docker run --rm -v "${PWD}:/src" -v /var/run/docker.sock:/var/run/docker.sock -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal -w /src mcr.microsoft.com/dotnet/sdk:11.0 sh -c "dotnet tool restore && dotnet csharpier check . && dotnet build server.slnf && dotnet test server.slnf"`.

### E01-F01-S03 Shared and Windows project structure
Milestone: M0 | Status: Done | Depends on: E01-F01-S01

Acceptance criteria:
- Projects: `Shared/Policy`, `Shared/Theming`, the Windows client layers per [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md) (`GameOver.Windows.Domain`, `.Application`, `.Infrastructure`, `.Contracts`, `.Service` as host, `.Agent` with Avalonia), `Web/Panel` (Blazor WASM). Shared libraries and the panel have one test project each; the Windows client has `GameOver.Windows.UnitTests`, `GameOver.Windows.IntegrationTests`, and `GameOver.Windows.Agent.UnitTests`.
- `Windows.Infrastructure`, `Windows.Service`, and `Windows.Agent` target `net11.0-windows`; `Windows.Domain`, `Windows.Application`, and `Windows.Contracts` target `net11.0` so their tests run on Linux. The Agent references only `Windows.Contracts` and `Shared.Theming`.
- Solution filters: `server.slnf` (server and shared), `linux.slnf` (everything that builds on Linux), `windows.slnf` (shared and Windows client). `linux.slnf` and `server.slnf` build on Linux without Windows projects.
- The service host and the agent start; the panel publishes.

Notes:
- The structure mirrors server modules so that server and client code read the same way (owner decision, recorded in ADR-0014).
- The .NET 11 `blazorwasm` template uses `Microsoft.AspNetCore.Components.Gateway` (MIT) instead of the dev server package; E09-F11-S01 removed it, because the panel host serves the panel. The panel skeleton has no CSS, sample pages, or `HttpClient` registration; E09 and E10 add them.
- Agent and panel test projects use plain NUnit. bUnit or Avalonia headless testing is added with the first component (see ADR-0012 on `Avalonia.Headless.NUnit` and NUnit 5).
- Linux verification: `docker run --rm -v "${PWD}:/src:ro" -v /var/run/docker.sock:/var/run/docker.sock -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal mcr.microsoft.com/dotnet/sdk:11.0 sh -c "mkdir /w && cd /src && tar --exclude=bin --exclude=obj --exclude=TestResults --exclude=.git -cf - . | tar -xf - -C /w && cd /w && dotnet tool restore && dotnet csharpier check . && dotnet build linux.slnf && dotnet test linux.slnf"`. Copying into the container keeps Windows `obj` folders out of the Linux build.

### E01-F01-S04 Architecture tests and code inspection
Milestone: M0 | Status: Done | Depends on: E01-F01-S02, E01-F01-S03

Acceptance criteria:
- Tests fail on every rule in the Enforcement section of [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md) (layer dependencies inside a module, references to another module other than its `Contracts`, `Api` using `Infrastructure` outside `Bootstrap`, `IgnoreQueryFilters` in specifications, Mediator handlers referenced outside their module, Windows client layer rules), when `Shared` references `Server`, `Web`, or `Windows`, or when the Agent references anything except `Windows.Contracts` and `Shared.Theming`.
- A deliberately broken reference in a test fixture proves each rule fails.
- Code inspection gate ([ADR-0015](../../architecture/decisions/0015-code-inspection.md)): `JetBrains.ReSharper.GlobalTools` is pinned in `.config/dotnet-tools.json`; `tests/GameOver.QualityTests` runs `inspectcode` on `GameOver.slnx` and fails on any warning or error, listing rule, file, and line; the SARIF reader is unit-tested (levels, location mapping, empty and broken reports); a deliberately planted violation makes the gate fail.
- The solution passes the gate: no warnings or errors. ReSharper rule settings live in `.editorconfig`.
- The definition of done in [workflow](../../../.agents/workflow.md) and the agent rules require the gate.

Notes:
- `tests/GameOver.ArchitectureTests/` (`net11.0`) is in `linux.slnf` and `server.slnf`, not in `windows.slnf`. Reference rules read every `src/**/*.csproj` (so Windows projects are covered on Linux); code rules use ArchUnitNET 0.13.5 (Apache-2.0) on the server assemblies. Projects and modules are discovered, never listed, and an unclassified project under `src/` fails a test.
- Reference rules are tested against the real project graph plus one planted change; code rules against fixture types under their own namespace roots (`GameOver.ArchitectureTests.Fixtures`, `.QueryFilterFixtures`, `.HandlerFixtures`).
- `IgnoreQueryFilters` is banned in all server code without exemption. The story of the first cross-family job updates ADR-0014 and adds a narrow exemption.
- Agents must not change or weaken these tests without a new or updated ADR; see [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md) Enforcement.
- Beyond the listed rules: types must live in the namespace of their layer assembly (namespace-based rules cannot be dodged), and `Api` may not use `BuildingBlocks.Infrastructure` either.
- Gap closure after a mutation review: real-graph tests fail when the graph lacks the project kinds a rule checks; module `Contracts` projects may not reference any package or framework; handlers outside a module are documented as unchecked. Each new test was verified by a mutation of the rule code in a scratch copy.
- `tests/GameOver.QualityTests` is in `GameOver.slnx` only, not in any `.slnf`, because one run takes one to two minutes (it builds the solution, then inspects it). Run it with `dotnet test --project tests/GameOver.QualityTests/GameOver.QualityTests.csproj`. CI runs it in the `Code inspection` job (E01-F04-S06).
- Cleanup done to reach zero findings: redundant braces and `record class` removed, `AuditInterceptor` rewritten without an `else if` chain (IDE0011 and RemoveRedundantBraces contradicted each other), `NotAccessedPositionalProperty.Global` switched off (positional records are the standard for DTOs, errors, and events), `CheckNamespace` off for architecture-test fixtures, `PartialTypeWithSinglePart` off for `*.axaml.cs`. Cosmetic edits in `tests/GameOver.ArchitectureTests/` do not change what the rules check.

### E01-F01-S05 Agent commands
Milestone: M0 | Status: Done | Depends on: E01-F01-S02, E01-F01-S03

Acceptance criteria:
- `AGENTS.md` "Commands" lists tool restore, build, test, and format. [Local development](../../operations/local-development.md) lists start dev environment, run API locally, and run Windows service in console mode; `AGENTS.md` links to it.
- Each listed command was executed successfully on a clean clone.

Notes:
- Commands are plain `dotnet` and `docker` CLI calls, no wrapper scripts. Lines that set environment variables are given for bash and PowerShell, because the API reads configuration only from environment variables.
- The dev environment is an interim `docker run` of `postgres:18-alpine` (the integration test image) with trust authentication, published on `127.0.0.1` only, so no password or secret is in the repository. E01-F03-S01 replaces it with the compose stack.
- Verified on Linux only (owner decision): a fresh `git clone` in `mcr.microsoft.com/dotnet/sdk:11.0` on Docker Engine in WSL2 ran tool restore, build and test of `server.slnf` and `linux.slnf` (integration tests against PostgreSQL included), the architecture tests, and `csharpier check` and `format` (no changes). The dev database started with the documented command and the API, run with the documented bash lines in a container sharing the database's network, answered 200 on `/health/live` and `/health/ready`.
- Not verified on a clean clone (owner decision): the Windows-only commands (`GameOver.slnx` build, `windows.slnf` tests, the Windows service), the PowerShell variant of the API lines, and the inspection gate (unchanged since E01-F01-S04). The Windows service runs as a console process through `dotnet run` today; E01-F03-S04 adds `--console` and updates the command (`--console` was delivered by E06-F01-S01 instead).
- Testcontainers needs a Linux Docker engine. Running integration tests from Windows against Docker Engine in WSL2 (without Docker Desktop) needs `DOCKER_HOST` set up; E01-F03-S01 documents it.
- After review (owner decision): only the commands needed in almost every coding task stay in `AGENTS.md`, which is loaded into every agent session. Dev environment and run commands moved to `docs/operations/local-development.md`, which agents read on demand. The commands themselves did not change.

### E01-F01-S06 Global exception handler
Milestone: M1 | Status: Done | Depends on: E01-F01-S02

The host turns every unhandled exception into one log record and a generic `500` response, as [csharp-style.md](../../../.agents/rules/csharp-style.md) assumes ("the global exception handler logs and returns 500").

Acceptance criteria:
- The host registers one exception handler (`AddExceptionHandler` and `UseExceptionHandler`, [handle errors](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api)); an unhandled exception in an endpoint returns `500` with `application/problem+json` and no exception type, message, or stack trace in the body, in every environment (test).
- The exception is logged once, at error level, with a structured template and the request's trace ID; no request body or personal data (test with a captured logger).
- A client that disconnected (`OperationCanceledException` with the request aborted) is not logged as an error (test).

Notes:
- Found in E02-F01-S01, where two concurrent registrations of the same new email produce a `500` with ASP.NET Core's default logging. `RegistrationLoggingTests` now runs in the Testing and Production environments, and the test workaround for `TestServer` rethrowing the exception is gone.
- `UnhandledExceptionHandler` (`IExceptionHandler`) lives in the host (`GameOver.Host/ErrorHandling/`), not in `BuildingBlocks.Api`, because only the host needs it. It logs `Unhandled exception in {Method} {Route}, trace {TraceId}` with the exception attached. `Route` is the endpoint's route pattern, never the raw path or query string, which could carry personal data.
- The `500` body has status, the framework's default title and type, and `traceId` (owner decision), the same value as `{TraceId}` in the log. A client whose `Accept` header excludes JSON gets an empty `500` (the problem details writer declines). In Development the handler runs before the developer exception page, so the page never shows (tested).
- "Logged once" means one record from the handler; EF Core's own error records for a failed command are out of scope (owner decision). `ExceptionHandlerMiddleware` skips its own error record when an `IExceptionHandler` returns `true`, the default of [`ExceptionHandlerOptions.SuppressDiagnosticsCallback`](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.builder.exceptionhandleroptions.suppressdiagnosticscallback); a test asserts exactly one error record.
- Client disconnect needed no code: the framework handles an `OperationCanceledException` of an aborted request before it calls the handler. The test was checked by a temporary mutation (an `InvalidOperationException` after the abort made it fail).
- Tests replace the Identity port `IParentAccounts` with a substitute that throws, so the request runs through the real endpoint and Mediator pipeline. Substituting `IMediator.Send` was dropped: NSubstitute setup on a `ValueTask` return fails the build with CA2012.

### E01-F01-S07 Package rules for Windows client layers
Milestone: M2 | Status: Todo | Depends on: E06-F05-S01

The architecture tests restrict packages only for server layers. Add the same kind of rules for the Windows client layers, so a package cannot land in the wrong layer.

Acceptance criteria:
- Architecture tests fail when `GameOver.Windows.Domain` references Mediator, EF Core, or any other framework package; when `GameOver.Windows.Application` references EF Core, SQLite, or `Mediator.SourceGenerator`; when any project other than `GameOver.Windows.Service` references `Mediator.SourceGenerator`.
- Each rule has fixtures that break it on purpose; the ADR-0014 Enforcement section lists the new rules.

Notes: written after E06-F05-S01 so the rules reflect the packages the client really uses (EF Core, SQLite, Serilog, Mediator).

### E01-F01-S08 Polly license and usage check
Milestone: M1 | Status: Done | Depends on: none

The story started from a report that Polly was moving toward commercial licensing. The check did not confirm it: the license stays BSD-3-Clause, and a new maintenance fee does not cover transitive use. Record the facts, keep the package, and limit where Polly may appear ([ADR-0025](../../architecture/decisions/0025-outbound-http-api-client.md), Package and licenses).

Acceptance criteria:
- The license and fee terms of the Polly versions that `Microsoft.Extensions.Http.Resilience` can pull in are checked against primary sources and recorded with links in ADR-0025.
- `Microsoft.Extensions.Http.Resilience` and the server resilience code stay. Polly types are named only in the HTTP client folders listed in ADR-0025. The resilience tests of ADR-0025 stay green without edits.
- Architecture tests fail when a project under `src/` references a Polly package directly or adds a global `Using` for it, or when code outside those folders names `Polly`; planted violations prove it.
- The ban on `Microsoft.Extensions.Http.Resilience` in the Windows client is lifted in [ADR-0029](../../architecture/decisions/0029-windows-client-server-connection.md).

Notes:
- Owner decisions of 2026-12-23: keep the package and the types inside the HTTP layer, over removing every Polly type or replacing the package (reasons in ADR-0025, Alternatives); lift the Windows ban now, but add the handler with the first real calls (E04-F01-S03, E06-F06-S02), because the startup check has no retries.
- Both rules were also checked by a temporary change of real files: a `PackageReference` to `Polly.Core` in a unit test project and `using Polly;` in `BuildingBlocksInfrastructureBootstrap.cs` each failed its test, then were reverted.
- Found while designing E01-F03-S04.

### E01-F01-S09 Transactional outbox for integration events
Milestone: M1 | Status: Done | Depends on: E04-F02-S01

Before this story, integration events were delivered in-process after commit, so a failure lost them ([ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md#events)).

Acceptance criteria:
- An event is stored in the transaction of the change that caused it.
- It is delivered right after commit and, after a failure, again by a scheduled job ([ADR-0022](../../architecture/decisions/0022-scheduled-jobs-as-container-jobs.md)) until it is handled (test with a failing handler and a simulated crash).
- Handlers are idempotent and get the family scope without a request caller.
- Delivered events are deleted.
- `ChildProfileRemoved` uses it first.
- A new ADR records the design, and ADR-0014 (Events) links to it.

Notes:
- Design: [ADR-0031](../../architecture/decisions/0031-transactional-outbox.md). Owner decisions of 2026-12-23: own code with one outbox table per publishing module; failed events are retried by the hourly `cleanup` without a limit and never dropped; one row per event, so a retry repeats every handler.
- `IIntegrationEventPublisher` is gone: a module declares its event with `AddIntegrationEvent` and `AddOutbox()`.
- `cleanup` now runs every job even when one fails, and exits non-zero afterwards.
- `GameOver.Host` gives its integration tests access to internal types, so the exit code and log records of `cleanup` are tested without a child process.
- Events lost before this story are not repaired. An event published by the previous release during a deployment can still be lost.

### E01-F01-S10 Time limit for the outbox retry job
Milestone: M3 | Status: Todo | Depends on: E01-F01-S09, E04-F01-S04

The `<schema>-outbox` job tries every stored event in one run without a time limit, although [ADR-0022](../../architecture/decisions/0022-scheduled-jobs-as-container-jobs.md) requires one for a job that works through a queue. With a large backlog or slow handlers it can use up the 30-minute replica timeout of `cleanup`, and the jobs after it do not run.

Acceptance criteria:
- The job stops at its time limit, checked between events. The remaining events stay stored, and a later run delivers them (test).
- The jobs after it still run when the limit is reached (test).
- Reaching the limit is not a failure. A run with failed deliveries still ends as failed, also when it reached the limit (test).
- Events left when the limit is reached are logged as a Warning with their count and oldest age, without personal data (test).
- Old events that keep failing slowly do not keep newer events from being tried in every run (test).
- [ADR-0031](../../architecture/decisions/0031-transactional-outbox.md) and [deployment](../../architecture/deployment.md) describe the limit.

Notes:
- Proposed limit: 10 minutes, to confirm in design. Every module has its own outbox job, so decide whether the limit is per job or shared by all of them: with several publishing modules, limits per job can add up to more than the replica timeout.
- The job reads the oldest events first, so a limit alone would let slow failing events use up every run. Decide the order in design, for example by `failed_attempts` first. Delivery order is not guaranteed today (ADR-0031).
- The limit does not interrupt a single handler that hangs. Only the replica timeout covers that; decide whether this is enough.
- Keep the replica timeout at 30 minutes: a longer one only delays the detection of a hung run.
- Do this before the `cleanup` job runs in production (E01-F05).

### E01-F01-S11 Architecture test for the member order
Milestone: M1 | Status: Done | Depends on: E09-F11-S01

The member order in [csharp-style.md](../../../.agents/rules/csharp-style.md) (Types and members) is clear, but nothing checks it, so reviews keep finding the same violations.

Acceptance criteria:
- An architecture test fails when a type under `src/`, test projects included, breaks the member order of the rule, and names the file, line, and member. Generated code is exempt.
- Fixtures that break the order on purpose prove each part of the rule: fields, constants, constructors, public members, private members, nested types, and P/Invoke declarations.
- Existing violations are fixed by moving members only, without a change in behavior.
- `csharp-style.md` says that the order is checked by this test, and the ADR-0014 Enforcement section lists it.

Notes:
- Proposed in the review of pull request #67 and approved by the owner on 2026-12-25.
- Moving members touches many files, so do it when few other branches are open.
- Owner decisions of 2026-12-25: all members that are not `private` form one group without an order inside it; the groups are never marked with comments or `#region`; Roslyn is added to the architecture test project.
- Owner decision of 2026-12-26: constants stand before fields, as is usual in C#. The rule had it the other way round until this story.
- `Locale` needed more than a move: its lookup table read the property `Default`, which would still be `null` with the fields first. The default locale now has its own field, as the other locales do.

### E01-F01-S12 Remove duplicated server code
Milestone: M1 | Status: Done | Depends on: E05-F02-S01

The same mapping, registration, and endpoint code is repeated in several server modules. One shared helper for each makes a new aggregate or endpoint shorter to write and keeps the modules alike. The behavior does not change.

Acceptance criteria:
- The table name, key, and ignored domain events of an aggregate are mapped by one helper, and both repositories of an aggregate are registered by one call. `EfRepository` and `EfReadRepository` share their query methods.
- The limit columns of `ChildPolicy` and `ChildPolicyVersion` are mapped by one helper.
- Validation problems and the `401` and `403` response metadata of endpoints come from `GameOver.BuildingBlocks.Api`.
- The check that a child belongs to the family of the request has one implementation (tests with another family).
- The EF Core models have no pending changes, no migration is added, and `gameover-api-v1.json` does not change.

Notes:
- Owner decision of 2026-12-25: one pull request, and nothing doubtful. Left as they are: the advisory lock ports of the modules, the synchronous `SaveChanges` path of `ModuleDbContext`, and the bearer setup of parents and devices.
- The seven-day limit mappings of the API and of the stored JSON stay separate on purpose: the API contract and the stored format change independently.
- `Devices/Diagnostics/Ping` stays, although E01-F01-S02 planned to remove it by now: architecture tests name its handler, so removing it needs an ADR update.

### E01-F01-S13 Rename the product to Brushka
Milestone: M1 | Status: Todo | Depends on: E01-F01-S11, E01-F01-S12

The product is called Brushka, with the domain `brushka.com`. The old name Game Over disappears from the repository, the code, and everything a user, developer, or operator sees. The behavior does not change.

| Old | New | Used for |
|---|---|---|
| `Game Over` | `Brushka` | Product name in texts, emails, page titles, the Windows service display name |
| `GameOver` | `Brushka` | Namespaces, projects, solution, folders, MSBuild names, Windows service name, Zitadel project and organization |
| `gameover` | `brushka` | Databases, images, compose project, claims, cookie, User Secrets IDs, files, Azure resource groups in the docs |
| `GAMEOVER` | `BRUSHKA` | Upper-case variants in tests |
| `game-over` | `brushka` | GitHub repository and its links |

Acceptance criteria:
- A case-insensitive search for `game[-_ .]?over` in tracked file contents and paths finds nothing except the places listed in the new ADR: the ADR itself, this story, and `docs/superpowers/`.
- A new ADR records the product name, the code name `Brushka`, and the table above. ADR-0014, the overview, and `AGENTS.md` use the new name.
- Projects and folders are moved with `git mv`, so file history stays traceable. The architecture tests change only in names: no rule, exemption, or fixture is added, removed, or weakened.
- Existing EF Core migrations keep their IDs and their `Up` and `Down` code. Only namespaces and entity type names in the migrations, designer files, and snapshots change. No model has pending changes, and no migration is added.
- The API contract is `brushka-api-v1.json`. A comparison with the last `gameover-api-v1.json` shows only the new title.
- Parent, device, and claim forgery tests pass with the claims `brushka_*` and the identity types `Brushka.Parent` and `Brushka.Device`.
- Emails in all seven languages and the panel show Brushka (tests of the subjects and the sender name).
- The Windows service installs, starts, and uninstalls under the name `Brushka`, with the folder `%ProgramFiles%\Brushka`, the database `brushka.db`, and the Event Log source `Brushka.Windows.Service` (checked on the test VM).
- On a machine without earlier state, the documented setup of the dev stack works, and a parent can sign in to the panel. The server e2e tests pass.
- Build, tests, formatting, the inspection gate, and all CI workflows pass. The image is published as `brushka-api`.
- The GitHub repository is `brushka`, and links in the docs point to it.

Notes:
- Owner decision of 2026-12-26: rename everything, the code included. No trademark is registered. A search in TMview, USPTO, and the WIPO Global Brand Database on that day found no mark with this name in classes 9 and 42; repeat it before the public launch.
- No compatibility code: there is no production, no Azure environment, and no installed client outside development. Do this before E01-F05 creates resources and before the first MSI (E12), because afterwards the names of databases, resource groups, and the Windows service need a migration.
- Development state is created again, not migrated. Before switching to the new code, uninstall the Windows service with the old `dev-install.cs`, because the new one does not know the old name. The new compose project does not see the old volumes, so the development database and the Zitadel users start empty. The owner confirms before old volumes are deleted. User Secrets need a new run of the Zitadel bootstrap.
- The new session cookie name signs everyone out once.
- `build/check-openapi-breaking.sh` finds no document under the new name on `main` and passes with "nothing to compare" in this pull request. Compare the two files by hand; the check works again after the merge.
- `Brushka` sorts before `Microsoft` and `System` and is one letter shorter than `GameOver`, so CSharpier and the `using` order change many lines. Keep hand edits apart from the mechanical rename to make the review possible.
- The integration event names (`families.child-profile-removed`, `devices.child-account-unmapped`) do not contain the product name and stay ([ADR-0031](../../architecture/decisions/0031-transactional-outbox.md)).
- `docs/superpowers/` keeps the old name: these are temporary documents that will be removed.
- About 1,400 tracked paths change, so do this while no other story branch is open, and start no other story until it is merged.
- Owner steps, right after the merge: rename the repository on GitHub, run `git remote set-url origin https://github.com/CoffeeNova/brushka.git`, and delete the old image package `gameover-api`. GitHub redirects the old address as long as no new repository takes the name `game-over` ([renaming a repository](https://docs.github.com/en/repositories/creating-and-managing-repositories/renaming-a-repository)). Renaming the local folder is optional; run `git worktree repair` in it afterwards. Rename the test VM to match the docs: `Rename-VM gameover-win11 brushka-win11`.
- Out of scope: DNS records, custom domains, a logo, and a visual identity.

### E01-F02-S01 Hosting cost and sizing spike
Milestone: M3 | Status: Todo | Depends on: E01-F05 (dev environment), E01-F06 (deploy to dev), E11-F01, E06-F06-S01, E09-F11-S02

Measure what the prod topology of [ADR-0018](../../architecture/decisions/0018-azure-container-apps-shared-vm-postgresql.md) costs and needs before prod is created, or escalate early.

Acceptance criteria:
- The dev environment runs `api` (0.25 vCPU / 0.5 GiB) temporarily at min 1 replica, `web` at min 0, against `gameover_dev` on the VM over TLS with client certificates.
- A load script simulates 70 SignalR connections, a device sync every 5 minutes per device, and parent panel requests, for at least 3 days.
- Recorded in `docs/architecture/cost-model.md` section 3: billed Container Apps meters per day (active versus idle vCPU and memory), peak API memory, p95 API latency including the database round trip, panel cold start time.
- Outcome recorded: projected prod plus dev at most $20/month goes ahead; otherwise options for the owner (App Service B1 fallback or a change to the client connection model). `api` in dev is set back to min 0 afterwards.

Notes: spike code lives in the git-ignored `.scratch/` and is not committed; only the findings are ([ADR-0021](../../architecture/decisions/0021-repository-layout.md)). Must finish before prod is created. Replaces the earlier 1 GiB VM memory spike (ADR-0003, superseded).

### E01-F03-S01 Development compose stack
Milestone: M0 | Status: Done | Depends on: E01-F01-S02

Acceptance criteria:
- `deploy/compose/docker-compose.dev.yml` starts PostgreSQL, a local mail catcher (OSI-licensed, for example Mailpit), and optionally the API and Caddy.
- One documented command starts the stack; the API connects to the database; emails sent in dev appear in the mail catcher UI.
- The compose command replaces the interim dev database `docker run` command in [Local development](../../operations/server-development.md) (E01-F01-S05).
- Windows machine setup is documented for both Linux engine options: Docker Desktop, and Docker Engine in WSL2 with `DOCKER_HOST` set so that Testcontainers and the `docker` CLI on Windows reach the engine in WSL2. Integration tests run from Windows (`dotnet test` in PowerShell) pass with each option.

Notes:
- The stack is PostgreSQL 18 (`postgres:18-alpine`, the integration test image) and Mailpit v1.34.1 (MIT), both pinned by multi-arch index digest, published on `127.0.0.1` only, with memory limits. PostgreSQL keeps trust authentication, so no secret is in the repository.
- API and Caddy are not in the compose file (owner decision, temporary): the API runs with `dotnet run` for debugging and hot reload. The API image comes with E01-F04-S05, Caddy with the deploy stories. E01-F04-S05 added `migrate` and an `api` service (profile `api`) built from the image; all services are meant to run in containers eventually (owner).
- The API has no email sending yet (E02-F01-S02), so email was verified with a `curl` SMTP message to `localhost:1025` that the Mailpit API then listed.
- Verified on Windows with Docker Engine in WSL2 only: stack start, API `/health/ready` 200 against it, Mailpit message, data kept by `down` and deleted by `down -v`, integration tests from PowerShell. Docker Desktop is documented but not verified (owner decision, to be checked on another machine).
- Testcontainers ignores the docker context and uses `npipe://./pipe/docker_engine` unless `DOCKER_HOST` is set (all host integration tests failed without it and passed with it), so the docs require `DOCKER_HOST` for the WSL2 option.

### E01-F03-S02 Migration runner
Milestone: M0 | Status: Done | Depends on: E01-F03-S01

Acceptance criteria:
- The API binary supports a `migrate` command that applies migrations of all modules and exits; running it twice is a no-op.
- The API never applies migrations at startup (test).
- Developers apply migrations with the documented `migrate` command ([Local development](../../operations/server-development.md)). The compose one-shot service moved to E01-F04-S05 (owner decision), because the API is not in dev compose and has no image yet.

Notes:
- `AddModuleDbContext` registers an `IModuleMigrator` per module; `migrate` validates options (`IAsyncStartupValidator`, since the web host is not started), runs the migrators in registration order, and exits without starting the web server. Exit codes: 0 success, non-zero on any failure, 2 for an unknown first argument (arguments starting with `-` pass through for `WebApplicationFactory` and `dotnet ef`).
- Each module with a database has an empty `Initial` migration (owner decision); `dotnet-ef` 11.0.0 is a local tool and `Microsoft.EntityFrameworkCore.Design` a private host reference (both MIT, transitive packages MIT). The Release publish output contains no design-time assemblies.
- EF Core 11 names migration classes `_<timestamp>_<Name>`, which CA1707 rejects; `.editorconfig` marks `src/server/modules/**/Data/Migrations/*.cs` as `generated_code` (owner decision).
- Migrations are backward compatible with the previous release (expand/contract), recorded in ADR-0002, `backend.md`, and `deployment.md` (owner decision).
- Two `migrate` runs started at the same time against one fresh database both exited 0: EF Core 11 locks each history table (`LOCK TABLE ... IN ACCESS EXCLUSIVE MODE`), so one applied all seven migrations and the other found nothing pending. No pending-model-changes warning was logged.
- Tests run the built host as a process (`dotnet exec GameOver.Host.dll migrate`), each against its own database in the shared Testcontainers PostgreSQL.
- Logging convention (owner decision, recorded in `csharp-style.md`): plain `ILogger` extension calls instead of hand-written `[LoggerMessage]` partial methods; `stbychkov.AutoLoggerMessage` 1.0.17 (MIT) generates the `LoggerMessage` code through interceptors and keeps CA1848 and CA1873 satisfied. `MigrateCommand`, `LoggingBehavior`, and `DomainEventInvoker` were converted and are no longer `partial`. The generator emits types into foreign namespaces, so the assembly namespace architecture rule got a narrow exemption for them (owner decision, ADR-0014 Enforcement).

### E01-F03-S04 Windows client against local API
Milestone: M1 | Status: Done | Depends on: E06-F01-S01

Acceptance criteria:
- The service runs in console mode (`--console`, delivered by E06-F01-S01) with a dev config pointing to the local API and logs whether the API is reachable; documented in [local development](../../operations/windows-service.md).

Notes: the dev config comes through `--environment Development` and `appsettings.Development.json`, or through the machine file, because environment variables are not read. Owner decisions: a reachability check on `/health/live` instead of a setting only, 30-second timeout, no value in the production `appsettings.json`, [ADR-0029](../../architecture/decisions/0029-windows-client-server-connection.md), documentation in `local-development.md` instead of `AGENTS.md`, Polly rule moved to E01-F01-S08. Manual results: `appsettings.Development.json` is in the build output and not in the publish output; the launch profile logged "reachable" against a local stub answering 200 on `/health/live` and "unreachable" with nothing listening on port 5080, and the service kept running; arguments after `--` replace the profile's `commandLineArgs` (documented). The run against the real API with the dev compose stack was not done. Owner decision in review: the story is the skeleton for client HTTP calls, so adapters go through one generic `IApiClient` per host (the server now, the identity provider later) that returns transport failures as a union instead of each adapter handling `HttpClient` itself (ADR-0029, decision 1).

### E01-F03-S05 M1 end-to-end scenario
Milestone: M1 | Status: Todo | Depends on: all other M1 stories

Acceptance criteria:
- The M1 acceptance scenario in [backlog README](../README.md) is written as a step-by-step manual test in `docs/operations/test-scenarios/m1-walking-skeleton.md` and passes on a Windows 11 VM against the dev environment.

Notes: the server and panel parts of the path are written as e2e scenarios story by story ([catalog](../../operations/test-scenarios/e2e/README.md), E15) and automated there; Windows steps are covered only by this manual test.

### E01-F03-S06 API run profiles and local secrets
Milestone: M0 | Status: Done | Depends on: E01-F03-S02

Acceptance criteria:
- Committed launch profiles `GameOver.Host` and `migrate` start the API and the migration from Rider, Visual Studio, and `dotnet run` with no environment setup.
- The host reads .NET User Secrets only in `Development`, and environment variables override them (tests).
- Integration tests do not run the host in `Development` (test).
- [Local development](../../operations/server-development.md) documents the profiles and local secrets.

Notes:
- Design: [ADR-0019](../../architecture/decisions/0019-local-development-configuration.md).
- `WebApplicationFactory` sets the `Development` environment by default ([source](https://github.com/dotnet/aspnetcore/blob/main/src/Mvc/Mvc.Testing/src/webApplicationFactory.cs)), so `GameOverFactory` uses `Testing` and turns on DI scope and build validation, which ASP.NET Core enables by default only in `Development`. `HostProcess` (tests that run the built host as a process) sets `ASPNETCORE_ENVIRONMENT=Testing` too, so a runner with `Development` in its environment does not pass the developer's secrets to the child (reproduced: with a user secret connection string and `Development`, `migrate` no longer reported the missing variable).
- Verified manually without a database: the default profile serves `/health/live` 200 on port 5080 and tries `localhost:5432`; the `migrate` profile runs `migrate`; a user secret connection string is used in `Development` and ignored in `Production` (startup fails with the missing-variable error); an environment variable overrides an invalid user secret.

### E01-F03-S07 Bruno API collection
Milestone: M0 | Status: Done | Depends on: E01-F03-S06

Acceptance criteria:
- A Bruno collection in OpenCollection YAML in `bruno/` with environments `local`, `dev`, and `prod`.
- Every `/api/v1` endpoint and both health endpoints have a request with a working example.
- `bru run` prints the status line and body of every response.
- Secrets only in the gitignored `bruno/.env`; `bruno/.env.example` is committed.
- [API requests](../../operations/api-requests.md) documents the app, the CLI, environments, secrets, and how to add a request; `backend.md` requires updating the request with every endpoint change.

Notes:
- Only `local` can be verified; `dev` and `prod` hold `.invalid` placeholder URLs until E01-F05.
- Verified without a database with `@usebruno/cli@4.4.0`: `/health/live` 200, `/health/ready` 503, registration 500 (no database), each printed with status and body; `{{$timestamp}}` makes the registration email unique; `dev` fails with a DNS error and exit code 1; a `bruno/.env` stays untracked. Against a local stub server: a folder run, `--env-var baseUrl=...`, and an empty 202 body print correctly; a refused connection exits with 1; a run outside `bruno/` exits with 4. Verified by the owner with the dev stack running: registration 202 and `/health/ready` 200 on `local`.

### E01-F03-S08 Manual test tooling for agents
Milestone: M1 | Status: Done | Depends on: E01-F03-S07, E04-F02-S01, E01-F01-S09

An AI agent or the owner tests a server feature by hand through one entry point: the skill `manual-test` and the script `deploy/compose/scripts/dev-test.cs`.

Acceptance criteria:
- `dev-test.cs up` starts the needed part of the dev stack, a separate empty database, and the API of the current checkout, also from a worktree. The database `gameover` is not changed.
- The script creates verified parents with a family and simulated PCs without a browser, email, or a VM, and supports several of each for cross-family checks.
- The script runs requests of the Bruno collection with valid tokens and renews them itself. No token, key, or secret is printed.
- `dev-test.cs down` removes the API process, the database, and the Zitadel users it created, and stops only the services it started.
- The skill `manual-test` can be loaded by the model itself, links to the documents instead of repeating them, and describes how to provoke failures.
- An agent without earlier context runs a scenario with the skill alone.

Notes:
- Server only: Windows client checks stay on the test VM (E01-F03-S05 for the whole path).
- Replaces the need behind the dropped E01-F03-S03.
- The script has no automated tests (owner decision), like the other development scripts; it was checked by hand against the real stack on Windows. `Command`, `Report`, and `UserSecrets` moved from `zitadel-bootstrap.cs` to `deploy/compose/scripts/shared/`; the output of `apply` is the same as before.
- `up` and `down` hold the state lock until they finish, so that no other command creates a Zitadel user that `down` misses. `down` also takes the device IDs from `devices.pairings`, because the API creates the user of a PC before it stores the identity. It keeps the users of the PCs that `gameover` knows too, because after a copy of `gameover` into `gameover_test` they are the developer's own.
- `parent`, `fake-device`, and `bru` refuse to run when the recorded API is not running: another API on port 5080 could use the database `gameover`. `bru` refuses other values for `baseUrl` and `identityProviderUrl`.
- The detached API inherits no handles (`ProcessStartInfo.InheritedHandles`). Without that it kept the output pipe of the caller open, and `up` did not return in a tool that captures output.
- Checked: every command and option, wrong usage, cross-family access, parallel token renewal, a refused refresh token, Ctrl+C in `up`, `parent`, and `bru`, a reused process ID, a lost state, a lost database, a locked file, a foreign process on port 5080, every failure recipe, and no secret in the console output. `gameover` had the same migrations and row counts after the runs of `up`, `parent`, `fake-device`, `bru`, and `down`; it could not be compared again after the failure recipes, because another session wrote to it by then, but none of the IDs created there were in it. An agent without earlier context ran the pairing scenarios with the skill alone.
- Not checked: Linux; stopping real containers in `down`, because the shared stack was in use (which services it stops was checked with a stand-in for `docker`); `up` from a real second checkout (checked by changing the path in the state). On Linux a step of the system clock could make a running API look stopped, because the start time of a process is derived from the clock there.

### E01-F03-S09 Split the local development guide
Milestone: M1 | Status: Done | Depends on: E01-F03-S08

Acceptance criteria:
- The server, the Windows service, and the Windows test VM have a guide each, so that a reader opens only the one they need.
- Every link to the old sections works, checked by searching the repository for them.
- The skill `manual-test` points to the new guides.

Notes:
- Owner decisions: `local-development.md` became the overview of the guides, and the server guide stays one file. The alternative, keeping `local-development.md` as the server guide, was rejected.
- The license check and the Docker setup on Windows stay in `local-development.md`, because several guides need them. The web panel host is in the server guide: it needs the same stack and bootstrap.
- Removed: the steps for outdated local databases and User Secrets (interim database container, PascalCase tables, the old Identity schema, missing `Oidc:AudienceScope`), the second copy of the environment variables for `migrate`, and the reason why `mailpit` waits for `migrate`, which is a comment in the compose file.

### E01-F04-S01 Pull request build
Milestone: M0 | Status: Done | Depends on: E01-F01-S03

Acceptance criteria:
- GitHub Actions workflow on pull requests: `linux.slnf` builds and runs tests on Ubuntu; `windows.slnf` builds on a Windows runner, which runs the test projects that cannot run on Linux ([ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md) solution filters).
- The workflow fails on any compiler warning or failing test.

Notes:
- Workflow `.github/workflows/ci.yml` (`name: CI`, owner decision: later pull request checks of E01-F04-S03, S04, and S06 become jobs of it; images and deployment get their own workflows). Triggers: pull requests to `main`, pushes to `main` (so pull requests can read the NuGet cache, which GitHub scopes to the branch that saved it; owner decision), and manual runs. A new push to a pull request cancels its older run; runs on `main` are never cancelled. Each job has `timeout-minutes: 15` (a normal run takes about 1.5 minutes).
- Four parallel jobs, unit and integration tests separated (owner decision): `Linux unit` and `Linux integration` each build `linux.slnf`, then run the test assemblies matching `GameOver.*.UnitTests.dll` (plus `GameOver.ArchitectureTests`) or `GameOver.*.IntegrationTests.dll` through `dotnet test --test-modules`. A test project named otherwise would run in neither job. `--test-modules` does not read `tests/Directory.Build.props`, so the commands pass `--ignore-exit-code 8` themselves (without it, a set of only empty test projects fails). `Windows unit` and `Windows integration` each build `windows.slnf` (the service host is referenced by no test project, so the build is what checks it) and run only `GameOver.Windows.Agent.UnitTests` or `GameOver.Windows.IntegrationTests`; the other test projects of `windows.slnf` target `net11.0` and run in the Linux jobs (lean Windows jobs, owner decision). Standard GitHub-hosted runners are free for public repositories ([GitHub Actions billing](https://docs.github.com/en/billing/concepts/product-billing/github-actions)), so the cost model is unchanged.
- Actions are pinned by commit SHA with a version comment (owner decision, recorded in [deploy.md](../../../.agents/rules/deploy.md), whose scope now includes `.github/**`). Warnings fail the build through `TreatWarningsAsErrors` in `Directory.Build.props`, with no extra flags.
- Verified on pull request #5: a planted failing test failed the Linux job at the test step ([run](https://github.com/CoffeeNova/game-over/actions/runs/47116540008)), a planted CS0219 warning failed the Windows job at the build step ([run](https://github.com/CoffeeNova/game-over/actions/runs/47116967091)); both were reverted and the final run was green ([run](https://github.com/CoffeeNova/game-over/actions/runs/47117809881)).
- Found while planting: the first `.cs` file in `GameOver.Shared.Policy.UnitTests` fails the build with CA1716 (`Shared` is a Visual Basic keyword in the namespace). The rule checks namespaces of externally visible types, so the `src/shared` projects (no code yet either) very likely fail the same way; `tests/GameOver.ArchitectureTests/Code/Fixtures/SharedContracts.cs` already suppresses it for a fixture. The story that adds the first type to any `GameOver.Shared.*` project has to deal with it.

### E01-F04-S02 Integration tests in CI
Milestone: M0 | Status: Done | Depends on: E01-F04-S01, E01-F01-S02

Acceptance criteria:
- Integration tests run with PostgreSQL via Testcontainers on the Ubuntu runner; health endpoint tests run in CI.

Notes: done together with E01-F04-S01 (owner decision). The `Linux integration` job runs every `GameOver.*.IntegrationTests` assembly of `linux.slnf`; Testcontainers uses the Docker engine preinstalled on `ubuntu-latest` without setup. The [run](https://github.com/CoffeeNova/game-over/actions/runs/47116023428) on pull request #5 executed the same 218 tests as locally, including the `BuildingBlocks` integration tests and the `Host` integration tests with `/health/live` and `/health/ready`.

### E01-F04-S03 Formatting and analyzers
Milestone: M0 | Status: Done | Depends on: E01-F04-S01

Acceptance criteria:
- CI runs `dotnet csharpier check .` (whitespace and wrapping, [csharp-style.md](../../../.agents/rules/csharp-style.md)) in a `Formatting` job; a misformatted file fails the pull request. Code style and analyzer rules fail the build itself (`EnforceCodeStyleInBuild` and `TreatWarningsAsErrors` in `Directory.Build.props`).

Notes:
- The `Formatting` job in `.github/workflows/ci.yml` runs on Ubuntu in parallel with the test jobs, without a build: checkout, .NET SDK from `global.json`, `dotnet tool restore`, `dotnet csharpier check .`. CI only checks; authors fix formatting locally with `dotnet csharpier format .`.
- `dotnet format style` and `dotnet format analyzers` were dropped from the acceptance criteria (owner decision). A probe on a throwaway worktree planted IDE0161 (block-scoped namespace), IDE0005 (unused using), and IDE1006 (field naming): each failed `dotnet build`, and `dotnet format` reported nothing the build had not. Only a whitespace plant passed the build, and only CSharpier caught it. Each `dotnet format` command took 80 to 90 seconds on `linux.slnf`.
- `dotnet tool restore` also restores `JetBrains.ReSharper.GlobalTools` but took 12 seconds on the runner, so the job has no cache; the whole job takes about 20 seconds.
- Verified on pull request #7: first run green ([run](https://github.com/CoffeeNova/game-over/actions/runs/47147043903)); a planted extra indentation in `Entity.cs` failed `Formatting` at `Check formatting` naming the file, while the build jobs passed ([run](https://github.com/CoffeeNova/game-over/actions/runs/47147461294)); after the revert the run was green ([run](https://github.com/CoffeeNova/game-over/actions/runs/47147906605)).

### E01-F04-S04 Dependency license check
Milestone: M0 | Status: Done | Depends on: E01-F04-S01

Acceptance criteria:
- CI lists licenses of all NuGet (and later npm) dependencies, including transitive ones, and fails when a license is not on the allowlist in `build/license-allowlist.json`, which mirrors ADR-0011.
- Build-only tools that are never shipped (for example WiX, `JetBrains.ReSharper.GlobalTools` under its proprietary command line tools license, see [ADR-0015](../../architecture/decisions/0015-code-inspection.md)) are listed separately with a reason in [ADR-0011](../../architecture/decisions/0011-license-agpl.md#build-only-tools).
- Exceptions require an entry with a reason in `build/license-overrides.json`.

Notes:
- The `Licenses` job in `.github/workflows/ci.yml` runs on Ubuntu in parallel with the other jobs: `dotnet tool restore`, `dotnet restore GameOver.slnx`, then `Check licenses` with the .NET local tool `nuget-license` 4.0.19 (Apache-2.0) and `List licenses`, which writes the full table to the job summary also after a failed check. Local command in [local development](../../operations/local-development.md#check-dependency-licenses).
- Every package is checked, including test-only packages, analyzers, and source generators (owner decision), so nobody has to judge what ships.
- The third-party tool was chosen over an own C# gate test project (owner decision: no own code for what a maintained tool already does). The allowlist and overrides use the tool's formats; overrides carry an extra `Reason` field, which the tool accepts.
- The DCO check was dropped from this story (owner decision): only the owner commits, so it adds nothing today. `CONTRIBUTING.md` keeps the sign-off rule for external contributors, checked in review; ADR-0011 revisits DCO versus CLA at the first external contribution.
- Spike (2026-12-03): the tool reads `GameOver.slnx` with transitive packages (137 packages). `dotnet restore GameOver.slnx` works on Linux without `EnableWindowsTargeting`, and the package set equals the one on Windows. Packages with a license file are classified from the file text (Mediator as MIT, `Avalonia.Angle.Windows.Natives` as BSD-3-Clause); only `Fare` 2.1.1 (transitive through AutoFixture, dead license URL) needs an override. An override applies only to its exact version. `-o Table` prints no error text, so the check uses `-o Markdown -err`. One run takes about 17 s.
- Known gaps (ADR-0011): the tool does not read `.config/dotnet-tools.json`, and it does not see runtime packs fetched as `PackageDownload` (today the web panel's `Microsoft.NETCore.App.Runtime.Mono.browser-wasm`, .NET runtime, MIT; found in the branch review). Both are checked by hand when added. npm is added with the first `package.json`.
- Verified on pull request #8: first run green ([run](https://github.com/CoffeeNova/game-over/actions/runs/47185231516)); a planted `GPL-2.0-only` override for `Fare` failed `Licenses` at `Check licenses` naming `Fare`, `List licenses` still ran, and the other jobs passed ([run](https://github.com/CoffeeNova/game-over/actions/runs/47186286281)); after the revert the run was green ([run](https://github.com/CoffeeNova/game-over/actions/runs/47186683133)). That Windows-only packages (`Avalonia.Win32`, `Avalonia.Angle.Windows.Natives`) are checked on Ubuntu rests on the spike (same package set on Linux) and the local listing; the job summary content was not inspected.
- `Licenses` is the slowest job (about 2 minutes: tool restore 22 s, because it also fetches `JetBrains.ReSharper.GlobalTools`; package restore 19 s; check and list 11 s each). Speeding it up is left for a separate change.

### E01-F04-S05 Container images
Milestone: M0 | Status: Done | Depends on: E01-F04-S01

Acceptance criteria:
- On pull requests and on main: the API image is built for `linux/amd64` and `linux/arm64`, runs as non-root, and uses a pinned base image digest. On main only, after a passing scan, it is pushed to GitHub Container Registry with commit SHA and `main` tags.
- An image vulnerability scan (OSI-licensed scanner) runs on both platforms; critical findings fail the workflow. Exceptions need an owner-approved entry with a reason in `build/vulnerability-ignores.yaml`.
- Dev compose runs the API image with `migrate` as a one-shot service before the API service starts (moved from E01-F03-S02); the `api` service runs the image under the `api` profile.

Notes:
- Multi-stage [`deploy/docker/api.Dockerfile`](../../../deploy/docker/api.Dockerfile) (owner decisions: a Dockerfile over SDK container publishing, so compose builds the current branch; all Dockerfiles in `deploy/docker/`). The SDK stage runs on the build platform and publishes with `-a $TARGETARCH`, so arm64 needs no emulation. Runtime `aspnet:11.0-resolute-chiseled-extra` (no shell; `-extra` adds ICU and tzdata, which the host needs without invariant globalization and for family time zones), user `app` (UID 1654). Both base images pinned by multi-arch index digest.
- The build stage copies `.editorconfig`: without it the build fails with CA1707 on migrations, because `generated_code` for them lives there. The per-Dockerfile ignore file `api.Dockerfile.dockerignore` is used by BuildKit (no host `bin/Debug` in the build stage).
- Workflow `.github/workflows/images.yml` (`name: Images`): job `Build and scan API image` on pull requests and `main` (owner decision: scan before merge); job `Push API image` only on `main`, after the scan job, the only one with `packages: write`, built from the scan job's per-platform GitHub Actions cache (after a cache miss it rebuilds from the same pinned inputs, so the pushed image is equivalent, not byte-identical; pushing the scanned images by digest is a possible later change). The report steps use `continue-on-error`, so they never decide the outcome. Scanner Grype v0.122.1 through `anchore/scan-action` (owner decision over Trivy, whose action tags and binary were compromised in March 2026, [GHSA-69fq-xp46-6x23](https://github.com/aquasecurity/trivy/security/advisories/GHSA-69fq-xp46-6x23)). Fails on critical also without a fix; the job summary lists all findings.
- Ignore entries only with owner approval (owner decision, recorded in [deploy.md](../../../.agents/rules/deploy.md)). Grype's database updates on its own, so `main` can turn red without a code change (accepted by the owner).
- GHCR over Azure Container Registry: GHCR is free for public packages, ACR Basic costs about $5/month ([cost model](../../architecture/cost-model.md)).
- Local scan on 2026-12-03: both platforms 82 Medium findings (Ubuntu `openssl`, `libc6`, `icu`), no High or Critical.
- Dev compose: `migrate` runs on every `up`; `api` under the `api` profile on `127.0.0.1:5081` (no clash with `dotnet run` on 5080). Compose v2.24.7 `up --wait` returns while `migrate` still runs (a running container without a health check counts as ready), so the docs add `docker compose wait migrate`, which returns the exit code of `migrate`. Verified on a separate compose project: fresh database (all seven migrations), second run (nothing pending), `/health/ready` and `/health/live` 200 from the `api` container, memory about 32 MiB for `api`. A `migrate` run against an unreachable host ends with exit code 139 (unhandled exception in the host, existing behavior; non-zero as required by E01-F03-S02).
- A `healthcheck` command in the host (chiseled has no `curl`) and the weekly base image refresh are left to later stories.
- Verified on pull request #9: first run green, both scans passed, push skipped ([run](https://github.com/CoffeeNova/game-over/actions/runs/47207906123)); a planted `log4net` 2.0.8 (GHSA-2cwj-8chv-9pp9, Critical) failed both scan steps naming it, the report still ran, and `Push API image` was skipped ([run](https://github.com/CoffeeNova/game-over/actions/runs/47209662193)); after the revert the run was green ([run](https://github.com/CoffeeNova/game-over/actions/runs/47210355337)). The spec's planned plant `System.Text.Encodings.Web` 4.7.1 does not work: .NET 11 prunes framework-provided packages (NU1510), so it never reaches `deps.json`. The `log4net` plant also failed `Licenses` (license URL only), as expected for a throwaway commit. The build and scan job takes about 3 minutes.
- Open after merge: the first push on `main` (SHA and `main` tags, both platforms) and the GHCR package visibility (it may be created private; then the owner switches it to public once).

### E01-F04-S06 Code inspection in CI
Milestone: M0 | Status: Done | Depends on: E01-F04-S01, E01-F01-S04

Acceptance criteria:
- A GitHub Actions job runs `dotnet tool restore` and `dotnet test --project tests/GameOver.QualityTests/GameOver.QualityTests.csproj` ([ADR-0015](../../architecture/decisions/0015-code-inspection.md)); any warning or error fails the pull request and the report names rule, file, and line.
- The job runs on a clean Ubuntu runner without Rider or any IDE. If `inspectcode` does not work on Linux with the full solution, the job inspects `linux.slnf` and the Windows-only projects are inspected on a Windows runner; the outcome is recorded in ADR-0015.
- The `JetBrains.ReSharper.GlobalTools` NuGet cache is cached between runs; the job stays under 10 minutes.
- A planted violation on a throwaway branch proves the job fails (not merged).

Notes:
- The gate also works locally, so agents run it before finishing a story. This story only adds the CI wiring.
- The `Code inspection` job in `.github/workflows/ci.yml` runs on Ubuntu in parallel with the other jobs: checkout, .NET SDK from `global.json`, NuGet cache, `dotnet tool restore`, then the gate test. The test itself builds and inspects the solution and lists rule, file, and line in its failure message; no test code changed.
- Spike (2026-12-04, `mcr.microsoft.com/dotnet/sdk:11.0` container, SDK 11.0.100): the full `GameOver.slnx`, including the five `net11.0-windows` projects, builds and is inspected on Linux without `EnableWindowsTargeting` or a solution filter, so the `linux.slnf` plus Windows runner fallback is not needed. Planted namespace mismatches in `GameOver.Windows.Agent` and `GameOver.Host` were both reported as `CheckNamespace` with file and line. Local durations: 6 min 38 s with a cold NuGet cache, 2 min 37 s with a warm one. The NuGet cache was 2.7 GB, of which `jetbrains.resharper.globaltools` is 1.1 GB.
- The job has its own cache key (`nuget-inspection-<os>-<hash>`): the hash adds `.config/dotnet-tools.json` to the files of the other jobs' key, so a tool version bump writes a new cache entry (seeded through `restore-keys` from the previous one, so old packages stay in it), and the 1.1 GB tool stays out of the other jobs' caches.
- The `.razor` coverage check from ADR-0015 moved to E09-F01-S01, the first story with components (owner decision).
- Verified on pull request #10: first run green with a cold cache ([run](https://github.com/CoffeeNova/game-over/actions/runs/47319634672)); a planted namespace mismatch in `GameOver.Host` failed `Code inspection` with exactly one finding, `warning CheckNamespace src/server/host/GameOver.Host/PlantedInspection.cs:1`, while the other jobs passed ([run](https://github.com/CoffeeNova/game-over/actions/runs/47321535585)); after the revert the run was green ([run](https://github.com/CoffeeNova/game-over/actions/runs/47322284068)).
- Runner durations: cold cache 1 min 58 s (tool restore 15 s, gate 89 s, cache save 8 s); warm cache 2 min 23 s and 2 min 27 s (cache restore 21 s, tool restore 5 s, gate 111 s). The saved cache is 1,363 MiB compressed. On the runner, restoring the cache is about as fast as downloading the packages from nuget.org, so the cache does not shorten the job today; it is kept because the acceptance criteria require it.

### E01-F04-S07 OpenAPI contract check
Milestone: M1 | Status: Done | Depends on: E01-F04-S01, E01-F01-S02

The API is the contract between backend and frontend ([ADR-0017](../../architecture/decisions/0017-independent-web-panel.md)).

Acceptance criteria:
- The API generates its OpenAPI document at build time with `Microsoft.AspNetCore.OpenApi`; the document is committed (for example `src/server/host/openapi/v1.json`).
- A CI job fails when the committed document differs from the generated one, naming the difference.
- The same job fails on a breaking change against the document on `main` (removed endpoint, removed or renamed field, new required request field, changed type) and passes additive changes; a planted breaking change on a throwaway branch proves it.
- The breaking-change tool is OSI-licensed and on the allowlist ([ADR-0011](../../architecture/decisions/0011-license-agpl.md)); an intended breaking change needs `/api/v2` or an owner-approved exception recorded in the pull request.

Notes:
- Tool choice (for example oasdiff, license to be checked) is part of the story.
- Every build of `GameOver.Host` writes `src/server/host/openapi/gameover-api-v1.json` (`Microsoft.AspNetCore.OpenApi` and `Microsoft.Extensions.ApiDescription.Server` 11.0.0, MIT). The workflow `.github/workflows/api-contract.yml` (job `API contract`) builds the host, fails when `src/server/host/openapi/` differs from the build output (diff in the log), and on pull requests runs `build/check-openapi-breaking.sh` with oasdiff v1.41.0 (Apache-2.0, pinned binary checked by SHA-256, recorded in ADR-0011) against the document on the PR's base branch, with the oasdiff changelog in the job summary.
- Owner decisions: the document covers only `/api/v1` (OpenIddict, health checks, and SignalR hubs stay out); file name `gameover-api-v1.json`; the document is never served at runtime (no `MapOpenApi`); an approved breaking change is marked with the label `api-breaking-approved`, which only users with triage or write access can set.
- SignalR hubs are not covered: OpenAPI cannot describe hub methods. A hub contract check needs another tool and has no backlog item yet.
- Spike (2026-12-04, SDK 11.0.100): .NET 11 emits OpenAPI 3.2, which oasdiff reads. The generator starts the host without environment variables, so the host adds a placeholder connection string only when the entry assembly is `GetDocument.Insider`; the production `DatabaseOptions` check is unchanged. The cross-architecture image publish cannot run the generator, so `api.Dockerfile` passes `-p:OpenApiGenerateDocuments=false`. oasdiff rates the removal of an optional response field as `info`; `build/openapi-severity-levels.txt` raises it to `error`, so every removed field fails. The generator target is incremental on the host assembly only, so the host deletes its cache before each generation; generation adds about 1 to 2 s to an incremental `server.slnf` build.
- Verified on pull request #11 and throwaway pull requests #12 and #13 into a throwaway branch with a probe endpoint `GET /api/v1/contract-probe` (closed, branches deleted):
  - #11: `API contract` green, summary "No OpenAPI document on origin/main; nothing to compare." ([run](https://github.com/CoffeeNova/game-over/actions/runs/47512956526)); `CI` and `Images` green.
  - #12 removed the response field `count`: failed with `response-required-property-removed` naming `count` ([run](https://github.com/CoffeeNova/game-over/actions/runs/47513314225)); adding the label started a new run that passed with "Breaking changes approved with the label api-breaking-approved." ([run](https://github.com/CoffeeNova/game-over/actions/runs/47513422556)); removing it failed again ([run](https://github.com/CoffeeNova/game-over/actions/runs/47513514867)).
  - #13 added an optional response field `note`: green, "No breaking changes." ([run](https://github.com/CoffeeNova/game-over/actions/runs/47513379384)); a hand edit of the document then failed the freshness step with the diff in the log ([run](https://github.com/CoffeeNova/game-over/actions/runs/47513479476)).
  - Job duration 29 to 48 s.
- Adding or removing the label starts a new run by itself; no manual rerun is needed.
- Owner action after merge: add `API contract` to the required status checks of the `Protect main` ruleset.

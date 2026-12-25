# AGENTS.md

Entry point for AI agents in this repository. Read this file first, then follow the links.

## Project

Game Over (code name `GameOver`): a free parental-control product that joins parents' and children's devices into a family group. MVP: screen time control on Windows 11 per Windows user account, managed by parents through a cloud backend and a web panel.

## Read before working

1. `.agents/project-context.md`: system summary, key decisions, glossary.
2. `.agents/workflow.md`: how to pick up work, definition of done, documentation duties.
3. `.agents/rules/*.md`: scoped coding rules. Load every rule file whose `paths` matches files you touch. Before writing or editing any `.cs` or `.razor` file, read `.agents/rules/csharp.md` and `.agents/rules/csharp-style.md`. OpenCode loads a rule file automatically when a session reads or edits a file matching its `globs`, through the [opencode-rules](https://github.com/frap129/opencode-rules) plugin configured in `opencode.json` (OpenCode installs it on first start, no setup per machine); other agents (GitHub Copilot) must read them as described here. Every rule file has both fields with the same globs: `paths` (one comma-separated string, read by Claude Code and Copilot) and `globs` (a YAML list, read by the plugin). Change them together: a rule file without `globs` is loaded into every OpenCode session. Put only rule files into `.agents/rules/`, since the plugin loads every `.md` file there.
4. `docs/architecture/overview.md`: architecture source of truth. ADRs in `docs/architecture/decisions/`.
5. `docs/backlog/`: epics, features, stories. Work only on items that exist there.

## Hard rules

- All code, comments, and documentation in English.
- Never use em-dashes. Never hard-wrap Markdown paragraphs.
- Specs and plans under `docs/superpowers/` are temporary working documents that will be removed or archived. Nothing outside that folder (code comments, ADRs, backlog, architecture docs, rules, skills, Dockerfiles, workflows) may link to or mention them. Put every lasting decision, rationale, and note into an ADR, the architecture docs, or the backlog story itself.
- Follow `.editorconfig` for formatting. It wins over surrounding code.
- Hosting budget is $20/month for all Game Over resources (dev and prod together). Never add a paid resource or cloud-proprietary runtime service without owner approval, an ADR, and an update to `docs/architecture/cost-model.md`.
- Every server-side component runs in a container and must stay portable between clouds.
- Domain logic lives in backend code, not in the database.
- Modules never access another module's tables or internals.
- Security-sensitive code (auth, tokens, authorization scope, IPC, anti-tamper, crypto, PIN handling) requires tests, including negative and cross-family tests.
- The repository is public, licensed AGPL-3.0-or-later ([ADR-0011](docs/architecture/decisions/0011-license-agpl.md)). Use only dependencies (NuGet, npm, container base images, anything shipped in an artifact) under licenses on the ADR-0011 allowlist. Never GPL-2.0-only, MS-RL, SSPL, BSL, non-commercial, source-available, or commercial components (for example Avalonia XPF, Plus, Pro). Check the license before adding a dependency; CI enforces `build/license-allowlist.json`.
- Never commit secrets, keys, connection strings, or personal data. Never log personal data. Assume everything in the repository is read by the public, including children looking for bypasses: security must never depend on secrecy of the code.
- Do not collect new kinds of data about children without updating `docs/architecture/security-and-privacy.md` and getting owner approval.
- Architecture changes require a new or updated ADR.
- Do not change or weaken the architecture tests in `src/tests/fitness/GameOver.ArchitectureTests/` without a new or updated ADR. When one fails, fix the code.
- Before finishing any story that touches code, run the inspection gate `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj` from `src/` ([ADR-0015](docs/architecture/decisions/0015-code-inspection.md)). It must report no warnings or errors. Do not weaken it or its rule severities without an ADR.
- Do not commit unless the owner asks or you work in a dedicated worktree.

## Repository layout

```
AGENTS.md          this file
opencode.json      OpenCode config: opencode-rules plugin for .agents/rules/*.md
.agents/           AI agent docs and scoped rules
docs/              project documentation (architecture, product, backlog, operations)
src/               .NET workspace: GameOver.slnx, *.slnf, global.json, nuget.config, MSBuild props, .editorconfig
src/server/        API host and modules
src/web/           Blazor WebAssembly parent panel and its host (BFF)
src/windows/       Windows service, agent, installer
src/shared/        contracts, policy engine, theme tokens
src/tests/         tests by category, projects flat inside: unit/, integration/, e2e/, fitness/ (architecture, inspection)
deploy/            Bicep, PostgreSQL compose for the VM, Dockerfiles, dev compose
build/             CI and build scripts
bruno/             Bruno API collection for manual calls
```

## Commands

Run every `dotnet` command from `src/` ([ADR-0021](docs/architecture/decisions/0021-repository-layout.md)): `global.json` and the test runner setting apply only there. Prerequisites: the .NET SDK pinned in `src/global.json` and Docker (integration tests). Folders are lowercase (kebab-case for several words) except namespace folders inside a project; throwaway spikes go into the git-ignored `.scratch/`.

Restore local tools (CSharpier, InspectCode, dotnet-ef) once per clone:

```
dotnet tool restore
```

Build:

```
dotnet build server.slnf      # server and shared: the fast backend loop
dotnet build web.slnf         # web panel and panel host
dotnet build linux.slnf       # everything that builds on Linux
dotnet build GameOver.slnx    # everything, Windows only
```

Test (integration tests need Docker):

```
dotnet test --solution server.slnf
dotnet test --solution web.slnf
dotnet test --solution linux.slnf
dotnet test --solution windows.slnf    # Windows only
dotnet test --project tests/e2e/GameOver.Server.E2ETests/GameOver.Server.E2ETests.csproj -e E2E_RUN=true    # needs the dev stack for itself, see local development
dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj
dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj    # inspection gate, one to two minutes
```

Format:

```
dotnet csharpier format .    # format
dotnet csharpier check .     # verify, as CI does
```

Running things locally: read only the guide the task needs. Dev stack, identity provider, API, panel host, migrations, server e2e tests: [server-development.md](docs/operations/server-development.md). Windows service: [windows-service.md](docs/operations/windows-service.md). Windows test VM: [windows-test-vm.md](docs/operations/windows-test-vm.md). License check and Docker on Windows: [local-development.md](docs/operations/local-development.md).

Calling the API (Bruno collection and CLI): read [docs/operations/api-requests.md](docs/operations/api-requests.md).

Testing a server feature by hand: use the skill [manual-test](.agents/skills/manual-test/SKILL.md).

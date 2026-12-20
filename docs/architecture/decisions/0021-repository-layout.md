# ADR-0021: Repository layout

Status: Accepted

## Context

The repository root held 14 tracked files and 11 folders: the solution, three solution filters, MSBuild props, `global.json`, `nuget.config`, formatter and editor settings, a top-level `tests/` folder that mirrored `src/`, and throwaway spike code in `spikes/`. The owner wants a clean root that shows only repository-wide files, and a test layout that is easy to navigate by test kind. The project is early, so moving paths now is cheaper than later.

## Decision

- `src/` is the .NET workspace. It holds `GameOver.slnx`, `server.slnf`, `linux.slnf`, `windows.slnf`, `Directory.Build.props`, `Directory.Packages.props`, `global.json`, `nuget.config`, `.editorconfig`, `.csharpierrc`, and `.config/dotnet-tools.json`.
- Every `dotnet` command (build, test, tool restore, csharpier, ef, run) runs with `src/` as the working directory. The SDK finds `global.json` from the working directory upward ([global.json overview](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json)), and `global.json` also selects the Microsoft.Testing.Platform runner that `dotnet test --project/--solution` needs. CI sets `working-directory: src`.
- The root keeps only repository-wide files and folders: `.agents/`, `.github/`, `.vscode/`, `bruno/`, `build/`, `deploy/`, `docs/`, `src/`, `.gitattributes`, `.gitignore`, `AGENTS.md`, `CONTRIBUTING.md`, `LICENSE`, `README.md`, `opencode.json`. `.gitattributes` and `.gitignore` stay in the root because git applies them only to their own folder and below, and they cover `build/`, `deploy/`, `.github/`, and `.scratch/`.
- Folder names are lowercase, kebab-case for several words (`server/building-blocks/`, `server/modules/audit-log/`). Folders inside a project keep their names: they are namespace folders (PascalCase, checked by the `CheckNamespace` inspection), `Properties/` (fixed SDK convention for `launchSettings.json`), or already lowercase (`wwwroot/`, `build/`). A module folder is the kebab-case of the module name in the project name; the architecture tests check this ([ADR-0014](0014-clean-architecture-modules.md), Enforcement).
- Tests live in `src/tests/<category>/`, with the projects flat inside their category: `unit/`, `integration/`, `e2e/` (created with the first e2e test), and `fitness/` (architecture tests and the code inspection gate: automated checks of the code base itself, "architecture fitness functions"). Project names stay unique (`GameOver.<Area>.<Kind>Tests`), so no further nesting is needed.
- Spikes and experiments go into the git-ignored `.scratch/` folder. Only their findings are committed (in an ADR or a story's notes). The former `spikes/openiddict/` is reachable at commit `faa2a9a`.

## Consequences

- Running `dotnet` from the repository root silently uses the newest installed SDK and the VSTest runner. All documented commands say "from `src/`".
- `.editorconfig` settings no longer reach files outside `src/` (YAML in `.github/`, Bicep in `deploy/`, Markdown in `docs/`). No CI check depends on them; editors fall back to their defaults there.
- C# file-based scripts live with their purpose: CI and build scripts in `build/scripts/`, local compose setup scripts in `deploy/compose/scripts/`, local Windows client install scripts in `deploy/windows/`. They run from `src/` and point `RestoreConfigFile` to `src/nuget.config` ([deploy.md](../../../.agents/rules/deploy.md)).
- Agent rule scopes for tests are path globs on project names (`src/tests/*/GameOver.Windows.*/**`). Server test projects have no common prefix, so `backend.md` lists one glob per module; a new module adds its glob.
- The OpenAPI breaking-change check compares the document at the same path on the base branch. On the pull request that moves it there is nothing to compare, so that one run passes without a comparison.

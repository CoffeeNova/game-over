# ADR-0009: Design tokens as the single theme source

Status: Accepted

## Context

The MVP requires an easily changeable UI design that can be switched at runtime. There are two UI technologies (Blazor for the web, Avalonia for the agent).

## Decision

- Themes are JSON files of design tokens in `/src/Shared/Theming/themes/` (colors, typography, spacing, radii, elevation, asset references).
- A build step generates CSS custom properties for the web panel and Avalonia resource dictionaries for the agent.
- UI code uses only tokens, never literal colors or sizes (enforced by review and, where feasible, analyzers or lint rules).
- Runtime switch: web swaps the active CSS variable set; Avalonia swaps the merged resource dictionary.
- MVP ships with light, dark, and one child-friendly theme. Parents choose a theme for the panel; children can choose a theme in the agent.

### Implementation (E10-F01-S01)

Details for builders: [theming.md](../theming.md). Design: [2026-12-05-theme-tokens-design.md](../../superpowers/specs/2026-12-05-theme-tokens-design.md).

- **Generator.** `GameOver.Shared.Theming` is a `net11.0` console application without packages. Consumers reference it with `ReferenceOutputAssembly="false"`, `Private="false"`, and `GlobalPropertiesToRemove="RuntimeIdentifier;SelfContained"` (built first as a plain tool, never shipped) and import `build/GameOver.Shared.Theming.targets`, which runs it during the build, incrementally. The panel gets `themes/<id>.css` as a static web asset; the agent gets `Themes/<id>.axaml` as an Avalonia resource, so Avalonia's XAML compiler also checks the output. `ShouldBeValidatedAsExecutableReference=false` on the generator lets the self-contained WebAssembly panel reference it (NETSDK1150).
- **Catalog in C#.** The token catalog in code is the single source of truth. The generator validates themes itself on `System.Text.Json` and reports every problem as an MSBuild error, which fails the build. The JSON schema for editors is generated from the catalog; a test keeps the committed schema in sync. The validator is a library API returning a union, so server-delivered themes (E10-F05) can reuse it at runtime.
- **Snapshot tests.** Committed expected files compared byte for byte, refreshed with `UPDATE_SNAPSHOTS=1`; no snapshot library.
- **Not yet.** Asset references are added when a screen needs one. A check for literal colors in UI code is not implemented yet.

Alternatives rejected in E10-F01-S01:

- Committed generated files checked by a test (as the OpenAPI document): simpler, but an invalid theme fails tests, not the build.
- A file-based app in `build/scripts` run from MSBuild: nested `dotnet run` on every build, and tests cannot reference its code.
- A Roslyn source generator: can emit only C#, not CSS.
- JSON schema as the source of truth with a validation library: new dependency, type knowledge duplicated in C#, weaker error messages.
- Verify.NUnit for snapshots: new dependency for a few files.

## Alternatives

- Separate theme systems per client: drift between clients.
- Server-delivered themes from day one: more moving parts; the format allows it later.

## Consequences

- New themes are data, not code.
- A token naming scheme must be designed up front ([theming.md](../theming.md)).
- Adding a token means changing the catalog and every theme, then refreshing the schema and snapshots.

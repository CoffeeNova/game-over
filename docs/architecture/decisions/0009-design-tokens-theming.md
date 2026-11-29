# ADR-0009: Design tokens as the single theme source

Status: Proposed

## Context

The MVP requires an easily changeable UI design that can be switched at runtime. There are two UI technologies (Blazor for the web, Avalonia for the agent).

## Decision

- Themes are JSON files of design tokens in `/src/Shared/Theming/themes/` (colors, typography, spacing, radii, elevation, asset references).
- A build step generates CSS custom properties for the web panel and Avalonia resource dictionaries for the agent.
- UI code uses only tokens, never literal colors or sizes (enforced by review and, where feasible, analyzers or lint rules).
- Runtime switch: web swaps the active CSS variable set; Avalonia swaps the merged resource dictionary.
- MVP ships with light, dark, and one child-friendly theme. Parents choose a theme for the panel; children can choose a theme in the agent.

## Alternatives

- Separate theme systems per client: drift between clients.
- Server-delivered themes from day one: more moving parts; the format allows it later.

## Consequences

- New themes are data, not code.
- A token naming scheme must be designed up front.

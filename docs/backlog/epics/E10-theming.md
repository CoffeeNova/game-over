# E10 Theming

Goal: the design is easy to change and the theme switches at runtime in both clients.

Architecture: [ADR-0009](../../architecture/decisions/0009-design-tokens-theming.md).

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E10-F01 | Token schema and generator | Token naming scheme, JSON schema, generator for CSS custom properties and Avalonia resource dictionaries, CI check for literal colors | MVP | Must | E01-F01 |
| E10-F02 | Web runtime switch | Switch theme without reload, persisted per parent | MVP | Must | E10-F01 |
| E10-F03 | Avalonia runtime switch | Swap resource dictionaries at runtime, persisted per Windows account | MVP | Must | E10-F01 |
| E10-F04 | Initial themes | Light, dark, and one child-friendly theme | MVP | Must | E10-F02, E10-F03 |
| E10-F05 | Server-delivered themes | Download new themes without a client release | Post-MVP | Could | E10-F04 |

## Stories

### E10-F01-S01 Token schema and generator
Milestone: M1 | Status: Done | Depends on: E01-F01-S03

Started in M1 so that no UI is ever written with literal colors.

Acceptance criteria:
- Token naming scheme documented in `docs/architecture/theming.md` (semantic tokens such as `color.surface`, `color.on-surface`, `color.accent`, `radius.md`, `space.2`, `font.body`), JSON schema, and one complete light theme.
- A build step generates a CSS file with custom properties and an Avalonia resource dictionary from each theme; output is deterministic (snapshot tests).
- Invalid theme files (missing or extra tokens, wrong types) fail the build.

Notes: runtime switching and further themes are M2 (E10-F02 to E10-F04).

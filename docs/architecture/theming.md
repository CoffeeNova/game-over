# Theming

How themes are defined and turned into CSS for the web panel and Avalonia resources for the agent. Decision: [ADR-0009](decisions/0009-design-tokens-theming.md).

## Overview

- A theme is a JSON file of design tokens in `src/shared/theming/themes/<id>.json`. The theme ID is the file name: lowercase letters, digits, and hyphens, starting with a letter.
- The token catalog (`TokenCatalog` in `GameOver.Shared.Theming`) is the single source of truth for token names and types. Every theme defines exactly the catalog tokens, no more and no fewer.
- `GameOver.Shared.Theming` is a console generator. The panel, the API host, and the agent run it during `dotnet build`. An invalid theme fails the build.
- UI code uses only tokens, never literal colors or sizes.

## Naming scheme

- Names describe a role, not an appearance: `color.surface`, not `color.white`. A dark theme keeps the same names with different values.
- Lowercase, dot-separated segments, hyphens inside a segment: `color.on-surface`, `font.body.line-height`.
- `on-<role>` is the color for text and icons drawn on top of `<role>`.
- Scales use numbers (`space.1` to `space.7`, `elevation.1`) or sizes (`radius.sm`, `radius.md`).

| Token name | CSS custom property | Avalonia resource key |
|---|---|---|
| `color.on-surface` | `--color-on-surface` | `ColorOnSurface`, `ColorOnSurfaceBrush` |
| `space.2` | `--space-2` | `Space2`, `Space2Thickness` |
| `font.body.line-height` | `--font-body-line-height` | `FontBodyLineHeight`, `FontBodyLineHeightThickness` |

## Token catalog

| Group | Tokens | Type |
|---|---|---|
| Color | `color.background`, `color.on-background`, `color.surface`, `color.on-surface`, `color.surface-variant`, `color.on-surface-variant`, `color.accent`, `color.on-accent`, `color.success`, `color.on-success`, `color.warning`, `color.on-warning`, `color.danger`, `color.on-danger`, `color.outline`, `color.focus`, `color.scrim` | Color |
| Space | `space.1` to `space.7` | Dimension |
| Radius | `radius.sm`, `radius.md`, `radius.lg`, `radius.full` | Radius |
| Font family | `font.family.base` | FontFamily |
| Font roles | `font.<role>.size`, `font.<role>.weight`, `font.<role>.line-height` for roles `body`, `label`, `title`, `display` | Dimension, FontWeight, Dimension |
| Elevation | `elevation.1`, `elevation.2` | Shadow |

The code in `TokenCatalog.cs` wins if this table and the code disagree.

## Types

| Type | JSON value | CSS | Avalonia |
|---|---|---|---|
| Color | `"#RRGGBB"` or `"#RRGGBBAA"` | `#RRGGBB`, or `#RRGGBBAA` when not opaque | `Color` and `SolidColorBrush` (`<Key>Brush`), written `#AARRGGBB` |
| Dimension | number of pixels, zero or more | `<n>px` | `x:Double` and uniform `Thickness` (`<Key>Thickness`) |
| Radius | number of pixels, zero or more | `<n>px` | `CornerRadius` |
| FontFamily | array of family names; the last entry may be `sans-serif`, `serif`, `monospace`, or `system-ui` | quoted names, generic family unquoted | `FontFamily` with the names; the generic family is dropped and Avalonia falls back to its default font |
| FontWeight | 100, 200, ..., 900 | number | `FontWeight` name (`Normal`, `SemiBold`, ...) |
| Shadow | `{ "x", "y", "blur", "spread", "color" }`; blur zero or more | `box-shadow` value | `BoxShadows` |

Font names may not contain `"`, `,`, `;`, `{`, `}`, `<`, `>`, `&`, `\`, or control characters. Only system fonts are used; nothing is bundled.

## Theme file

```json
{
  "$schema": "theme.schema.json",
  "tokens": {
    "color.surface": "#FFFFFF",
    "space.2": 8
  }
}
```

- Only `$schema` and `tokens` are allowed at the top level. Comments, trailing commas, and duplicate keys are errors.
- `theme.schema.json` gives editors completion and highlighting. It is generated from the catalog; do not edit it.

## Generated output

| Consumer | Output | How to use it |
|---|---|---|
| Web panel | static web asset `themes/<id>.css`, rules scoped to `[data-theme="<id>"]` | link the file and set `data-theme` on an ancestor element; use `var(--color-surface)` |
| API host (server-rendered Identity pages) | static web asset `themes/light.css`, served by `GameOver.Host` through `MapStaticAssets()` at `/themes/light.css` | the page links the file and sets `data-theme="light"` on `<html>`; module code never references `GameOver.Shared.Theming` ([ADR-0023](decisions/0023-identity-pages-on-api.md)) |
| Agent | `avares://GameOver.Windows.Agent/Themes/<id>.axaml`, a `ResourceDictionary` | merge the dictionary; use `{DynamicResource ColorSurfaceBrush}` |

Output is deterministic: catalog order, invariant culture, LF line endings, UTF-8 without BOM, no timestamps. Wiring a theme into screens and switching at runtime are E10-F02 and E10-F03.

## Build integration

A project opts in by referencing the generator and importing its targets:

```xml
<PropertyGroup>
  <GenerateThemeCss>true</GenerateThemeCss>      <!-- or GenerateThemeAxaml -->
</PropertyGroup>
<ItemGroup>
  <ProjectReference
    Include="...\GameOver.Shared.Theming.csproj"
    ReferenceOutputAssembly="false"
    Private="false"
    GlobalPropertiesToRemove="RuntimeIdentifier;SelfContained"
  />
</ItemGroup>
<Import Project="...\GameOver.Shared.Theming\build\GameOver.Shared.Theming.targets" />
```

- The targets give the generated file `ContentRoot` and `RelativePath` metadata, so a host that runs from its build output (not only a published one) serves it. `GameOver.Host` uses this setup with `GenerateThemeCss`.
- The reference only builds the generator first, as a plain `net11.0` tool even in runtime-specific builds and publishes. `Private="false"` keeps its files out of the consumer's output; it is never shipped.
- The generator runs again only when a theme or the generator changes. Theme files are also inputs of the IDE up-to-date check and `dotnet watch`.
- IDE design-time builds skip generation until the generator has been built once.
- Errors appear in the build output as `<file>: error THEMEnnn: <token>: <message>`.

## Error codes

| Code | Meaning |
|---|---|
| THEME000 | Generator called with wrong arguments |
| THEME001 | Invalid JSON (including comments and trailing commas) |
| THEME002 | Wrong top-level structure: missing `tokens` object or unknown property |
| THEME003 | Catalog token missing from the theme |
| THEME004 | Token not in the catalog |
| THEME005 | Wrong JSON type for the token |
| THEME006 | Invalid value (bad hex, negative size, unknown weight, unsafe font name, malformed shadow) |
| THEME007 | Duplicate key |
| THEME008 | Invalid theme ID (file name) |

## Changing tokens and themes

Add or change a token:

1. Edit `TokenCatalog.cs`.
2. Add the token to every file in `src/shared/theming/themes/`.
3. From `src/`, run `dotnet test --project tests/unit/GameOver.Shared.Theming.UnitTests/GameOver.Shared.Theming.UnitTests.csproj` with `UPDATE_SNAPSHOTS=1`. It rewrites `theme.schema.json` and the snapshots in `Snapshots/`.
4. Review the diff of the schema and the snapshots, then run the tests again without the variable.

Add a theme: copy `light.json` to `<id>.json` and change the values. The unit tests validate every theme file in the folder, and the next build generates its output.

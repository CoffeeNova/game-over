# E10-F01-S01 Token schema and generator: design

Story: [E10-F01-S01](../../backlog/epics/E10-theming.md). Architecture: [ADR-0009](../../architecture/decisions/0009-design-tokens-theming.md).

## Intent

Both clients (Blazor WebAssembly panel, Avalonia agent) take every color and size from one set of theme files, so no UI is ever written with literal colors or sizes and new themes are data, not code. This story fixes the token vocabulary, the theme file format, and a build step that turns each theme into a CSS file and an Avalonia resource dictionary. A broken theme must never reach a running UI silently.

## Goals

- A token catalog (names, types) and naming scheme, documented in `docs/architecture/theming.md`.
- A JSON schema for theme files and one complete light theme.
- `dotnet build` of the panel and the agent generates CSS and an Avalonia resource dictionary from every theme. Output is deterministic and covered by snapshot tests.
- A theme with a missing token, an extra token, or a value of the wrong type fails the build with a clear message.

## Non-goals

- Runtime theme switching and persistence (E10-F02, E10-F03).
- Dark and child themes (E10-F04).
- Wiring the theme into any screen: the generated files are produced and packaged, not yet used by `index.html` or `App.axaml`.
- CI check for literal colors in UI code (listed in the E10-F01 feature row, not in this story's acceptance criteria).
- Asset references (illustrations) from ADR-0009: added when a screen needs one.

## Anti-goals

- A generator that ships into the browser or the agent as runtime code.
- New third-party dependencies (validation or snapshot libraries).
- Changes to the architecture tests or a new project kind.

## Constraints

- `.editorconfig`, `csharp.md`, `csharp-style.md`, `backend.md` (Shared is in its scope), ADR-0014 classifier: Shared projects must be `src/Shared/<Name>/GameOver.Shared.<Name>`.
- Must build on Linux (`linux.slnf`, CI Ubuntu job) and Windows; the agent is built only in `windows.slnf`.
- Inspection gate and CSharpier must stay clean.

## Approaches considered

| Approach | Trade-off | Decision |
|---|---|---|
| `GameOver.Shared.Theming` becomes a console generator; Panel and Agent run it from an imported `.targets` file before compile | Invalid theme fails the build as the story demands; no new project or package; needs MSBuild glue and an Exe project reference | **Chosen by the owner** |
| Commit generated files, test compares them (OpenAPI style) | Simplest, output visible in review; invalid theme fails tests, not the build | Rejected: misses the acceptance criterion as written |
| File-based app in `build/scripts` run via `dotnet run` from MSBuild | No project change; nested build on every build, code not referenceable by tests | Rejected |
| Roslyn source generator | Can only emit C#, not CSS | Rejected |

Token validation:

| Approach | Decision |
|---|---|
| C# token catalog is the source of truth; own validator on `System.Text.Json`; JSON schema generated from the catalog, a test keeps the committed schema in sync | **Chosen by the owner** |
| JSON schema is the source of truth, validated by a library (JsonSchema.Net) | Rejected: new dependency, type knowledge duplicated in C#, weaker error messages |

Snapshot tests:

| Approach | Decision |
|---|---|
| Own expected files compared byte for byte, refreshed with `UPDATE_SNAPSHOTS=1` | **Chosen by the owner** |
| Verify.NUnit | Rejected: new dependency and convention, overkill for a few files |

## Decided design

### Project and files

- `src/Shared/Theming/GameOver.Shared.Theming/GameOver.Shared.Theming.csproj`: `OutputType=Exe`, `net11.0`, no package references. Contains the token catalog, theme loader and validator, CSS emitter, AXAML emitter, schema emitter, and a `Program` entry point.
- Theme files and schema at the ADR-0009 location: `src/Shared/Theming/themes/light.json`, `src/Shared/Theming/themes/theme.schema.json`. Theme ID is the file name without extension.
- A shared MSBuild file shipped from the Theming project folder (for example `src/Shared/Theming/GameOver.Shared.Theming/build/GameOver.Shared.Theming.targets`), imported explicitly by the Panel and Agent project files.

### Theme file format

```json
{
  "$schema": "theme.schema.json",
  "tokens": {
    "color.surface": "#FFFFFF",
    "radius.md": 8
  }
}
```

Flat token keys. `$schema` is allowed and ignored by the generator. Any other top-level property is an error.

### Token types

| Type | JSON value | CSS | Avalonia |
|---|---|---|---|
| Color | string `#RRGGBB` or `#RRGGBBAA` | `#RRGGBB` / `#RRGGBBAA` | `Color` plus `SolidColorBrush` with key suffix `Brush` |
| Dimension (space, size) | non-negative number | `<n>px` | `x:Double` plus uniform `Thickness` with key suffix `Thickness` (for `Margin`, `Padding`, `BorderThickness`) |
| Radius | non-negative number | `<n>px` | `CornerRadius` |
| Font family | non-empty array of family names; the last entry may be a CSS generic keyword (`sans-serif`, `serif`, `monospace`, `system-ui`) | names quoted, generic keyword unquoted, comma-separated | `FontFamily` with comma-separated names; generic keyword omitted (Avalonia falls back to its default font) |
| Font weight | integer 100..900 in steps of 100 | number | `FontWeight` |
| Shadow (`elevation.*`) | object `{ "x", "y", "blur", "spread", "color" }` | `box-shadow` value | `BoxShadows` |

Fonts are split into parts (`font.body.family`, `font.body.size`, `font.body.weight`), because Avalonia needs separate resources. The exact token list (colors, space scale, radii, font roles, elevation levels) is drafted in the plan and documented in `theming.md`; the owner reviews it with the plan.

### Naming

- Token names: lowercase, dot-separated segments, hyphens inside a segment (`color.on-surface`). Names describe role, not appearance (`surface`, not `white`).
- CSS: `--` plus the name with dots replaced by hyphens (`--color-on-surface`).
- Avalonia key: PascalCase of all segments (`ColorOnSurface`, `ColorOnSurfaceBrush`).

### Validation

The validator reports every problem in a theme, not only the first: missing tokens, unknown tokens, wrong JSON type, invalid format (bad hex, out-of-range weight, negative dimension), unknown top-level properties, invalid JSON. Validation is a library API returning a result value (union of the validated theme and an error list), so E10-F05 can reuse it at runtime. The CLI prints errors in MSBuild canonical format (`path: error THEME001: message`) and exits non-zero.

### Build integration

- Panel and Agent keep their `ProjectReference` to Theming with `ReferenceOutputAssembly="false"`, which builds the generator first without shipping its code.
- The imported `.targets` runs the generator before compile with `Inputs` (theme files, generator assembly) and `Outputs` (generated files), so it is skipped when nothing changed.
- Panel: CSS per theme into `obj/.../themes/<id>.css`, registered as a static web asset at `themes/<id>.css`.
- Agent: `Themes/<Id>.axaml` per theme into `obj/...`, registered as `AvaloniaResource` so Avalonia's XAML compiler validates it.
- CSS selector: `[data-theme="<id>"] { ... }`.
- The `.targets` file is generic: any project that imports it chooses which outputs it wants (CSS as static web asset, AXAML as Avalonia resource). E02-F02-S01 (server-rendered sign-in pages "styled with generated theme CSS") will import it from `GameOver.Host`, which the architecture tests already allow to reference Shared projects. Wiring the host is that story's work, not this one's.
- Fonts: system fonts only, nothing bundled.
- If the first spike shows that the Exe reference with `ReferenceOutputAssembly="false"` or picking up generated files from `obj/` does not work for Blazor WASM or Avalonia, the builder stops and reports to the owner instead of switching mechanism (workflow: conflicts go to the owner).

### Determinism

Tokens are written in catalog order, numbers with `InvariantCulture`, LF line endings, UTF-8 without BOM, trailing newline, no timestamps or tool versions.

### Tests (`GameOver.Shared.Theming.UnitTests`)

- Snapshot: CSS and AXAML for `light.json` equal committed files in `Snapshots/`; `UPDATE_SNAPSHOTS=1` rewrites them.
- Schema: generated schema equals the committed `themes/theme.schema.json`.
- Validation: one test per error kind (missing, extra, wrong type, bad hex, weight out of range, negative dimension, invalid JSON, unknown top-level property), and the light theme validates.
- Every theme in `themes/` validates (so new themes are covered automatically).
- Generator CLI: invalid theme gives non-zero exit code and MSBuild-format error.

### Documentation

- New `docs/architecture/theming.md`: naming scheme, token catalog, types, file format, generated output, how to add a token or a theme, how to update snapshots.
- ADR-0009: status Accepted, with the decisions above (generator, catalog in C#, generated schema, snapshot approach); ADR index updated.
- `overview.md` section 6.6: link to `theming.md`.
- `csharp-style.md` Tests: snapshot test convention (own expected files, `UPDATE_SNAPSHOTS=1`).
- Story status in `E10-theming.md`.

## Left to the builder

- Exact class names and folder layout inside the Theming project (following `csharp-style.md`).
- Exact MSBuild item names and the static web asset registration mechanism, confirmed by the first spike task (Exe reference with `ReferenceOutputAssembly=false` from Blazor WASM and Avalonia projects, generated files picked up from `obj/`).
- Error code numbering.
- First draft of the token list.

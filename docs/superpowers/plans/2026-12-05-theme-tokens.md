# E10-F01-S01 Theme tokens and generator Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A token catalog, a light theme, and a build step that turns every theme into CSS (panel) and an Avalonia resource dictionary (agent), failing the build on invalid themes.

**Architecture:** `GameOver.Shared.Theming` becomes a `net11.0` console generator with no packages. It holds the C# token catalog (source of truth), the theme loader and validator, and the CSS, AXAML, and JSON schema emitters. Panel and Agent import a shared `.targets` file that runs the generator after reference resolution and registers the output as a static web asset or an Avalonia resource.

**Tech Stack:** .NET 11 / C# 15, `System.Text.Json`, MSBuild, NUnit, Shouldly.

**Spec:** `docs/superpowers/specs/2026-12-05-theme-tokens-design.md` (approved). Story: `docs/backlog/epics/E10-theming.md` E10-F01-S01.

## Global Constraints

- Read `.agents/rules/csharp.md`, `csharp-style.md`, `backend.md` and `.editorconfig` before writing code. Indentation: C# and CSS 4 spaces; JSON, AXAML, csproj, targets 2 spaces.
- No new NuGet packages. No changes to `tests/GameOver.ArchitectureTests/`.
- All Theming types are `internal`; the test project gets `InternalsVisibleTo`. The validation error is a plain `sealed record` without `IError` (`IError` lives in the server building blocks, which Shared projects may not reference).
- Generated output: catalog order, `CultureInfo.InvariantCulture`, LF line endings, UTF-8 without BOM, trailing newline, no timestamps.
- Output file names are the lowercase theme ID (`light.css`, `light.axaml`). This replaces `<Id>.axaml` in the spec, because MSBuild cannot PascalCase item names.
- If Task 1 fails its pass criteria, stop and report to the owner. Do not switch mechanism.
- Commits: none unless the owner asks.
- Done means: `dotnet build linux.slnf`, `dotnet build GameOver.slnx` (Windows), all unit and architecture tests, `dotnet csharpier check .`, and the inspection gate (`dotnet test --project tests/GameOver.QualityTests/GameOver.QualityTests.csproj`) are clean.

## Review Focus

1. Alpha channel order: theme `#RRGGBBAA` must become Avalonia `#AARRGGBB`; CSS keeps `#RRGGBBAA`. Pinned in Task 4.
2. Non-English OS culture (`ru-RU` writes `8,5`): output must not change. Pinned in Tasks 3 and 4.
3. Duplicate keys in a theme file (`System.Text.Json` accepts them silently): must be an error. Pinned in Task 2.
4. Windows checkout with `core.autocrlf`: snapshot and schema byte comparisons must not fail. `.gitattributes` entries in Task 3.
5. Font family names that break CSS or XML (`"`, `,`, `;`, `{`, `}`, `<`, `>`, `&`): rejected by the validator. Pinned in Task 2.

## Token catalog (draft for owner review)

| Group | Tokens | Type | Light value |
|---|---|---|---|
| Color | `color.background` / `color.on-background` | Color | `#F7F8FA` / `#1B1D22` |
| | `color.surface` / `color.on-surface` | Color | `#FFFFFF` / `#1B1D22` |
| | `color.surface-variant` / `color.on-surface-variant` | Color | `#EEF0F4` / `#4A505C` |
| | `color.accent` / `color.on-accent` | Color | `#3B5BDB` / `#FFFFFF` |
| | `color.success` / `color.on-success` | Color | `#2B8A3E` / `#FFFFFF` |
| | `color.warning` / `color.on-warning` | Color | `#F59F00` / `#1B1D22` |
| | `color.danger` / `color.on-danger` | Color | `#C92A2A` / `#FFFFFF` |
| | `color.outline`, `color.focus`, `color.scrim` | Color | `#C9CED8`, `#4C6EF5`, `#1B1D22B3` |
| Space | `space.1` .. `space.7` | Dimension | 4, 8, 12, 16, 24, 32, 48 |
| Radius | `radius.sm`, `radius.md`, `radius.lg`, `radius.full` | Radius | 4, 8, 16, 9999 |
| Font | `font.family.base` | FontFamily | `["Segoe UI", "Roboto", "Helvetica Neue", "Arial", "sans-serif"]` |
| | `font.<role>.size` / `.weight` / `.line-height` for roles `body`, `label`, `title`, `display` | Dimension / FontWeight / Dimension | body 16/400/24, label 14/500/20, title 20/600/28, display 48/700/56 |
| Elevation | `elevation.1`, `elevation.2` | Shadow | `{0,1,3,0,#1B1D2226}`, `{0,4,12,0,#1B1D2233}` |

## Shared types (defined in Task 2, used everywhere)

Namespace `GameOver.Shared.Theming` plus subfolders by domain (`Tokens/`, `Themes/`, `Emitters/`, `Cli/`). Namespaces must match folders.

```csharp
internal enum TokenType { Color, Dimension, Radius, FontFamily, FontWeight, Shadow }
internal sealed record TokenDefinition(string Name, TokenType Type)
{
    public string CssName { get; }      // "--color-on-surface"
    public string ResourceKey { get; }  // "ColorOnSurface" (split on '.' and '-', PascalCase each segment)
}
internal static class TokenCatalog { public static IReadOnlyList<TokenDefinition> Tokens { get; } }

internal closed record TokenValue;
internal sealed record ColorValue(byte R, byte G, byte B, byte A) : TokenValue;
internal sealed record DimensionValue(double Pixels) : TokenValue;   // Dimension and Radius
internal sealed record FontFamilyValue(IReadOnlyList<string> Names, string? GenericFamily) : TokenValue;
internal sealed record FontWeightValue(int Weight) : TokenValue;
internal sealed record ShadowValue(double X, double Y, double Blur, double Spread, ColorValue Color) : TokenValue;

internal sealed record ThemeToken(TokenDefinition Definition, TokenValue Value);
internal sealed record Theme(string Id, IReadOnlyList<ThemeToken> Tokens);   // Tokens in catalog order
internal sealed record ThemeIssue(string Code, string? Token, string Message);
internal sealed record ThemeValidationError(IReadOnlyList<ThemeIssue> Issues);
internal union ThemeLoadResult(Theme, ThemeValidationError);

internal static class ThemeLoader { public static ThemeLoadResult Load(string themeId, string json); }
internal static class CssEmitter { public static string Emit(Theme theme); }
internal static class AxamlEmitter { public static string Emit(Theme theme); }
internal static class SchemaEmitter { public static string Emit(); }
internal static class GeneratorCommand { public static int Run(IReadOnlyList<string> args, TextWriter error); }
```

Issue codes: `THEME001` invalid JSON, `THEME002` unknown or missing top-level property, `THEME003` missing token, `THEME004` unknown token, `THEME005` wrong JSON type, `THEME006` invalid value, `THEME007` duplicate key, `THEME008` invalid theme ID.

---

### Task 1: Spike the build integration

Proves the mechanism before any real code. Keep what works; the stub generator is replaced in Task 6.

**Files:**
- Modify: `src/Shared/Theming/GameOver.Shared.Theming/GameOver.Shared.Theming.csproj` (`OutputType=Exe`, `InternalsVisibleTo` for `GameOver.Shared.Theming.UnitTests`)
- Create: `src/Shared/Theming/GameOver.Shared.Theming/Program.cs` (stub: for `--format css|axaml --out <dir> --themes <dir>`, writes one fixed file per `*.json` theme except `theme.schema.json`)
- Create: `src/Shared/Theming/GameOver.Shared.Theming/build/GameOver.Shared.Theming.targets`
- Create: `src/Shared/Theming/themes/light.json` (temporary `{ "tokens": {} }`)
- Modify: `src/Web/Panel/GameOver.Web.Panel/GameOver.Web.Panel.csproj`, `src/Windows/GameOver.Windows.Agent/GameOver.Windows.Agent.csproj` (Theming reference gets `ReferenceOutputAssembly="false"`; set `GenerateThemeCss` / `GenerateThemeAxaml` to `true`; `<Import>` the targets file)

**Interfaces:**
- Produces: the targets contract. Opt-in properties `GenerateThemeCss`, `GenerateThemeAxaml`. Generator path resolved with `<MSBuild Projects="...Theming.csproj" Targets="GetTargetPath">`; run as `"$(DOTNET_HOST_PATH)" "<dll>" --themes <dir> --format <css|axaml> --out $(IntermediateOutputPath)themes/`. Incremental target with `Inputs` = `themes/*.json` + generator dll, `Outputs` = one file per theme. A separate always-running target adds the items: CSS as static web asset served at `themes/<id>.css`; AXAML as `AvaloniaResource` with link `Themes/<id>.axaml`.

- [ ] **Step 1:** Implement the stub, targets, and project changes above. Pick the static web asset hook and the Avalonia resource hook that work on .NET 11 / Avalonia 12.2 and comment the choice in the targets file. If the SDK rejects the Exe reference (NETSDK1150/1151), try `ValidateExecutableReferencesMatchSelfContained=false` on the reference before stopping.
- [ ] **Step 2: Panel pass criterion.** Run `dotnet build src/Web/Panel/GameOver.Web.Panel/GameOver.Web.Panel.csproj` after deleting its `obj/` and `bin/`. Expected: build succeeds; `obj/**/staticwebassets.build.json` lists `themes/light.css`. Then `dotnet publish` it to the scratch folder: `wwwroot/themes/light.css` exists in the output.
- [ ] **Step 3: Agent pass criterion.** Clean `dotnet build src/Windows/GameOver.Windows.Agent/GameOver.Windows.Agent.csproj` succeeds with the stub emitting `<ResourceDictionary xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"><x:Double x:Key="Probe">1</x:Double></ResourceDictionary>`. Temporarily change the stub to emit `<NoSuchType x:Key="Probe" />`: the build must fail with an Avalonia XAML error. Revert.
- [ ] **Step 4: Incremental and failure criteria.** A second build logs the generate target as skipped. Touch `light.json`: it runs again. Temporarily make the stub write `light.json: error THEME001: probe` to stderr and exit 1: the Panel build fails and shows that error. Revert.
- [ ] **Step 5:** `dotnet build linux.slnf` and `dotnet test --project tests/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj` pass. If any criterion fails, stop and report to the owner.

### Task 2: Token catalog, value model, loader and validator

**Files:**
- Create: `Tokens/TokenType.cs`, `Tokens/TokenDefinition.cs`, `Tokens/TokenCatalog.cs`, `Tokens/TokenValue.cs` (hierarchy above), `Themes/Theme.cs`, `Themes/ThemeIssue.cs`, `Themes/ThemeLoadResult.cs`, `Themes/ThemeLoader.cs` under `src/Shared/Theming/GameOver.Shared.Theming/`
- Replace: `src/Shared/Theming/themes/light.json` with the full light theme from the catalog table, `"$schema": "theme.schema.json"`
- Test: `tests/Shared/Theming/GameOver.Shared.Theming.UnitTests/Tokens/TokenCatalogTests.cs`, `.../Themes/ThemeLoaderTests.cs`, `.../RepositoryPaths.cs` (walks up from `AppContext.BaseDirectory` to the folder holding `GameOver.slnx`)

**Interfaces:**
- Produces: all types in "Shared types". `ThemeLoader.Load` reports every issue, not only the first; on success the `Theme` lists tokens in catalog order with colors normalized.

- [ ] **Step 1: Write failing tests.**
  - `TokenCatalog_HasUniqueNames_WhenLoaded`, `TokenCatalog_HasUniqueResourceKeys_WhenLoaded`, `TokenCatalog_NamesMatchScheme_WhenLoaded` (regex `^[a-z][a-z0-9]*(-[a-z0-9]+)*(\.[a-z0-9]+(-[a-z0-9]+)*)+$`).
  - `ResourceKey_IsPascalCase_WhenNameHasHyphens`: `color.on-surface` gives `ColorOnSurface`; `font.body.line-height` gives `FontBodyLineHeight`; `space.2` gives `Space2`. `CssName`: `--color-on-surface`, `--font-body-line-height`.
  - `Load_ReturnsTheme_WhenThemeIsComplete` (built from the catalog with valid values); `Load_ReturnsThemesInCatalogOrder_WhenFileOrderDiffers`.
  - One test per issue, each asserting `result.Value.ShouldBeOfType<ThemeValidationError>()` and the code and token: missing token (`THEME003`), unknown token `color.acent` (`THEME004`), number given for a color (`THEME005`), `#12345` (`THEME006`), weight `450` and `1000` (`THEME006`), dimension `-1` (`THEME006`), malformed JSON (`THEME001`), top-level `"extra": 1` or missing `tokens` (`THEME002`), duplicate key `color.surface` (`THEME007`), theme ID `Light` or `my theme` (`THEME008`).
  - `Load_ReportsAllIssues_WhenSeveralTokensAreInvalid`: two bad tokens give two issues.
  - Font family: rejects an empty array, an empty name, names containing any of `" , ; { } < > &`, a generic keyword that is not last, a list with only a generic keyword. Accepts `["Segoe UI", "sans-serif"]` as `Names=["Segoe UI"], GenericFamily="sans-serif"`. Generic keywords: `sans-serif`, `serif`, `monospace`, `system-ui`.
  - Shadow: rejects a missing or extra key, negative `blur`, invalid `color`; accepts negative `x`, `y`, `spread`.
  - `Load_NormalizesColor_WhenHexIsLowercase`: `#ffffff` gives `ColorValue(255,255,255,255)`; `#1B1D22B3` gives `A=0xB3`.
  - `AllThemes_AreValid_WhenLoadedFromRepository`: every `src/Shared/Theming/themes/*.json` except `theme.schema.json` loads as `Theme` (NUnit `TestCaseSource`).
- [ ] **Step 2:** Run `dotnet test --project tests/Shared/Theming/GameOver.Shared.Theming.UnitTests/GameOver.Shared.Theming.UnitTests.csproj`. Expected: compile failure or FAIL.
- [ ] **Step 3:** Implement. Parse with `JsonDocument` (comments and trailing commas disallowed); detect duplicates while enumerating each object; `$schema` is the only top-level property besides `tokens`; colors match `^#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$`; dimensions are numbers `>= 0`; weights are integers 100 to 900 in steps of 100.
- [ ] **Step 4:** Run the tests. Expected: PASS.

### Task 3: CSS emitter and snapshot helper

**Files:**
- Create: `src/Shared/Theming/GameOver.Shared.Theming/Emitters/CssEmitter.cs`, `Emitters/NumberFormat.cs` (invariant `0.###`)
- Create: `tests/.../Snapshots/Snapshot.cs` with `public static void Match(string actual, string repositoryRelativePath)`: compares UTF-8 bytes; when `UPDATE_SNAPSHOTS=1`, writes the file and passes; a missing file fails with a message naming `UPDATE_SNAPSHOTS=1`.
- Create: `tests/.../Snapshots/light.css` (generated with `UPDATE_SNAPSHOTS=1`, then reviewed by hand against the token table)
- Test: `tests/.../Emitters/CssEmitterTests.cs`
- Modify: `.gitattributes`: add `tests/Shared/Theming/**/Snapshots/* text eol=lf` and `src/Shared/Theming/themes/*.json text eol=lf`

**Interfaces:**
- Produces: `CssEmitter.Emit(Theme) : string`, `Snapshot.Match(string, string)`, `NumberFormat.Format(double) : string`.

Output shape (4-space indent):
```css
/* Generated from themes/light.json by GameOver.Shared.Theming. Do not edit. */
[data-theme="light"] {
    --color-background: #F7F8FA;
    --color-scrim: #1B1D22B3;
    --space-2: 8px;
    --font-family-base: "Segoe UI", "Roboto", "Helvetica Neue", "Arial", sans-serif;
    --font-body-weight: 400;
    --elevation-1: 0px 1px 3px 0px #1B1D2226;
}
```
Colors are uppercase; alpha is written only when it is not `FF`.

- [ ] **Step 1: Failing tests.** `Emit_MatchesSnapshot_WhenThemeIsLight` (loads the repository `light.json`, `Snapshot.Match(css, "tests/Shared/Theming/GameOver.Shared.Theming.UnitTests/Snapshots/light.css")`). `Emit_UsesInvariantNumbers_WhenCurrentCultureIsRussian`: set `CultureInfo.CurrentCulture` to `ru-RU`, a theme with dimension `8.5` gives `8.5px`, then restore the culture. `Emit_UsesLfOnly_WhenCalled`: output contains no `\r` and ends with `\n`.
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement, generate the snapshot, review it.
- [ ] **Step 4:** Run. Expected: PASS.

### Task 4: AXAML emitter

**Files:**
- Create: `src/Shared/Theming/GameOver.Shared.Theming/Emitters/AxamlEmitter.cs`
- Create: `tests/.../Snapshots/light.axaml`
- Test: `tests/.../Emitters/AxamlEmitterTests.cs`

**Interfaces:**
- Consumes: `Snapshot.Match`, `NumberFormat.Format`. Produces: `AxamlEmitter.Emit(Theme) : string`.

Output shape (2-space indent, XML-escaped text):
```xml
<ResourceDictionary xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <!-- Generated from themes/light.json by GameOver.Shared.Theming. Do not edit. -->
  <Color x:Key="ColorScrim">#B31B1D22</Color>
  <SolidColorBrush x:Key="ColorScrimBrush" Color="#B31B1D22" />
  <x:Double x:Key="Space2">8</x:Double>
  <Thickness x:Key="Space2Thickness">8</Thickness>
  <CornerRadius x:Key="RadiusMd">8</CornerRadius>
  <FontFamily x:Key="FontFamilyBase">Segoe UI, Roboto, Helvetica Neue, Arial</FontFamily>
  <FontWeight x:Key="FontBodyWeight">Normal</FontWeight>
  <BoxShadows x:Key="Elevation1">0 1 3 0 #261B1D22</BoxShadows>
</ResourceDictionary>
```
Colors are always 8-digit `#AARRGGBB`. Weight names: 100 Thin, 200 ExtraLight, 300 Light, 400 Normal, 500 Medium, 600 SemiBold, 700 Bold, 800 ExtraBold, 900 Black.

- [ ] **Step 1: Failing tests.** `Emit_MatchesSnapshot_WhenThemeIsLight`; `Emit_WritesAlphaFirst_WhenColorHasAlpha` (`#1B1D22B3` gives `#B31B1D22`); `Emit_WritesFfAlpha_WhenColorIsOpaque` (`#FFFFFF` gives `#FFFFFFFF`); `Emit_UsesInvariantNumbers_WhenCurrentCultureIsRussian`; `Emit_OmitsGenericFamily_WhenFontFamilyHasOne`; `Emit_IsWellFormedXml_WhenCalled` (`XDocument.Parse` succeeds).
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement with `XmlWriter` or string building plus `SecurityElement.Escape`; generate and review the snapshot.
- [ ] **Step 4:** Run. Expected: PASS.

### Task 5: JSON schema emitter

**Files:**
- Create: `src/Shared/Theming/GameOver.Shared.Theming/Emitters/SchemaEmitter.cs`
- Create: `src/Shared/Theming/themes/theme.schema.json` (generated through the test with `UPDATE_SNAPSHOTS=1`)
- Test: `tests/.../Emitters/SchemaEmitterTests.cs`

**Interfaces:**
- Produces: `SchemaEmitter.Emit() : string`. Draft 2020-12; root `additionalProperties: false`, optional `$schema`, required `tokens`; `tokens` lists every catalog token as required with `additionalProperties: false`; `$defs` for `color` (pattern), `dimension` (`minimum: 0`), `fontFamily` (array of strings, `minItems: 1`), `fontWeight` (`enum` 100..900), `shadow` (object with required `x`, `y`, `blur`, `spread`, `color`). Written with `Utf8JsonWriter`, `Indented`, `IndentSize = 2`, `NewLine = "\n"`, trailing newline.

- [ ] **Step 1: Failing tests.** `Emit_MatchesCommittedSchema_WhenCatalogUnchanged` (`Snapshot.Match(schema, "src/Shared/Theming/themes/theme.schema.json")`); `Emit_RequiresEveryCatalogToken_WhenCalled` (parse the output; `tokens.required` equals the catalog names in order).
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement and generate the schema file.
- [ ] **Step 4:** Run. Expected: PASS. Open `light.json` in VS Code or Rider: the schema resolves with no warnings.

### Task 6: Generator command and real build integration

**Files:**
- Create: `src/Shared/Theming/GameOver.Shared.Theming/Cli/GeneratorCommand.cs`
- Modify: `Program.cs` (becomes `return GeneratorCommand.Run(args, Console.Error);`)
- Test: `tests/.../Cli/GeneratorCommandTests.cs` (temporary directories under `Path.GetTempPath()`, deleted in `TearDown`)

**Interfaces:**
- Consumes: `ThemeLoader`, `CssEmitter`, `AxamlEmitter`. Produces: `GeneratorCommand.Run(args, error) : int`. Arguments `--themes <dir> --format css|axaml --out <dir>`. Exit code 0 success, 1 invalid theme, 2 usage error. Reads `*.json` except `theme.schema.json` in ordinal order. Validates all themes before writing any file. Writes `<id>.css` or `<id>.axaml` and deletes other files with the same extension in `--out`. Error lines: `<full theme path>: error <Code>: <Message>` (MSBuild canonical format; the message names the token when there is one).

- [ ] **Step 1: Failing tests.** `Run_WritesOneFilePerTheme_WhenThemesAreValid`; `Run_ReturnsOne_WhenThemeIsInvalid` (stderr contains `: error THEME003:` and no output file is written); `Run_ReturnsTwo_WhenFormatIsUnknown`; `Run_DeletesStaleOutput_WhenThemeWasRemoved`; `Run_IgnoresSchemaFile_WhenPresent`.
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5: End-to-end.** Clean build of Panel and Agent. `obj/**/themes/light.css` equals the CSS snapshot; `light.axaml` equals the AXAML snapshot. Temporarily delete `color.accent` from `light.json`: `dotnet build linux.slnf` fails with `light.json: error THEME003` naming `color.accent`. Restore it.

### Task 7: Documentation and story status

**Files:**
- Create: `docs/architecture/theming.md`: naming scheme, catalog table (from code), types and their CSS and Avalonia forms, file format, generated output and how clients reference it (`var(--color-surface)`, `{DynamicResource ColorSurfaceBrush}`), adding a token (catalog, every theme, `UPDATE_SNAPSHOTS=1`), adding a theme, error codes.
- Modify: `docs/architecture/decisions/0009-design-tokens-theming.md`: status Accepted; Decision gets the generator, the C# catalog with a generated schema, MSBuild integration, and own snapshot files; mention E10-F05 reusing `ThemeLoader`.
- Modify: `docs/architecture/decisions/README.md` (0009 Accepted), `docs/architecture/overview.md` section 6.6 (link to `theming.md`).
- Modify: `.agents/rules/csharp-style.md` Tests: "Snapshot tests compare committed expected files byte for byte; refresh with `UPDATE_SNAPSHOTS=1`; no snapshot library."
- Modify: `docs/backlog/epics/E10-theming.md`: E10-F01-S01 Status Done.

- [ ] **Step 1:** Write the docs. Single-line paragraphs, no em-dashes.
- [ ] **Step 2:** Check every link in the changed docs resolves.

### Task 8: Final verification

- [ ] **Step 1:** `dotnet csharpier format` on changed C# files, then `dotnet csharpier check .`. Expected: clean.
- [ ] **Step 2:** `dotnet build GameOver.slnx`. Expected: no warnings or errors.
- [ ] **Step 3:** `dotnet test --solution linux.slnf` and `dotnet test --project tests/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: PASS.
- [ ] **Step 4:** `dotnet test --project tests/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings or errors.
- [ ] **Step 5:** `dotnet tool restore` then the license check from `ci.yml` (`dotnet nuget-license -i GameOver.slnx -t -a build/license-allowlist.json -override build/license-overrides.json -o Markdown -err`). Expected: PASS (no new packages).

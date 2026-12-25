# ADR-0032: Structure of the web panel

Status: Accepted

## Context

The panel project (`GameOver.Web.Panel`, [ADR-0007](0007-blazor-wasm-web-panel.md)) has only the template folders `Pages/` and `Layout/`. E09 adds screens for families, devices, and rules, and several agents will work on them in parallel, so the structure must be set before the first screen.

The layers of [ADR-0014](0014-clean-architecture-modules.md) do not fit. They protect domain logic, and the panel has none: it shows values the API computes ([ADR-0017](0017-independent-web-panel.md)).

## Decision

One project with vertical slices. A screen, its components, its API client, and its texts sit together in one feature folder. From Clean Architecture the panel takes only the rule that dependencies go in one direction.

### Folders

| Folder | Contents | Uses |
|---|---|---|
| `Bootstrap` | Registration of services | every folder |
| `Shell` | Layout, navigation, footer, "Not found" page | `Session`, `Live`, `Api`, `Ui` |
| `Features/<Feature>` | Screens, their components, the feature's API client and texts. First features: `Family`, `Devices`, `Rules` | `Session`, `Live`, `Api`, `Ui` |
| `Session` | The signed-in parent, start of a sign-in, sign-out | `Api` |
| `Live` | The SignalR connection and its nudges | `Session`, `Api` |
| `Api` | HTTP setup, the CSRF header, translation of failed answers into errors | nothing |
| `Ui` | Components without knowledge of the product: buttons, fields, dialogs, error messages | nothing |

- Dependencies go only in the direction of the table, never in a circle.
- A feature never uses another feature. It links to another feature's screen by address, not through a type. A component that two features need moves to `Ui` when it knows nothing about the product; otherwise each feature keeps its own.
- `Ui` does not use `GameOver.Shared.Contracts`. Its components take plain values as parameters, so an API change never reaches them.
- `App.razor`, `Program.cs`, and `_Imports.razor` stay in the project root and may use every folder.

### Components and API calls

- A screen (a component with a route) loads its data through the feature's typed client, for example `IFamilyClient`. Components never use `HttpClient`. Child components get values as parameters and report through `EventCallback`.
- State lives in the screen. State that several screens of one feature need is a service of that feature.
- A client returns expected failures as a `union` ([ADR-0013](0013-expected-errors-as-unions.md)). It returns the DTOs of `GameOver.Shared.Contracts` as they are; a feature adds its own model only when a form needs another shape.

### Lost session and unavailable service

- `401` is handled in one place. `Api` reports it through an interface that it declares and `Session` implements, and `Session` alone starts a sign-in. A feature never does.
- `503` becomes an error value that the screen shows with a component from `Ui`. It never starts a sign-in, and `Api` never repeats a request on its own: some requests, such as confirming a pairing, use up an attempt.

### Tests

Component tests use [bUnit](https://www.nuget.org/packages/bunit) (MIT, has a `net11.0` build) in `GameOver.Web.Panel.UnitTests`. They replace the feature's client, not the HTTP layer. `Api` is tested over a scripted HTTP handler.

### Enforcement

Folder borders are not project borders, so the compiler does not check them. Architecture tests do, for the panel's folders above and for the host's folders ([ADR-0016](0016-web-panel-bff.md), Host structure). E09-F01-S01 adds them. Until then the borders are checked in review.

## Alternatives

- Layer projects as in the server modules: no domain to protect, and every screen would be spread over several projects.
- One project per feature: the compiler checks the borders, but three small features do not pay for the extra projects. Moving a feature folder into its own project later is mechanical, because features do not use each other.
- Folders by kind (`Pages/`, `Components/`, `Services/`), as in the template: no rules to learn, but one change touches every folder and nothing separates the features.
- Fluxor or another central store: useful when many screens change the same state. Here the API holds the state, and live updates only tell a screen to load it again.
- Mediator in the panel: another step between a screen and its client, without a second caller or shared pipeline that needs it.

## Consequences

- Several features can be built in parallel with few merge conflicts.
- Similar components can exist in two features. That is accepted until they are clearly the same.
- `Ui` can move to a Razor class library when a mobile parent app needs it.
- `Pages/` and `Layout/` are removed by E09-F01-S01.

# ADR-0007: Blazor WebAssembly for the parent web panel

Status: Accepted

## Context

Parents need a panel reachable from any device, including phones, without a mobile app in the MVP. One developer; the rest of the stack is C#. Hosting must stay cheap.

## Decision

Blazor WebAssembly SPA, responsive layout, served by its own panel host ([ADR-0016](0016-web-panel-bff.md)). Uses the API's wire DTOs from `GameOver.Shared.Contracts` but no domain logic: values such as time left come from the API ([ADR-0017](0017-independent-web-panel.md)). Live updates through SignalR. Folders and dependency rules: [ADR-0032](0032-web-panel-structure.md).

## Alternatives

- React or another JavaScript framework: larger ecosystem, but a second language and duplicated contracts.
- Blazor Server: needs a persistent server circuit per user, more server memory.
- Parent mode inside the Windows client only: no remote control, contradicts the cloud goal.

## Consequences

- Larger first download than a JavaScript SPA; acceptable for a dashboard.
- Components can be reused in a future mobile parent app through .NET MAUI Blazor Hybrid.
- Can be installed as a PWA; web push for parents is a later option at no hosting cost.

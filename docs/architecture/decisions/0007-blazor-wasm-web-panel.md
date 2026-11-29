# ADR-0007: Blazor WebAssembly for the parent web panel

Status: Proposed

## Context

Parents need a panel reachable from any device, including phones, without a mobile app in the MVP. One developer; the rest of the stack is C#. Hosting must stay cheap.

## Decision

Blazor WebAssembly SPA, served as static files by Caddy, responsive layout. Shares contracts and the policy engine with the backend. Live updates through SignalR.

## Alternatives

- React or another JavaScript framework: larger ecosystem, but a second language and duplicated contracts.
- Blazor Server: needs a persistent server circuit per user, more server memory.
- Parent mode inside the Windows client only: no remote control, contradicts the cloud goal.

## Consequences

- Larger first download than a JavaScript SPA; acceptable for a dashboard.
- Components can be reused in a future mobile parent app through .NET MAUI Blazor Hybrid.
- Can be installed as a PWA; web push for parents is a later option at no hosting cost.

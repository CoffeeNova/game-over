# Architecture Decision Records

Format: Status, Context, Decision, Alternatives, Consequences. File name: `NNNN-short-title.md`. A superseded ADR stays in place with status `Superseded by NNNN`.

| ADR | Title | Status |
|---|---|---|
| [0001](0001-modular-monolith.md) | Modular monolith in one container | Accepted |
| [0002](0002-postgresql.md) | PostgreSQL as the only database | Accepted |
| [0003](0003-single-vm-docker-compose.md) | Single VM with Docker Compose on Azure | Superseded by 0018 |
| [0004](0004-self-hosted-signalr.md) | SignalR hosted inside the API process | Accepted |
| [0005](0005-windows-client-service-agent.md) | Windows client as service plus per-session agent | Proposed |
| [0006](0006-avalonia-agent-ui.md) | Avalonia for the Windows agent UI | Proposed |
| [0007](0007-blazor-wasm-web-panel.md) | Blazor WebAssembly for the parent web panel | Accepted |
| [0008](0008-identity-openiddict.md) | ASP.NET Core Identity and OpenIddict | Accepted, partly superseded by 0024 |
| [0009](0009-design-tokens-theming.md) | Design tokens as the single theme source | Accepted |
| [0010](0010-offline-first-sync.md) | Offline-first client with push-as-nudge sync | Proposed |
| [0011](0011-license-agpl.md) | License AGPL-3.0 | Accepted |
| [0012](0012-dotnet-11-csharp-15.md) | .NET 11 and C# 15 | Accepted |
| [0013](0013-expected-errors-as-unions.md) | Expected errors as union return values | Accepted |
| [0014](0014-clean-architecture-modules.md) | Clean Architecture layers and vertical slices inside modules | Accepted |
| [0015](0015-code-inspection.md) | Code inspection with JetBrains InspectCode | Accepted |
| [0016](0016-web-panel-bff.md) | Backend for frontend for the web panel | Accepted |
| [0017](0017-independent-web-panel.md) | Web panel developed and deployed independently of the backend | Accepted |
| [0018](0018-azure-container-apps-shared-vm-postgresql.md) | Azure Container Apps with PostgreSQL on a shared VM | Accepted |
| [0019](0019-local-development-configuration.md) | Local development configuration | Accepted |
| [0020](0020-snake-case-database-naming.md) | snake_case database naming | Accepted |
| [0021](0021-repository-layout.md) | Repository layout: .NET workspace in src/, tests by category | Accepted |
| [0022](0022-scheduled-jobs-as-container-jobs.md) | Scheduled work runs as container jobs | Accepted |
| [0023](0023-identity-pages-on-api.md) | Identity pages rendered on the API | Accepted, applies only to a built-in provider (0024) |
| [0024](0024-external-identity-provider.md) | Sign-in through an external OIDC provider | Accepted |
| [0025](0025-outbound-http-api-client.md) | Outbound HTTP through a shared API client | Accepted |
| [0026](0026-client-update-rollback.md) | Client update with health check and automatic rollback | Proposed |
| [0027](0027-device-and-shared-daily-limits.md) | Device and shared daily limits | Accepted |
| [0028](0028-nodatime-time-zone-rules.md) | NodaTime for time zone rules in the policy engine | Accepted |
| [0029](0029-windows-client-server-connection.md) | Windows client connection to the server | Accepted |
| [0030](0030-windows-client-local-storage.md) | Windows client local storage | Proposed |
| [0031](0031-transactional-outbox.md) | Transactional outbox for integration events | Accepted |
| [0032](0032-web-panel-structure.md) | Structure of the web panel | Accepted |

Accepted: confirmed by the owner. Proposed: architect's call, pending owner review.

# Project Context

Terse summary for agents. Details: `docs/architecture/overview.md`.

## System

- Backend: ASP.NET Core (.NET 11, C# 15) modular monolith in one container. REST `/api/v1`, SignalR `/hubs/family`. Issues no tokens.
- Identity: one external OIDC provider, Zitadel, for parents and devices (PCs are machine identities with key pairs generated on the PC, JWT profile grant); local development only so far; provider-neutral so a built-in or hosted provider can replace it (ADR-0024).
- Database: PostgreSQL in a container on the owner's VM (shared by dev and prod, TLS with client certificates), EF Core + Npgsql, one schema per module, JSONB for flexible data.
- Edge: Container Apps ingress (TLS, routing, WebSocket).
- Hosting: Azure Container Apps in North Europe, environments `dev` and `prod` (ADR-0018). Images stay multi-arch (`linux/amd64`, `linux/arm64`).
- Web panel: Blazor WebAssembly, responsive, served by its own panel host (ASP.NET Core backend for frontend, own container `web`, ADR-0016): OAuth code + PKCE as a confidential client of the identity provider, tokens only in an encrypted HttpOnly cookie, `/api` and `/hubs` forwarded with YARP.
- Windows client: LocalSystem service (authority) + Avalonia agent per user session (UI, idle detection). Named pipe IPC with ACL. Projects mirror server module layers (Domain, Application, Infrastructure, Contracts, Service host, Agent).
- Shared: contracts (wire DTOs only), policy engine (same evaluation on server and Windows client; not in the web panel), theme tokens (generate CSS and Avalonia resources).
- API contract: committed OpenAPI document, only additive changes within `/api/v1`; web panel and API deploy independently (ADR-0017).

## Modules

Identity, Families, Devices, Policies, Usage, Security, Notifications, Realtime. Each is split into Clean Architecture projects (Domain, Application, Infrastructure, Api, Contracts) with vertical slices and Mediator ([ADR-0014](../docs/architecture/decisions/0014-clean-architecture-modules.md)).

## Key principles

- The child must not come to hate the product. Blocks and lost screen time come only from parents' rules, never from faults or bugs of Game Over. Resolve a failure in the child's favour and keep it visible (logs, state), never silent. Follow this in every design, code, and review decision.
- Public open-source repository. OSI-licensed dependencies only. No security through obscurity.
- Client is offline-first. Server sends nudges; client pulls state via one sync endpoint.
- Time accounting uses a monotonic clock, server time, and the family time zone. The device clock is used only from a service start until server time arrives ([ADR-0010](../docs/architecture/decisions/0010-offline-first-sync.md)), the device time zone never.
- Agent has no authority. Service enforces even if the agent is killed.
- Everything family-scoped is filtered by family membership centrally.
- Data minimization: no app names, URLs, window titles, screenshots, keystrokes, location in the MVP.

## Glossary

| Term | Meaning |
|---|---|
| Family | Group of parents, children, devices |
| Owner / Admin | Parent roles. Both manage everything; only Owner deletes the family or removes an admin |
| Child profile | A child in a family. No account, no email, no credentials |
| Device | A paired PC |
| Device account | A Windows user account (by SID) on a device, optionally mapped to a child profile |
| Policy | Versioned screen time rules of a child (daily limit per weekday for each PC and a shared daily limit across PCs, allowed time windows) |
| Time grant | Extra minutes for a child for one day |
| Time request | Child's request for extra time, approved or declined by a parent |
| Usage interval | A period of counted active use of a device account |
| Tamper event | Detected bypass attempt or suspicious state on a device |
| Nudge | SignalR message telling a client to sync; carries no state |

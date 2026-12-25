# ADR-0017: Web panel developed and deployed independently of the backend

Status: Accepted

## Context

The owner wants to develop the frontend separately from the backend and keep the option to replace the web UI (another framework, a mobile app) without changing the backend. [ADR-0016](0016-web-panel-bff.md) already gives the panel its own host and container. What still ties the panel to the backend is shared C# code: [ADR-0007](0007-blazor-wasm-web-panel.md) planned to run the policy engine in the browser, and the API contract exists only as C# DTOs in `GameOver.Shared.Contracts`.

## Decision

- **The API is the contract.** The API publishes an OpenAPI document generated at build time (`Microsoft.AspNetCore.OpenApi`, MIT). The document is committed to the repository; CI fails when the committed document differs from the generated one and when a change breaks an existing `/api/v1` client.
- **Contract check** (E01-F04-S07). The document covers only routes under `/api/v1` (not `/connect`, sign-in pages, health checks, or SignalR hubs) and is committed as `src/server/host/openapi/gameover-api-v1.json`; a future `/api/v2` gets its own document. It is never served at runtime (no `MapOpenApi` in any environment). The workflow `.github/workflows/api-contract.yml` (`API contract`) fails a pull request when the committed document differs from a fresh build, and when [oasdiff](https://github.com/oasdiff/oasdiff) finds a breaking change against the document on the pull request's base branch; `build/openapi-severity-levels.txt` makes the removal of an optional response field breaking too. The only exception is the pull request label `api-breaking-approved`, which only users with triage or write access can set: the changes are still listed in the job summary, but the job passes. SignalR hub messages are not covered; their contract needs another tool when the first hub is added.
- **Compatibility rule.** Within `/api/v1` only additive changes: new endpoints, new optional request fields, new response fields. A breaking change needs `/api/v2` or an expand/contract sequence, like database migrations ([ADR-0002](0002-postgresql.md)). The API stays compatible with at least the previous release of the panel, so `web` and `api` can be deployed in either order.
- **No domain logic in the panel.** The panel shows values the API computes (allowed now, time left, next change) and does not reference `GameOver.Shared.Policy`. The policy engine stays shared between the server and the Windows service only.
- **`GameOver.Shared.Contracts` holds wire DTOs only** (records that cross HTTP or SignalR), no behavior. The panel may use it for convenience; a client in another language generates its types from the OpenAPI document. Exception: the namespace `Panel` holds the contract between the panel and its host, constants included ([ADR-0016](0016-web-panel-bff.md), Host structure).
- **Separate build and deploy units.** Solution filter `web.slnf` (panel, panel host, their tests, and the shared projects they reference). `web` and `api` have their own images and are deployed independently by the deployment pipeline (E01-F06).
- **One repository stays.** A contract change and its consumers land in one pull request. Splitting repositories is revisited when a separate frontend team appears.

## Alternatives

- Keep sharing the policy engine with the panel: no extra endpoint, but domain logic runs in the browser, a non-.NET UI cannot reuse it, and every engine change needs a synchronous panel release.
- Contracts only as C# DTOs, no OpenAPI: less tooling, but nothing detects a breaking change, and a non-.NET client has no contract to generate from.
- Separate repositories now: clearer ownership, but every contract change needs coordinated pull requests and published packages; too much overhead for one developer with agents.

## Consequences

- The API needs a child status endpoint (E05-F02-S02) before the panel can show time left (E09-F03-S01).
- An architecture test forbids the panel and the panel host to reference `GameOver.Shared.Policy` or any server project (E09-F11-S01).
- The OpenAPI check is its own workflow, `API contract` (E01-F04-S07), separate from `ci.yml` so that a label change reruns only this check. oasdiff is Apache-2.0, on the [ADR-0011](0011-license-agpl.md) allowlist. The API image build disables document generation (cross-architecture publish cannot run the app).
- Backend developers can work without the panel (`server.slnf`); frontend developers run the API from dev compose and the panel host with hot reload ([local development](../../operations/server-development.md), E09-F11-S02).
- Server-rendered sign-in and registration pages stay on the API: they are the authorization server's UI, not the panel's, and replacing the panel does not touch them.

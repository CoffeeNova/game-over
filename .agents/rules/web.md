---
paths: "src/web/**, src/tests/*/GameOver.Web.*/**"
globs:
  - "src/web/**"
  - "src/tests/*/GameOver.Web.*/**"
---

# Web panel rules

- Blazor WebAssembly, responsive (phone first). DTOs from `src/shared/contracts`.
- Independent of the backend (ADR-0017): no domain logic, never reference `GameOver.Shared.Policy` or server projects; show values the API computes. Needs a new API field? Add it additively to `/api/v1` and update the committed OpenAPI document.
- UI uses theme tokens (CSS custom properties) only, no literal colors or sizes. Theme switch must work without reload.
- Auth: backend for frontend (ADR-0016). The panel host (`GameOver.Web.Host`) holds all tokens in its encrypted HttpOnly cookie; the SPA never sees a token and calls `/auth`, `/api`, `/hubs` on its own origin with the header `X-CSRF: 1`. Never store tokens in browser storage.
- Panel host endpoints: every one declares its CSRF check with `RequireCsrf(...)`; use `CsrfCheck.Header` unless the browser cannot send a header (ADR-0016, HTTP contract). Endpoints that need a parent add `RequireAuthorization(SessionPolicy.Name)`; there is no default scheme.
- Blazor stays in one place of the host, the folder `PanelFiles`. The rest of the host must work with any UI.
- Panel host folders depend in one direction (ADR-0016, Host structure): calls to the identity provider go into `Provider`, the cookie session into `Sessions`. Values that the host and the panel share go into `GameOver.Shared.Contracts.Panel`.
- Run the panel only through `GameOver.Web.Host`; it has no launch profile of its own.
- No token, code, cookie, name, email, or `sub` in the host's logs. A new component that logs addresses or tokens gets a limit in `WebHostBootstrap`.
- No inline scripts (CSP). No third-party analytics or trackers.
- All strings through resource files (English and Russian).
- Live updates via SignalR nudges, then re-fetch through REST.

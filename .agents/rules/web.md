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
- Auth: backend for frontend (ADR-0016). The panel host (`GameOver.Web.Host`) holds all tokens in its encrypted HttpOnly cookie; the SPA never sees a token and calls `/bff`, `/api`, `/hubs` on its own origin with the CSRF header. Never store tokens in browser storage.
- No inline scripts (CSP). No third-party analytics or trackers.
- All strings through resource files (English and Russian).
- Live updates via SignalR nudges, then re-fetch through REST.

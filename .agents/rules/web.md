---
paths: "src/Web/**, tests/Web/**"
---

# Web panel rules

- Blazor WebAssembly, responsive (phone first). DTOs from `src/Shared/Contracts`.
- UI uses theme tokens (CSS custom properties) only, no literal colors or sizes. Theme switch must work without reload.
- Auth: OAuth code + PKCE. Access token in memory only; never in localStorage.
- No inline scripts (CSP). No third-party analytics or trackers.
- All strings through resource files (English and Russian).
- Live updates via SignalR nudges, then re-fetch through REST.

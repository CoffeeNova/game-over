# ADR-0016: Backend for frontend for the web panel

Status: Accepted

## Context

The E02-F05-S01 spike ([ADR-0008](0008-identity-openiddict.md)) showed that the framework's Blazor WebAssembly OIDC library keeps the refresh token in `sessionStorage`, where any script running in the page can read it. [Security and privacy](../security-and-privacy.md) section 4 requires that the browser never exposes the refresh token to scripts. A stolen parent refresh token gives full control over the family's children and devices for up to 14 days.

The owner wants a stateless backend and the freedom to replace the web UI later, and wants the frontend developed separately from the backend.

## Decision

- The web panel is its own application: the Blazor WebAssembly SPA plus a small ASP.NET Core **panel host** that serves the SPA files and acts as a backend for frontend (BFF). The panel host is not part of the API process and runs in its own container (`web`).
- The panel host signs parents in as an OAuth client of the parent identity provider (`web-panel`, confidential client, authorization code with PKCE, [ADR-0024](0024-external-parent-identity-provider.md)) through the ASP.NET Core `OpenIdConnect` and `Cookie` handlers.
- Tokens never reach the browser. The panel host keeps the access, refresh, and ID token inside its own authentication cookie, encrypted with ASP.NET Core Data Protection: HttpOnly, Secure, SameSite=Strict, host-only. No server-side session store: the panel host stays stateless; instances share only the Data Protection keys.
- The panel host refreshes the access token with the refresh token when it is about to expire and writes the rotated refresh token back into the cookie.
- The SPA calls `/api/*` and `/hubs/*` on its own origin. The panel host forwards them to the API with YARP (MIT) and adds the access token as a bearer header. The API stays a pure resource server: it validates bearer tokens and knows nothing about cookies or the panel.
- CSRF protection on the panel host: SameSite=Strict cookie plus a required custom header (for example `X-CSRF: 1`) on every forwarded and BFF request; requests without it are rejected.
- Libraries: only ASP.NET Core and YARP (MIT). Commercial BFF libraries are not used unless their license passes [ADR-0011](0011-license-agpl.md).
- Other clients are not affected: the Windows service keeps the device grant at the API, and a future mobile app uses authorization code with PKCE directly against the parent identity provider with the platform's secure storage.

## Alternatives

- Refresh token in `sessionStorage` with a strict Content Security Policy: no extra component, but one XSS bug leaks a long-lived credential.
- Custom OpenIddict handlers that move the refresh token into an HttpOnly cookie on the token endpoint: keeps a pure SPA, but needs custom renewal code in the panel and an API that handles browser cookies.
- BFF inside the API process: less memory, but couples the API to the web UI and to cookie sessions, against the owner's goal of a stateless, UI-agnostic backend.

## Consequences

- The parent's experience does not change (same sign-in page, same sign-out). The session is shared by all tabs and survives reloads, which `sessionStorage` did not.
- The panel host runs as its own Container Apps app `web` (0.25 vCPU, 0.5 GiB, scale to zero, [ADR-0018](0018-azure-container-apps-shared-vm-postgresql.md)).
- The panel and its host share one origin. The panel's domain points to the `web` app's ingress; the API's OAuth and device endpoints stay on `api`.
- The panel's cookie grows with the tokens (several kilobytes, chunked by ASP.NET Core). The size and the request header limits are checked in E09-F11-S01.
- Concurrent requests can trigger concurrent refreshes with the same refresh token. The panel host serializes refreshes per session, or the OpenIddict reuse leeway covers them ([ADR-0008](0008-identity-openiddict.md) finding 3); decided in E09-F11-S01.
- The panel host references no server project (no module, no building block); E09-F11-S01 adds it to the architecture tests' project classification with this rule ([ADR-0014](0014-clean-architecture-modules.md) Enforcement).
- `web-panel` becomes a confidential client: its secret lives in the panel host's environment like other secrets ([security and privacy](../security-and-privacy.md) section 6).
- The Data Protection key ring of the panel host must survive restarts and deploys, or every parent is signed out; where it is stored and how it is protected is decided in E09-F11-S02.

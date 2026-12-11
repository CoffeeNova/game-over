# ADR-0023: Identity pages rendered on the API

Status: Accepted, applies only to a built-in provider ([ADR-0024](0024-external-identity-provider.md))

While parents sign in with an external provider (ADR-0024), the API renders no identity pages: sign-in, registration, verification, and reset pages are the provider's. The email confirmation page was removed with the built-in registration on 2026-12-11 (E02-F01-S06). The page infrastructure stays in `GameOver.Identity.Api/Pages` without pages (owner decision): the layout (now linking `pages.css`), the localization, and the security headers middleware, applied to the routes listed in `IdentityPages.Routes`, which is empty. The rules below apply again when a page is added.

Design: [email verification spec](../../superpowers/specs/2026-12-07-email-verification-design.md). First page: the email confirmation page of E02-F01-S02.

## Context

- Some flows must end in a page, not a JSON response: the link in a verification email opens in a browser, and sign-in, sign-out, and password reset (E02-F02-S01, E02-F03) are screens of the OAuth authorization server ([ADR-0008](0008-identity-openiddict.md)).
- The panel is a separate application that talks to the API through its host as a backend for frontend ([ADR-0016](0016-web-panel-bff.md), [ADR-0017](0017-independent-web-panel.md)). Clients, including the panel and the Windows client, must never collect passwords.
- The pages are small, need no interactivity, and need translations in seven languages from the start.

## Decision

- Identity pages are rendered by the Identity module on the API. They belong to the authorization server, not to the panel.
- Technology: Razor components rendered from minimal API endpoints through [`RazorComponentResult`](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.http.httpresults.razorcomponentresult). Static server-side rendering only: no interactivity, no WebAssembly, no SignalR circuit.
- Translations: `.resx` files and `IStringLocalizer` in the module's `Api` project. The language comes from `Accept-Language`, matched against the fixed list of seven locales before use (`Locale.Match`, shared with the emails).
- Pages are outside `/api/v1` and outside the OpenAPI document. Their routes are not part of the API contract.
- Styling: the generated theme CSS of [ADR-0009](0009-design-tokens-theming.md), shared with the panel. The host, not the module, builds and serves it:
  - `GameOver.Host` references `GameOver.Shared.Theming` the way the panel does and sets `GenerateThemeCss`; `MapStaticAssets()` serves `/themes/light.css`. The architecture rules forbid an `Api` project from referencing `GameOver.Shared.Theming` (owner decision).
  - The page also links `/_content/GameOver.Identity.Api/verify-email.css` from the module's `wwwroot`: layout rules that use only theme variables. The page sends a Content-Security-Policy with `style-src 'self'`, so inline styles are not allowed.
  - `GameOver.Shared.Theming.targets` sets `ContentRoot` and `RelativePath` on the generated asset, so a host that runs from its build output serves the file.
- Security headers on every page: a Content-Security-Policy without third-party sources, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Cache-Control: no-store`. Middleware on the page route sets them, so they cover every response of the route, including binding errors and exception-handler responses. Pages load no third-party resources.
- Forms:
  - A form without an ambient credential needs no anti-forgery token. Anti-forgery protects actions that ride on a credential the browser sends by itself (a sign-in cookie). The confirm form has none, and the token in the form is itself the secret. The endpoint disables the framework check explicitly, with this reason in a comment.
  - A form backed by a cookie (sign-in, sign-out, password reset from a signed-in session, E02-F02-S01) uses anti-forgery with a persisted Data Protection key ring, because the framework's tokens need keys that survive restarts and are shared between instances (E02-F05-S02).
- Form targets are relative paths. Links in emails come from `PublicBaseUrl`, never from the `Host` header of a request. `PublicBaseUrl` is an origin only (scheme, host, optional port) and must be `https` outside Development and Testing.
- If Identity is extracted into its own service ([ADR-0014](0014-clean-architecture-modules.md)), the pages move with it.

## Alternatives

- Pages in the panel: the panel would handle passwords and tokens that belong to the authorization server, and the Windows client could not use them.
- A separate identity UI project: a new deployable and a new boundary for a few pages, with no gain while Identity is one module.
- Blazor interactive server or WebAssembly for these pages: a circuit or a download for a form with one button, and more attack surface.
- Plain string or Razor view rendering without components: no shared layout and component model with the pages that follow.
- A third-party template engine for pages: a new dependency for something the framework does.

## Consequences

- The API serves HTML for a few routes. They need the security headers above and tests for them.
- Theme CSS reaches the API through the host. A host that serves identity pages must reference the theming generator and call `MapStaticAssets()`.
- Every page string is a resource in seven languages. Each new page adds to the translation work and to the spot-check list of the owner or a native speaker.
- Sign-in pages (E02-F02-S01) reuse the layout, the localizer, and the header middleware.

# E11 Realtime and notifications

Goal: changes reach devices and parents within seconds; important events reach parents by email.

Architecture: [ADR-0004](../../architecture/decisions/0004-self-hosted-signalr.md), [ADR-0010](../../architecture/decisions/0010-offline-first-sync.md).

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E11-F01 | SignalR hub | `/hubs/family`, token auth for parents and devices (both with tokens from the identity provider, [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)), groups per family and per device, nudges from integration events, scope checks | MVP | Must | E02-F05 |
| E11-F02 | Transactional email | Provider selection (free tier, EU processing), templates in `en-US`, `ru-RU`, `es-ES`, `pt-BR`, `zh-Hans`, `it-IT`, `fr-FR` (owner decision in E02-F01-S02, which adds the SMTP sender and the verification and "account already exists" templates; this feature tunes the global send cap to the provider): verification, reset, invitation, tamper alert, time request | MVP | Must | E01-F01 |
| E11-F03 | Notification preferences | Per parent: which events trigger email | MVP | Should | E11-F02 |

E11-F01 note (family scope, E03-F01-S02): the family scope middleware runs for HTTP requests only, so a hub invocation gets an anonymous caller context and every family-scoped query returns nothing (fail closed). The hub must resolve the caller through `ICallerResolver` from `GameOver.Families.Contracts` per connection or per invocation.

E11-F01 note (panel sign-out, E09-F11-S01): the panel host checks the session only when a request starts, and SignalR does not close a connection when its token expires unless [`CloseOnAuthenticationExpiration`](https://learn.microsoft.com/en-us/aspnet/core/signalr/configuration#advanced-http-configuration-options) is set. The story that adds `/hubs/family` must end a parent's connection after sign-out, by this option or by the host cancelling the session's forwarded connections ([ADR-0016](../../architecture/decisions/0016-web-panel-bff.md), Accepted limits).

## Stories

### E11-F02-S01 Email layout compatibility
Milestone: M2 | Status: Todo | Depends on: E02-F01-S02

Make the shared HTML email layout render the same in the common email clients, by replacing CSS that many clients ignore or handle partially.

Acceptance criteria:
- `layout.html` and the HTML parts built in `EmailRenderer.cs` use a table-based structure: an outer table carries the page background, an inner table with a fixed `width` attribute carries the 480 px card. No styling that must apply to the whole page sits on `<body>`, and `max-width` is not used for the card width.
- The verification button is a table cell with the background color and padding on the `<td>`, with the `<a>` inside, instead of an `inline-block` link with padding.
- The verification link text does not rely on `word-break`. A long URL must stay readable and not break the card width in a narrow client; check it in Mailpit's HTML preview at phone width.
- Renderer tests still pass for every locale and email kind. A new test asserts that the rendered HTML contains none of the properties removed above (`max-width`, `word-break`, `display:inline-block`), so they do not return unnoticed.
- The Mailpit HTML Check score of a rendered verification email is recorded in the Notes below, before and after. The goal is a visible improvement, not a fixed number, because the score depends on the Mailpit version and the caniemail data.

Notes: findings come from the Mailpit HTML Check of a verification email on 2026-12-09: 70.8% supported, 26.7% partial, 2.5% unsupported over 186 checks and 13 elements ([caniemail.com](https://www.caniemail.com/) data). Weakest items: `<body>` element 39% supported and 33% unsupported, `word-break` 28% supported and 30% unsupported, `border-radius` 64% and 11% unsupported, `max-width` 79% and 7% unsupported, `text-decoration` 69% and 6% unsupported. The rest were partial only: `margin`, `display`, `background`, `padding`, `font-weight`, `line-height`.
- Where the properties are: `<body>` carries margin, padding, background, font, and color (`layout.html:8`); the card `<div>` carries `max-width`, `margin`, `padding`, background, and `border-radius` (`layout.html:9`); the button link carries `display`, `padding`, background, `text-decoration`, `border-radius`, and `font-weight`, and the link text carries `word-break` (`EmailRenderer.cs`, `VerificationHtml`).
- All styles are already inline and the text part exists, which is the right base. Do not add a `<style>` block.
- `border-radius` may stay: it only rounds corners, so an ignoring client still shows a usable email. Decide in review.
- The HTML Check score measures client support, not delivery. Dark mode, images, and a logo are out of scope.
- This story changes the shared layout used by all current and future emails (reset, invitation, tamper alert, time request), so do it before those templates are added.

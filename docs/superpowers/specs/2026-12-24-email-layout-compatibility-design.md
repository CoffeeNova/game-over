# Email layout compatibility design

Story: E11-F02-S01
Communication: comm/e11-f02-s01

The channel is local (the developer works on the same PC): use `bash "$(git rev-parse --git-common-dir)/story-comm-local.sh"` with the same arguments as `.agents/scripts/story-comm.sh`. It never pushes. The story branch is checked out in the worktree `E:\Repository\game-over-worktrees\E11-F02-S01`; work there.

## Intent

The shared HTML email layout looks the same in the common email clients, on a desktop and on a phone. It is done now because reset, invitation, tamper alert, and time request emails will reuse the layout.

Non-goals: dark mode, images, a logo, a `<style>` block, new texts or translations, changes to the plain-text part, new email kinds, a fixed HTML Check score.

Anti-goal: a better HTML Check score with a worse email, for example a card that scrolls sideways on a phone.

Current state: nothing calls the Notifications module (Zitadel sends the verification codes), so no real email changes.

## Findings

Measured on 2026-12-24 with Mailpit v1.34.1 (HTML Check) and headless Edge (card width in a frame of 360 px and 800 px), with a link that has a 43-character token.

| Variant | HTML Check supported | Card at 360 px | Card at 800 px |
|---|---|---|---|
| Current layout | 70.8% | 312 px | 528 px |
| A. `width="480"` on the card table (literal reading of the story) | 90.2% | 497 px, scrolls sideways | 497 px |
| C. `width` on the card cell, `<wbr>` in the URL | 92.7% | 296 px, but 497 px when the client drops `<wbr>` | 480 px |
| D. As C, without the visible URL | 90.6% | 296 px | 480 px |
| **E. As C, with the URL in a nested fixed-layout table** | **93.2%** | **296 px, also when the client drops `<wbr>`** | **480 px** |
| E with `<body style="margin:0;">` (final markup) | 92.2% | 312 px, also when the client drops `<wbr>` | 480 px |

Client data: [`<wbr>`](https://www.caniemail.com/features/html-wbr/) is not supported by the Gmail app on iOS, and on Android only with non-Google accounts. [`word-wrap`](https://www.caniemail.com/features/css-word-wrap/) is applied by Gmail itself and does not work in Outlook for Android, where `<wbr>` works. Together they cover both.

Not verified: real email clients. The Edge runs only simulate a client that drops `<wbr>`, and part of the caniemail data is from 2019.

## Approaches

| Approach | Trade-off | Outcome |
|---|---|---|
| A. Fixed width on the card table | Follows the story text word for word, but a phone has to scroll sideways | Rejected |
| C. Width on the card cell, `<wbr>` | Least markup, but the card stretches in clients without `<wbr>` | Rejected |
| D. No visible URL, button only | Nothing can break, but the address is visible only in the plain-text part | Rejected |
| E. Width on the card cell, URL in a nested table with `table-layout:fixed` | A little more markup; the URL can never stretch the card | Chosen by the owner |

## Decisions

Taken with the owner on 2026-12-24:

1. Approach E. The visible URL stays, because it helps when the button does not work or the link is opened on another device.
2. The first acceptance criterion changes: the fixed `width` attribute sits on the card's table cell, not on the table. A browser treats a cell width as preferred, so the card shrinks on a narrow screen.

Proposed by the designer and approved by the owner with this document on 2026-12-24:

3. `border-radius` stays on the card and the button. A client that ignores it shows square corners.
4. The card is 480 px wide with its padding: cell width 432 plus 24 px on each side. Today it is 528 px, because `max-width` does not include the padding.
5. `<body>` keeps only `margin:0`. Without it the browser draws a white 8 px frame around the gray page. It costs one point of HTML Check. A client that ignores it still shows a correct email, so this is not styling the page depends on.
6. A check in real clients is recorded in the story notes as a follow-up for when an email provider is chosen.

No ADR, dependency, rules change, new child data, setting, or hosting cost.

## Design

Files: `layout.html` and `EmailRenderer.cs` in `src/server/modules/notifications/GameOver.Notifications.Application/Email/`.

The font style is needed in the layout and in both fragments, because some clients do not inherit it into nested tables. It is one constant in `EmailRenderer`, passed to the layout as the new slot `{font}`:

`font-family:Arial,Helvetica,sans-serif;font-size:16px;line-height:1.5;color:#18181b;`

The table attributes `role="presentation" cellpadding="0" cellspacing="0" border="0"` are also one constant, which the fragments use directly and the layout gets as the slot `{table}`.

The inspection gate reports `Html.Obsolete` for the attributes that stay in the layout (`bgcolor`, `align`). They are deliberate for email clients, so each of the four lines has a `ReSharper disable once` comment with the reason. The comments are sent with the email; they are invisible, and removing them at load is not worth the code. The rule itself stays on (answer to Q1).

Final markup of `layout.html`:

```html
<!DOCTYPE html>
<html lang="{lang}">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{subject}</title>
</head>
<body style="margin:0;">
<!-- ReSharper disable once Html.Obsolete : email clients need this attribute -->
<table {table} width="100%" bgcolor="#f4f4f5">
<tr>
<!-- ReSharper disable once Html.Obsolete : email clients need this attribute -->
<td align="center" style="padding:24px;">
<!-- ReSharper disable once Html.Obsolete : email clients need this attribute -->
<table {table} bgcolor="#ffffff" style="border-radius:8px;">
<tr>
<!-- ReSharper disable once Html.Obsolete : email clients need this attribute -->
<td width="432" align="left" style="padding:24px;{font}">
<p style="margin:0 0 16px;">{greeting}</p>
<p style="margin:0 0 16px;">{intro}</p>
{body}
<p style="margin:0 0 16px;color:#52525b;">{ignore}</p>
<p style="margin:0;">{signoff}</p>
</td>
</tr>
</table>
</td>
</tr>
</table>
</body>
</html>
```

HTML part of the verification email (`<font>` stands for the font style, `<...>` for encoded values):

```html
<table role="presentation" cellpadding="0" cellspacing="0" border="0">
<tr><td bgcolor="#2563eb" style="padding:12px 24px;border-radius:6px;<font>"><a href="<url>" style="color:#ffffff;text-decoration:none;font-weight:bold;"><button text></a></td></tr>
<tr><td height="24"></td></tr>
</table>
<p style="margin:0;"><link line></p>
<table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" style="table-layout:fixed;">
<tr><td style="word-wrap:break-word;<font>"><a href="<url>" style="color:#2563eb;"><url with wbr></a></td></tr>
<tr><td height="16"></td></tr>
</table>
<p style="margin:0 0 16px;"><expiry></p>
```

The visible URL gets a `<wbr>` after every 10 characters. The URL is split first and each piece is encoded on its own, so a break never lands inside an entity such as `&amp;`. The `href` holds the whole URL without breaks. `<wbr>` adds no character when the text is copied; a zero-width space would, and would break the copied link.

The button and the visible link are separate helpers in `EmailRenderer`, so later email kinds reuse them. The "account already exists" part keeps its single paragraph.

## Acceptance criteria and tests

All tests are unit tests in `EmailRendererTests`: rendering is a pure function, and the endpoint minimum does not apply because no endpoint changes. The SMTP path keeps its integration test.

| Criterion | Proof |
|---|---|
| Table structure: outer table carries the page background, the card cell has a fixed `width` attribute, no page styling on `<body>` | `Render_BuildsPageFromTables_ForEveryKindAndLocale` |
| The button is a `<td>` with background and padding, with the `<a>` inside | `Render_PutsButtonInTableCell_WhenVerification` |
| A long URL stays readable and does not break the card | `Render_BreaksVisibleLinkWithoutChangingIt_WhenVerification` (every piece is at most 10 characters, the decoded pieces join to the exact URL, also with `&` at any position; `href` is unbroken) and a manual check at phone width |
| None of `max-width`, `word-break`, `display:inline-block` comes back, and no `<style>` block | `Render_UsesNoPoorlySupportedCss_ForEveryKindAndLocale` |
| Existing renderer tests pass for every locale and kind | Existing tests; the two that read the visible URL remove `<wbr>` first |
| HTML Check score before and after in the story notes | Manual run on a really rendered verification email; before is 70.8% supported, 26.7% partial, 2.5% unsupported |

## Documentation

- Backlog story: the changed first criterion, status, both scores, the decisions above with the reasons, and the follow-up check in real clients.
- No e2e scenario changes: no user flow changes, and nothing sends these emails yet.

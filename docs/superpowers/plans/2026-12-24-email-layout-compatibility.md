# Email Layout Compatibility Implementation Plan

Story: E11-F02-S01
Communication: branch `comm/e11-f02-s01`, file `communication.md`. The channel is local to this clone: run `bash "$(git rev-parse --git-common-dir)/story-comm-local.sh"` with the same arguments wherever a skill calls `.agents/scripts/story-comm.sh`. It never pushes.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The shared HTML email layout and the verification email use tables and widely supported CSS, and the card fits a phone screen.

**Architecture:** `layout.html` becomes an outer table with the page background and an inner card table. `EmailRenderer` builds the button and the visible link as table fragments in two helpers. Rendering stays a pure function, so all tests are unit tests.

**Tech Stack:** .NET 11, C# 15, NUnit, Shouldly, Mailpit v1.34.1 for the manual score.

**Spec:** `docs/superpowers/specs/2026-12-24-email-layout-compatibility-design.md`

## Global Constraints

- Work in the worktree `E:\Repository\game-over-worktrees\E11-F02-S01`, branch `feat/e11-f02-s01-email-layout-compatibility`. Run `dotnet` from `src/`.
- The rendered HTML never contains `max-width`, `word-break`, `display:inline-block`, or a `<style>` block.
- `<body>` carries only `margin:0`.
- Card: cell `width="432"` plus `padding:24px`, 480 px in total. `border-radius` stays (card 8px, button 6px).
- Font style, exact value: `font-family:Arial,Helvetica,sans-serif;font-size:16px;line-height:1.5;color:#18181b;`
- `<wbr>` after every 10 characters of the visible URL. Split the raw URL first, then encode each piece. Never use a zero-width space.
- No change to texts, `.resx` files, `layout.txt`, or the plain-text body. No new dependency.
- Rules: `.agents/rules/backend.md`, `tests.md`, `csharp.md`, `csharp-style.md`.

## Review Focus

- A URL with `&`: a break inside `&amp;` would show broken text. Pinned in Task 1 with the `&` at every offset within a piece.
- The visible URL is copied by hand: it must equal the real link exactly. Pinned in Task 1 (joined pieces equal the URL).
- A future email kind added without tables or with old CSS: the Task 2 tests take their cases from `EmailKind`, so a new kind is covered without a new test.
- An email without a link (`AccountExists`) must not get an empty button or link table. Pinned in Task 2.
- An unfilled `{font}` slot would show up as invalid CSS. Covered by the existing assertion that the HTML contains no `{`.

## Files

- Modify: `src/server/modules/notifications/GameOver.Notifications.Application/Email/EmailRenderer.cs`
- Modify: `src/server/modules/notifications/GameOver.Notifications.Application/Email/Templates/layout.html`
- Modify: `src/tests/unit/GameOver.Notifications.UnitTests/Email/EmailRendererTests.cs`
- Modify: `docs/backlog/epics/E11-realtime-notifications.md`

Test command for Tasks 1 and 2, from `src/`:

```
dotnet test --project tests/unit/GameOver.Notifications.UnitTests/GameOver.Notifications.UnitTests.csproj
```

---

### Task 1: Button and visible link as tables

**Files:** `EmailRenderer.cs`, `EmailRendererTests.cs`

**Interfaces:**
- Produces, all `private` in `EmailRenderer`: `const string FontStyle` (value in Global Constraints), `static string ButtonHtml(string url, string text)`, `static string LinkHtml(string url)`, `static string BreakableHtml(string url)`. They take raw values and encode them with `_html`.

- [ ] **Step 1: Write the failing tests**

`Render_PutsButtonInTableCell_WhenVerification` renders `_link` in `Locale.Default` and asserts that `HtmlBody` contains, as one string:

```html
<td bgcolor="#2563eb" style="padding:12px 24px;border-radius:6px;font-family:Arial,Helvetica,sans-serif;font-size:16px;line-height:1.5;color:#18181b;"><a href="https://example.test/verify-email?token=abc" style="color:#ffffff;text-decoration:none;font-weight:bold;">Confirm email</a></td>
```

`Render_KeepsVisibleLinkInFixedTable_WhenVerification` asserts that `HtmlBody` contains `width="100%" style="table-layout:fixed;"` and `<td style="word-wrap:break-word;font-family:Arial`.

`Render_BreaksVisibleLinkWithoutChangingIt_WhenVerification`:

```csharp
[Test]
public void Render_BreaksVisibleLinkWithoutChangingIt_WhenVerification([Range(0, 9)] int padding)
{
    // Arrange
    var link = new Uri($"https://example.test/verify-email?a={new string('x', padding)}&token={new string('t', 43)}");

    // Act
    var email = EmailRenderer.Render(EmailKind.Verification, Locale.Default, link);

    // Assert
    var pieces = VisibleLink(email.HtmlBody).Split("<wbr>").Select(WebUtility.HtmlDecode).ToList();
    pieces.ShouldAllBe(piece => piece!.Length <= 10);
    string.Concat(pieces).ShouldBe(link.AbsoluteUri);
    email.HtmlBody.Split($"href=\"{WebUtility.HtmlEncode(link.AbsoluteUri)}\"").Length.ShouldBe(3);
}
```

`VisibleLink(string html)` is a private test helper: the text between `style="color:#2563eb;">` and the next `</a>`.

- [ ] **Step 2: Adapt the two tests that read the visible URL**

In `Render_ShowsLinkAsPlainTextInHtml_WhenVerification` and `Render_DoesNotExpandPlaceholderInsideValue`, compare against `email.HtmlBody.Replace("<wbr>", string.Empty)`. Their expected values do not change.

- [ ] **Step 3: Run the tests.** Expected: the three new tests fail because the markup is missing; all others pass.

- [ ] **Step 4: Implement**

`VerificationHtml(string url, string button, string linkLine, string expiry)` returns this, with `ButtonHtml` for the first table and `LinkHtml` for the second. `<...>` are encoded values, `<FontStyle>` is the constant:

```html
<table role="presentation" cellpadding="0" cellspacing="0" border="0">
<tr><td bgcolor="#2563eb" style="padding:12px 24px;border-radius:6px;<FontStyle>"><a href="<url>" style="color:#ffffff;text-decoration:none;font-weight:bold;"><button></a></td></tr>
<tr><td height="24"></td></tr>
</table>
<p style="margin:0;"><linkLine></p>
<table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" style="table-layout:fixed;">
<tr><td style="word-wrap:break-word;<FontStyle>"><a href="<url>" style="color:#2563eb;"><BreakableHtml(url)></a></td></tr>
<tr><td height="16"></td></tr>
</table>
<p style="margin:0 0 16px;"><expiry></p>
```

`BreakableHtml` splits with `url.Chunk(10)`, encodes each piece, and joins them with `<wbr>`. Name the 10 with a constant. The color `#2563eb` and the attributes `role="presentation" cellpadding="0" cellspacing="0" border="0"` appear in both helpers, so each is a `private const` too (`csharp-style.md`, Constants). Two things need a short "why" comment: pieces are encoded after the split so that no break lands inside an entity, and `table-layout:fixed` keeps the card from stretching in clients that drop `<wbr>`.

- [ ] **Step 5: Run the tests.** Expected: all pass.

### Task 2: Page and card as tables, guard test

**Files:** `layout.html`, `EmailRenderer.cs`, `EmailRendererTests.cs`

**Interfaces:**
- Consumes: `FontStyle` from Task 1.
- Produces: the layout slot `{font}`, filled in `HtmlSlots` with `FontStyle`.

- [ ] **Step 1: Write the failing tests**

Both use `[TestCaseSource(nameof(KindsAndLocales))]` and render `_link`.

`Render_BuildsPageFromTables_ForEveryKindAndLocale` asserts that `HtmlBody` contains `<body style="margin:0;">`, `<table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" bgcolor="#f4f4f5">`, and `<td width="432" align="left" style="padding:24px;font-family:Arial,Helvetica,sans-serif;font-size:16px;line-height:1.5;color:#18181b;">`, and does not contain `<div`.

`Render_UsesNoPoorlySupportedCss_ForEveryKindAndLocale` asserts that `HtmlBody` contains none of `max-width`, `word-break`, `display:inline-block`, `<style`.

Extend `Render_HasNoLink_WhenAccountExists` with `email.HtmlBody.ShouldNotContain("table-layout:fixed");` and `email.HtmlBody.ShouldNotContain("#2563eb");`.

- [ ] **Step 2: Run the tests.** Expected: both new tests fail for every kind and locale (`<div` and `max-width` are still in the layout).

- [ ] **Step 3: Replace `layout.html`** with the final markup from the spec, section Design, character for character, and add the `font` slot in `HtmlSlots`.

- [ ] **Step 4: Run the tests.** Expected: all pass.

### Task 3: Measure, look at it, document

**Files:** `docs/backlog/epics/E11-realtime-notifications.md`

- [ ] **Step 1: Render a real verification email.** With a temporary test in `EmailRendererTests.cs`, write `HtmlBody` for `Locale.Default` and the link `https://api.gameover.example/verify-email?token=Zk3vQ9xT1bWmN7rLpYc5HsDfGjK2aEuR8oVtXiB4n6M` to `.scratch/verification.html` in the worktree (git-ignored). Delete the temporary test afterwards and check `git diff` that it is gone.

- [ ] **Step 2: Get the score** from a throwaway Mailpit, not from the owner's running dev stack (PowerShell, from the worktree root):

```powershell
docker run -d --rm --name e11-f02-s01-check -p 127.0.0.1:28025:8025 "axllent/mailpit:v1.34.1@sha256:1c0beb8db617aa61841cfcbb166529a6c246f606059038e3b0bf08d609fbfb3d"
Start-Sleep 5
$body = @{ From = @{ Email = 'no-reply@example.test' }; To = @(@{ Email = 'probe@example.test' }); Subject = 'Verification'; Text = 'text'; HTML = [IO.File]::ReadAllText("$PWD\.scratch\verification.html") } | ConvertTo-Json -Depth 5
$sent = Invoke-RestMethod -Method Post http://127.0.0.1:28025/api/v1/send -ContentType 'application/json; charset=utf-8' -Body $body
(Invoke-RestMethod "http://127.0.0.1:28025/api/v1/message/$($sent.ID)/html-check").Total
```

Expected: about 92.2 supported, 6.9 partial, 0.8 unsupported (measured in the design session with the same markup). A clearly lower number means the markup differs from the spec: find the difference.

- [ ] **Step 3: Check phone width.** Open the message at `http://127.0.0.1:28025` and switch the HTML preview to the phone size. Without a browser tool, take a headless Edge screenshot of a page that shows `.scratch/verification.html` in a 360 px wide `iframe` (Edge windows cannot be that narrow) and look at the image. Expected: no sideways scrolling, the whole URL readable on several lines, the button intact. Say in the story notes which way was used. Then run `docker rm -f e11-f02-s01-check`.

- [ ] **Step 4: Update the story** in the backlog file. Keep the existing notes.
  - Status per `.agents/workflow.md`.
  - First criterion: replace `an inner table with a fixed `width` attribute carries the 480 px card` with `an inner table carries the 480 px card, with the fixed `width` attribute on its cell (432 px plus padding), so the card shrinks on a narrow screen`.
  - New notes, without a link to `docs/superpowers/`: the score before (70.8% supported, 26.7% partial, 2.5% unsupported) and after, with date and Mailpit version; the owner's decision of 2026-12-24 to put the width on the cell and the reason (on the table, the card is 497 px on a 360 px screen); the URL sits in a nested `table-layout:fixed` table with `<wbr>` and `word-wrap:break-word`, because the Gmail app does not support `<wbr>` reliably ([caniemail](https://www.caniemail.com/features/html-wbr/)) and Outlook for Android does not support `word-wrap` ([caniemail](https://www.caniemail.com/features/css-word-wrap/)); the visible URL stays because it helps when the button does not work or the link is opened on another device; `border-radius` stays because a client that ignores it only shows square corners; `margin:0` on `<body>` stays because without it the browser draws a white 8 px frame around the page, at the cost of one point of HTML Check; the card is now 480 px including padding, before it was really 528 px, because `max-width` did not include the padding; how phone width was checked; follow-up: check in real Gmail and Outlook once E11-F02 has chosen an email provider.

- [ ] **Step 5: Definition of done**, from `src/`:

```
dotnet build server.slnf
dotnet test --solution server.slnf
dotnet csharpier check .
dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj
```

Expected: no warnings, all tests pass, no formatting differences, no inspection findings. `server.slnf` tests need Docker.

# E09 Parent web panel

Goal: everything a parent does, from any device, phone first.

Architecture: [ADR-0007](../../architecture/decisions/0007-blazor-wasm-web-panel.md).

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E09-F01 | Panel shell | Blazor WASM app, sign-in with code + PKCE, navigation, responsive layout, localization (English, Russian), CSP | MVP | Must | E02-F05, E10-F02 |
| E09-F02 | Dashboard | Per child: time left today, active device, live updates | MVP | Must | E09-F01, E11-F01 |
| E09-F03 | Policy editor | Daily limits, allowed windows, limit mode, grants, lock now | MVP | Must | E05-F02 |
| E09-F04 | Usage reports | Per child per day for 7 and 30 days, per device breakdown | MVP | Must | E09-F01 |
| E09-F05 | Time request inbox | Live list of requests, approve or decline | MVP | Should | E05-F06 |
| E09-F06 | Devices screens | Pairing (enter code), account mapping, status, unpair, admin warning | MVP | Must | E04-F01 |
| E09-F07 | Family screens | Children, members, invitations, PINs, audit log | MVP | Must | E03-F01 |
| E09-F08 | Account settings | Profile, language, theme, external logins, sessions, export and deletion | MVP | Must | E02-F04 |
| E09-F09 | Alerts view | Tamper events and silent devices | MVP | Must | E08-F04 |
| E09-F10 | PWA and web push | Installable panel, web push notifications to parents | Post-MVP | Should | E09-F01 |

## Stories

### E09-F01-S01 Panel shell and sign-in
Milestone: M1 | Status: Todo | Depends on: E02-F05-S02, E02-F02-S01, E10-F01-S01

Acceptance criteria:
- Blazor WebAssembly app served by Caddy in the dev stack; sign-in through code + PKCE against the API; access token in memory only.
- Responsive layout usable at 360 px width; navigation: Family, Devices, Rules.
- All strings from resource files (English, Russian); language follows the browser.
- CSP without `unsafe-inline` for scripts.
- Footer shows a "Source code" link to the repository at the deployed commit SHA (AGPL section 13); the API exposes the commit SHA at `/api/v1/version`.
- `.razor` coverage of the inspection gate is checked (a planted violation in a component is reported) and the result is recorded in [ADR-0015](../../architecture/decisions/0015-code-inspection.md) (moved from E01-F04-S06).

### E09-F07-S01 Family setup screens
Milestone: M1 | Status: Todo | Depends on: E09-F01-S01, E03-F02-S01

Acceptance criteria:
- A parent without a family is guided to create one (name, time zone preselected from the browser).
- Children list with add, rename, avatar choice, remove (with confirmation).

### E09-F06-S01 Add a device
Milestone: M1 | Status: Todo | Depends on: E09-F01-S01, E04-F01-S02

Acceptance criteria:
- "Add PC" page: short install instructions, user code entry (accepts lowercase and spaces), device name; success shows the new device.
- The verification URL shown on the PC opens this page directly with the code prefilled.

### E09-F06-S02 Device list and account mapping
Milestone: M1 | Status: Todo | Depends on: E09-F06-S01, E04-F02-S01

Acceptance criteria:
- Device list with name and last sync time; device page lists Windows accounts with a child selector or "Not managed".
- Accounts with admin rights show an "admin" badge (full warning flow is M2).

### E09-F03-S01 Daily limit editor
Milestone: M1 | Status: Todo | Depends on: E09-F07-S01, E05-F02-S01

Acceptance criteria:
- Per child: a limit per weekday (hours and minutes, or unlimited), "same every day" shortcut, save with validation messages.
- Shows today's usage and time left, computed with the shared policy engine from server data.

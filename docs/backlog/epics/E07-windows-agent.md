# E07 Windows agent UI

Goal: what the child (and a parent at the PC) sees: clear, friendly, themeable, and without authority.

Architecture: [ADR-0006](../../architecture/decisions/0006-avalonia-agent-ui.md), [overview](../../architecture/overview.md) sections 6.5, 8.4a.

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E07-F01 | Agent shell and IPC | Avalonia app, named pipe client, idle reporting, heartbeat | MVP | Must | E06-F08 |
| E07-F02 | Tray and remaining time | Tray icon with time left today, popup with today's schedule | MVP | Must | E07-F01 |
| E07-F03 | Warnings | Notifications at 15, 5, 1 minutes | MVP | Must | E07-F01 |
| E07-F04 | Time-is-up overlay | Topmost full-screen overlay on all monitors, focus reassertion, confirms visibility to the service | MVP | Must | E07-F01 |
| E07-F05 | PIN prompt | Parent PIN entry on the overlay or from the tray, duration choice | MVP | Must | E07-F04, E06-F09 |
| E07-F06 | Request more time | Button on overlay and tray, status of the request | MVP | Should | E07-F04, E05-F06 |
| E07-F07 | Pairing UI | Show device code and URL during pairing, success state | MVP | Must | E04-F01 |
| E07-F08 | Agent theme and language | Child chooses a theme; language follows Windows or parent setting | MVP | Must | E10-F03 |

## Stories

### E07-F01-S01 Agent shell and IPC
Milestone: M1 | Status: Todo | Depends on: E06-F08-S01, E10-F01-S01

Acceptance criteria:
- Avalonia app without a main window, with a tray icon, using generated theme resources.
- Connects to the service's named pipe, exchanges versioned JSON messages (contract in `GameOver.Windows.Contracts`, the only client project besides `Shared.Theming` that the agent references), sends a heartbeat every 5 seconds, reconnects after service restart.
- The service tracks the agent heartbeat per session.
- Only one agent instance per session (second start exits).
- Tray tooltip shows time left for the current user when the account is mapped.
- Tray menu has "About" with version, license, and a link to the source at the installed commit.

Notes: pipe ACL and client validation are M2 (E08-F01). The protocol must already treat agent messages as requests only. Define how pipe messages reach the UI thread (Avalonia dispatcher), how pending operations are cancelled on disconnect or shutdown, and the lifetime of view models for windows that open and close repeatedly (tray popup, overlay). The service starts the agent and restarts it on exit (E06-F08-S01): the one-instance rule must not let a copy started by the child replace or block the agent started by the service. The agent can start before the taskbar exists, so the tray icon must cope with that.

### E07-F07-S01 Pairing UI
Milestone: M1 | Status: Todo | Depends on: E07-F01-S01

Acceptance criteria:
- In an administrator session on an unpaired PC, the agent opens a window with the user code, the panel URL, and a QR code of the URL; it updates when the code is renewed and shows success when paired.
- Agents in standard user sessions show "This PC is not set up yet" in the tray only.
- After pairing, the success state shows which family the PC joined, so a parent can notice that someone else confirmed the code ([RFC 8628, section 5.5](https://www.rfc-editor.org/rfc/rfc8628#section-5.5)).
- A local administrator can reset the pairing and start again; a standard user cannot.

Notes: the API does not yet tell the PC anything that identifies the family to a person. This story adds it.

### E07-F04-S01 Time-is-up overlay
Milestone: M1 | Status: Todo | Depends on: E07-F01-S01

Acceptance criteria:
- On command from the service, a borderless, topmost, full-screen window covers every monitor, re-asserts focus when lost, and cannot be closed with Alt+F4 or Escape.
- The agent confirms to the service that the overlay is visible, and hides it on command.
- Text and layout use theme tokens and resource strings (English and Russian).

Notes: PIN prompt and "request more time" buttons are M2.

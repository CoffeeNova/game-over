# ADR-0006: Avalonia for the Windows agent UI

Status: Proposed

## Context

The agent needs a tray icon, notifications, a full-screen overlay, and runtime theme switching. One instance runs per logged-in user, so memory per instance matters. The code base is C#.

## Decision

Avalonia UI. Themes are Avalonia resource dictionaries generated from design tokens and swapped at runtime.

## Alternatives

- WPF: mature, best known to AI agents, Windows only. Acceptable fallback; XAML knowledge transfers.
- WinUI 3: full custom themes are harder to swap at runtime.
- WebView2-based UI (Blazor Hybrid or Tauri): shares UI code with the web panel, but each instance loads a browser engine, and the overlay is harder to harden.

## Consequences

- Same theme tokens as the web panel through generation.
- Possible reuse for a macOS or Linux agent later.

# ADR-0005: Windows client as service plus per-session agent

Status: Proposed

## Context

Several children may share one PC with separate Windows accounts, possibly logged in at the same time (fast user switching). The child must not be able to stop enforcement. Idle detection (`GetLastInputInfo`) works only inside the user's own session. A Windows service runs in session 0 and cannot show UI.

## Decision

- A .NET Windows service running as LocalSystem is the single authority: session tracking via `SERVICE_CONTROL_SESSIONCHANGE` and WTS APIs, accounting per Windows SID, policy evaluation, enforcement (logoff via `WTSLogoffSession`), local state, sync, tamper detection.
- An agent process runs in every interactive session, launched by the service with the session user's token. It renders UI and reports idle time. It has no authority.
- They talk over a named pipe with an ACL; the service validates the client binary.

## Alternatives

- Agent only (per-user startup app): trivially killed by the child.
- Kernel driver: needs Microsoft-signed driver ([policy](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/kernel-mode-code-signing-policy--windows-vista-and-later-)), high stability risk. Not for MVP.
- C++ or Rust: harder to reverse engineer, much slower to build with one developer.

## Consequences

- Enforcement survives agent termination.
- Requires careful testing of session edge cases: fast user switching, lock and unlock, sleep and hibernate, remote desktop, updates and reboots.
- Children must be standard users for the protection to hold.

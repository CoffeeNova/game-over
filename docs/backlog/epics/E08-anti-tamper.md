# E08 Anti-tamper

Goal: a child with a standard Windows account cannot bypass limits with common methods, and parents learn about attempts.

Architecture: [security](../../architecture/security-and-privacy.md) section 3.

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E08-F01 | IPC hardening | Pipe ACL, client path and signer validation, agent commands limited to requests | MVP | Must | E07-F01 |
| E08-F02 | Clock and time zone tamper detection | Detect wall clock jumps and time zone changes, ignore them for accounting, report events | MVP | Must | E06-F03 |
| E08-F03 | Service protection | Service DACL, recovery, Safe Mode registration, uninstall reporting | MVP | Must | E06-F01 |
| E08-F04 | Tamper events and alerts | Report events to the server, show in the panel, email parents | MVP | Must | E06-F06, E11-F02 |
| E08-F05 | Device silent alert | Alert parents when a paired device has not synced for a configurable period | MVP | Should | E04-F03 |
| E08-F06 | Binary hardening | Obfuscation or Native AOT for release builds, no embedded secrets | MVP | Should | E06-F01 |
| E08-F07 | Bypass test suite | Checklist of bypass attempts from the security doc, scripted where possible on Windows VMs, run before each release | MVP | Must | E06-F04, E08-F01 |

Notes on E08-F01: the agent runs with the unfiltered environment of its user, so a child can change its behavior, for example through `DOTNET_` variables. A valid path and signature of the agent do not prove that its behavior is unmodified ([ADR-0005](../../architecture/decisions/0005-windows-client-service-agent.md)).

---
paths: "src/Windows/**, tests/Windows/**"
---

# Windows client rules

- The service is the only authority. The agent may display, report idle time, and forward requests. It must never be able to grant time, change policy, or disable enforcement.
- Use the shared policy engine for all "time left / allowed now" decisions. No duplicate logic in the service or agent.
- Time accounting uses `QueryUnbiasedInterruptTime` (monotonic, excludes sleep) plus server time from the last sync. Never use the device wall clock or time zone for limits.
- Identify users by SID, never by user name.
- Local state: SQLite in the service's ProgramData folder with an ACL for SYSTEM and Administrators only. Credentials protected with DPAPI machine scope. State protected with HMAC.
- Named pipe: explicit ACL; validate the connecting process before trusting messages.
- Offline-first: every network call may fail; queue and retry with idempotent IDs.
- P/Invoke: use source-generated `LibraryImport`, check every return value, cover with tests where possible.
- Test session edge cases for every enforcement change: fast user switching, lock/unlock, sleep/hibernate, reboot, RDP, agent killed, network loss, clock change.
- UI uses theme tokens only, no literal colors or sizes.

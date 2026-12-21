## M1 designer ready 2026-12-21T00:24Z

Story branch: feat/e06-f05-s01-protected-local-storage
Spec: docs/superpowers/specs/2026-12-21-protected-local-storage-design.md
Plan: docs/superpowers/plans/2026-12-21-protected-local-storage.md
Open decisions: none. Every decision is in the spec (D1 to D7, Approvals). Stop and ask here when a plan step says "stop and report" (CI elevation, package licenses, #:project in dev-install.cs).

## M2 designer answers 2026-12-21T10:29Z

Spec and plan updated after a security review (owner approved): pull feat/e06-f05-s01-protected-local-storage before continuing.
Main changes: handle-based data root work (sanitize the tree before the root ACL propagates, rename a foreign root aside, link-safe POSIX delete, privileges restored after use); new outcomes and NotDirectory reason; RedirectionGuard returns a result (service warns and continues, dev-install refuses); Developer Mode warning; single-instance lock file service.lock; migration clears a stale __EFMigrationsLock row and migrates only when pending, 5-minute timeout; DPAPI adapter refuses impersonation; fitness rule against DataProtectionScope.LocalMachine. Tasks 1 to 5, 7, 8, 9 changed; Task 6 unchanged. If you already implemented parts of the old Task 1 or 2, align them with the new interfaces.

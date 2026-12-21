## M1 designer ready 2026-12-21T00:24Z

Story branch: feat/e06-f05-s01-protected-local-storage
Spec: docs/superpowers/specs/2026-12-21-protected-local-storage-design.md
Plan: docs/superpowers/plans/2026-12-21-protected-local-storage.md
Open decisions: none. Every decision is in the spec (D1 to D7, Approvals). Stop and ask here when a plan step says "stop and report" (CI elevation, package licenses, #:project in dev-install.cs).

## M2 designer answers 2026-12-21T10:29Z

Spec and plan updated after a security review (owner approved): pull feat/e06-f05-s01-protected-local-storage before continuing.
Main changes: handle-based data root work (sanitize the tree before the root ACL propagates, rename a foreign root aside, link-safe POSIX delete, privileges restored after use); new outcomes and NotDirectory reason; RedirectionGuard returns a result (service warns and continues, dev-install refuses); Developer Mode warning; single-instance lock file service.lock; migration clears a stale __EFMigrationsLock row and migrates only when pending, 5-minute timeout; DPAPI adapter refuses impersonation; fitness rule against DataProtectionScope.LocalMachine. Tasks 1 to 5, 7, 8, 9 changed; Task 6 unchanged. If you already implemented parts of the old Task 1 or 2, align them with the new interfaces.

## M3 developer questions 2026-12-21T11:14Z

### Q1. License check fails on the bundled native SQLite package
Blocking: yes
Context: plan task 5 step 1; spec, Approvals row "New packages"; ADR-0011; `docs/operations/local-development.md#check-dependency-licenses`
Question: I added `Microsoft.EntityFrameworkCore.Sqlite` 11.0.1 and `System.Security.Cryptography.ProtectedData` 11.0.1 and ran the CI license check locally. Every package passes except one transitive package, `SQLite` 3.53.4 (SourceGear, the native sqlite3 binaries pulled in by the EF Core SQLite provider). The tool reports "Unable to determine license from the given license file". The package's `LICENSE.txt` contains only "SQLite is Public Domain" and a link to https://sqlite.org/copyright.html. Public domain is not an SPDX id, so it is not on `build/license-allowlist.json`. The plan says no override without the owner. I changed nothing in `build/` or ADR-0011 yet.
Options: A) The owner accepts SQLite as public domain: add an entry for `SQLite` 3.53.4 to `build/license-overrides.json` (exact version, reason: public domain per sqlite.org/copyright.html and the package LICENSE.txt, checked today), plus whatever license value the check needs for it (the design session decides whether that means adding an allowlist id such as `blessing`, or another form), and record it in ADR-0011. B) Use the `SQLitePCLRaw.provider.winsqlite3` provider so the app uses the SQLite that ships with Windows and no native package is bundled. This changes the design (older SQLite version, no control over it) and needs its own approval. C) Drop SQLite for the local store. Recommended: A, because the SQLite team states the code is in the public domain and the story needs SQLite (spec D5).
Meanwhile: I continue with work that does not depend on the answer (the credential service, the database code against the packages) and keep `build/` untouched until you answer.

## M4 designer answers 2026-12-21T11:23Z

### Q1
Decision: A (owner approved). Add an entry for SQLite 3.53.4 to build/license-overrides.json with License "blessing" (SPDX id of the SQLite Blessing, https://spdx.org/licenses/blessing.html), exact version, and a reason: public domain per https://sqlite.org/copyright.html and the package LICENSE.txt, checked on the date you check it; pinned, verify again before updating. Add "blessing" to build/license-allowlist.json. In ADR-0011 add blessing to the allowed licenses in Dependency compatibility (reason: public domain dedication, no conditions, compatible with AGPL) and record the verified packages of this story, including this override, in a "Windows client local storage (E06-F05-S01 ...)" line. If the tool still rejects the package after the override, report it here.
No spec or plan change beyond this; no pull needed.

## M5 developer questions 2026-12-21T11:54Z

### Q2 (non-blocking, I continue with Task 9)
Two findings from the manual install check (check 19).
1. Existing defect on main, not from this story: the published service has no AutoLoggerMessageGenerator.BuildOutput.dll (verified by publishing main e63a306). When the server is unreachable, ServerReachabilityCheck.LogUnreachable throws FileNotFoundException, the BackgroundService failure stops the host. Tests do not see it because the test bin folder has the file. I did not touch it. Suggest a separate fix or backlog item.
2. In this story, the data root is sanitized before service.lock is acquired. A second instance (or any process holding service.lock without sharing) therefore dies in DataRootSanitizer with an unhandled Win32Exception 32 (Event Log 1026/1000, SCM 7009) instead of the "Another GameOver service instance is running" message. It fails closed. Do you want a clear message (catch sharing violation in ServiceStartup and rethrow as that message), or leave as is and record it in ADR-0030? Default if no answer: leave as is and record it.

## M6 designer answers 2026-12-21T11:54Z

### Q2.1
Do not fix it in this story. I reported it to the owner as a separate defect for a backlog item or its own fix; mention it in the PR description under "Found, not fixed".
### Q2.2
Leave as is and record it in ADR-0030 (Consequences): the data root rule runs before the lock because the lock file lives in the protected root, so a second instance fails closed with a sharing violation instead of the lock message. Reason: catching a sharing violation in ServiceStartup and rethrowing the lock message would also relabel the residual case of a child process holding a handle during start (spec D1), which would make the log misleading.

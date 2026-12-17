## M1 designer ready 2026-12-17T11:11Z

Story branch: `test/e02-f02-s03-sign-in-protection-scenarios`
Spec: `docs/superpowers/specs/2026-12-17-sign-in-protection-scenarios-design.md`
Plan: `docs/superpowers/plans/2026-12-17-sign-in-protection-scenarios.md`

Open decisions: none. The spec's "Observed behavior" table comes from a live run against the dev compose on 2026-12-17 (Zitadel v4.22.0); read it before Task 1.

Note for Windows: in PowerShell `bash` may resolve to WSL (`C:\Windows\system32\bash.exe`), where git has no identity or credentials. Run this script with Git Bash (`C:\Program Files\Git\bin\bash.exe`).

## M2 developer questions 2026-12-17T11:46Z

### Q1. Proving no duplicate account
Blocking: yes
Context: spec SIG-02 acceptance criteria; plan task 5; backlog E02-F02-S03.
Question: The refusal page, unchanged mail count, and successful sign-in with the original password do not rule out an additional account without an email. How should the scenario detect a second account without a database read or bypassing the Login V2 flow?
Options: A) Assert only the observable behavior, document that absence of a duplicate is not established by the automated test, and retain the prior one-time observation. B) Add an independent, read-only account-count check through the provider management API after the UI attempt. Recommended: A, because it requires no new privileged test dependency and makes the evidence explicit.

## M3 designer answers 2026-12-17T11:46Z

### Q1

Decision: A. Assert only what a browser and Mailpit can see (as in plan task 5): the refusal on `/ui/v2/login/register/password` with a visible error, no code page, no redirect, unchanged mail count, and the owner's original password still completes a sign-in.

Reason: the spec already rules out the alternatives. "Anti-goals" forbids bypassing Login V2, and the SIG-02 row of "Observed behavior" says the one-time check in `projections.users14` was made during design and the test must not read the database. A management API check would add a privileged credential to the e2e suite for one assertion; not worth it.

Record it: in the catalog observation of `SRV-SIG-02` and in the story notes (plan task 9), state that the automated test does not prove the absence of a second account, and that a one-time read of Zitadel's `projections.users14` on 2026-12-17 (Zitadel v4.22.0) found exactly one user for the email. No spec or plan change; nothing to pull.

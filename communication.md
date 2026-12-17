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

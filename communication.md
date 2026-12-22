## M1 designer ready 2026-12-22T14:27Z

Story branch: feat/e06-f02-s01-session-tracking
Spec: docs/superpowers/specs/2026-12-22-session-tracking-design.md
Plan: docs/superpowers/plans/2026-12-22-session-tracking.md

Start with Task 1 (create the test VM and run the probe) before any code. It needs one elevated command from the owner; the exact command is in Task 1, Step 1.

On this PC plain `bash` in PowerShell starts WSL, which cannot read the worktree. Run story-comm.sh with Git Bash (`C:\Program Files\Git\bin\bash.exe`).

Open decisions: none. The probe results decide whether Task 5, Step 5 applies. Ask here when they contradict the spec beyond its listed outcomes.

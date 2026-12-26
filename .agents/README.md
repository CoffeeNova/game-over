# .agents

AI agent documentation. Start at `/AGENTS.md`.

| File | Purpose |
|---|---|
| `project-context.md` | System summary, principles, glossary |
| `workflow.md` | Work items, definition of done, documentation and commit rules |
| `rules/backend.md` | Server and shared code |
| `rules/csharp.md` | C# language version and feature preferences (`.cs`, `.razor`) |
| `rules/csharp-style.md` | Owner's C# house style: errors as unions, structure, naming, tests, formatting |
| `rules/windows-client.md` | Windows service and agent |
| `rules/web.md` | Parent web panel |
| `rules/deploy.md` | Containers, CI, infrastructure |
| `skills/pr-review/SKILL.md` | Manual PR review (`@pr-review [PR number]`): architecture, rules, naming, performance; posts a COMMENT review after owner approval |
| `skills/pr-feedback/SKILL.md` | Address PR review comments (`@pr-feedback [PR number]`): fix or argue each comment, commit the fixes, reply, and resolve the threads that are dealt with |
| `skills/next-story/SKILL.md` | Which story to take next (`@next-story`, or `next-story.sh` in its folder to ask a cheap model): ready stories, what they unblock, stale statuses |
| `skills/start-story/SKILL.md` | Design a story (`@start-story <story ID>`): branch, brainstorming, spec, checked plan, commit, push; then listens on the channel branch and answers the developer. No implementation, unless the owner asks for the whole story in one session: then it also implements, pushes, and opens the PR |
| `skills/implement-story/SKILL.md` | Implement a designed story (`@implement-story <story ID>`) on any model or tool: questions in batches through the channel branch, waits for answers itself, definition of done, commits |
| `scripts/story-comm.sh` | Channel between the design and developer sessions of a story: branch `comm/<story ID>`, `init`, `send`, `wait` |
| `skills/review-loop/SKILL.md` | Review and fix rounds on a PR (`@review-loop [PR number]`): up to three rounds plus a final check, fresh Opus reviewer and Sonnet fixer subagents that argue disputed findings; runs without the owner until the final report |
| `skills/security-design-audit/SKILL.md` | Security audit of a story's spec and plan before coding (`@security-design-audit [story ID]`), in the `start-story` session: an Opus auditor looks for weaknesses in the design, the owner decides how to close them, one repeat audit |
| `skills/security-audit/SKILL.md` | Extra security audit of a story's PR (`@security-audit [PR number]`), usually after `review-loop` in the same session: an Opus auditor judges the security approach; passed, fixed in the PR with one more review round, or, after the owner confirms, the story is replaced |
| `skills/manual-test/SKILL.md` | Test a server feature by hand (loaded by the model itself): test environment, parents, simulated PCs, and requests through `deploy/compose/scripts/dev-test.cs`, failure recipes, report |
| `skills/manual-test-plan/SKILL.md` | Manual test plan for a story or PR (`@manual-test-plan [PR number or story ID]`): scenarios for another agent to run, written to `.scratch/` |

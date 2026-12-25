# Workflow

## Work items

- Hierarchy: Epic (`E01`) > Feature (`E01-F01`) > Story (`E01-F01-S01`). Files live in `docs/backlog/`.
- Release tags on features: `MVP`, `Post-MVP`. Priority inside MVP: `Must`, `Should`, `Could`.
- Pick a story whose dependencies are done. If a story is unclear or conflicts with the architecture, stop and ask the owner instead of guessing.
- Story flow, one session each: `next-story`, `start-story` (design, no code, unless the owner asks for the whole story in one session), `implement-story`, `review-loop`. Stories that need extra security care also get `security-design-audit` in the `start-story` session, before coding, and `security-audit` in the `review-loop` session. Skills are in `.agents/skills/`; the two sessions talk through the branch `comm/<story-id>` with `.agents/scripts/story-comm.sh` and wait for each other without the owner; the owner is asked only for decisions, never to carry text.

## Before coding

1. Read the story, its feature, and the linked architecture sections.
2. Load matching `.agents/rules/*.md`.
3. Write down verifiable acceptance checks (tests) before implementation.
4. Agree new conventions with the owner before using them. Conventions are only what `.agents/rules/`, ADRs, and `docs/architecture/` state; existing code is not a precedent. When the work needs a pattern, library, or coding style they do not cover (for example how to write log calls), propose it with alternatives, wait for the owner's decision, then record the decision in the matching rules file or ADR.
5. Before adding a type, helper, test host, or specification, search `src/` for its name, synonyms, and key calls; extend the existing one instead of copying it. A copy needs a stated reason in the PR.

## Definition of done

- Acceptance criteria of the story are met and covered by automated tests.
- Build, tests, and formatters pass locally.
- No new warnings in touched projects.
- The code inspection gate passes: `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`, run from `src/` (one to two minutes, [ADR-0015](../docs/architecture/decisions/0015-code-inspection.md)). Fix findings; do not suppress them except with `// ReSharper disable once <Rule> : <reason>`, and never weaken the test or `.editorconfig` severities to get green.
- Docs updated when behavior, configuration, API, data, or architecture changed (overview, ADR, security, cost model, runbooks).
- A story that adds or changes a user flow writes or updates its e2e scenarios in `docs/operations/test-scenarios/e2e/` (server and panel separately, format in its README); once the matching E15 harness exists, it also automates them.
- Story status updated in the backlog file.

## Documentation duties

- `docs/` is for humans: architecture, product, backlog, operations.
- `.agents/` is for agents: context and rules. Keep it terse; no duplication of `docs/`, link instead.
- New architecture decision: add an ADR and update the index in `docs/architecture/decisions/README.md`.

## Branches and commits

- Create a branch with `git switch -c <name> --no-track origin/main`. "Branch from main" means the start point, never tracking `origin/main`.
- A local branch's upstream is always the remote branch with the same name. First push: `git push -u origin <name>`. If a branch tracks a differently named branch, run `git branch --unset-upstream` before any push.
- Never push to `main` directly; changes reach `main` through pull requests. The story skills push only the story branch (`start-story`, `security-design-audit`, `review-loop`, `security-audit`, and `implement-story` only when the owner asks) and the channel branch `comm/<story-id>` (`story-comm.sh`). `start-story` also opens the PR when the owner asks it to do the whole story in one session.
- Do not commit unless the owner asks or you work in a dedicated worktree.
- Message format: Conventional Commits subject in imperative mood, optional body of past-tense bullets. No test counts or "tests pass" statements.

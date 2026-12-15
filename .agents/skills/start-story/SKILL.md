---
name: start-story
description: Use when the owner starts a backlog story of this repository by its ID (for example E06-F01-S01) and wants to design it, or asks to answer the developer's questions file of a story designed in this session.
disable-model-invocation: true
---

# Start story

You design a story with the owner and hand it over to a developer agent in another session, often on another model or PC. You produce a branch, a spec, a checked plan, and a commit. You never implement the story: no production code, no tests, no project files.

Input: a story ID. Extra text from the owner is a focus or constraint to honor. Talk to the owner in the language they write in; write all files in English.

## 1. Read

1. `AGENTS.md` and what it links to, as for any work.
2. The story in `docs/backlog/epics/`, its feature and epic, every ADR it links, and the `docs/architecture/` sections it touches. Also `docs/architecture/security-and-privacy.md` when the story touches auth, tokens, PINs, IPC, or child data.
3. Confirm every story in `Depends on` is done (status `Done` or a merged PR with its ID: `gh pr list --state merged --search "<ID>"`).

Stop and ask the owner when the story is unclear, conflicts with the architecture, or needs a convention no rule or ADR covers (`.agents/workflow.md`, Before coding).

## 2. Branch

```
git fetch origin
git switch -c <type>/<story-id>-<short-kebab-title> --no-track origin/main
```

The whole name is lowercase (`feat/e03-f01-s02-pairing-code`). Use the branch for the rest of the session. Never push, never touch PRs, remote branches, or tags.

## 3. Brainstorm and spec

Run the superpowers brainstorming skill with the owner. The owner wants to take part in every design decision: ask, do not decide silently.

Write the spec to `docs/superpowers/specs/YYYY-MM-DD-<topic>-design.md`. Its first line under the title is `Story: <story-id>`, so other skills find it by grep. The spec contains:

- Acceptance criteria mapped to the tests that will prove them, written before implementation. Security-sensitive parts get negative and cross-family tests.
- Every decision taken with the owner, with its reason. The developer cannot ask you about what is not written down.
- What needs an ADR, a rules change, a new dependency, a new kind of child data, or hosting cost, marked as approved by the owner or open.

## 4. Plan

Run the superpowers writing-plans skill. The plan file name uses the same topic as the spec, and its header names the story ID and the spec path. Stay within the story's scope; existing code is not a precedent, follow the rules and ADRs.

Skip the skill's execution-method offer and do not start any execution skill: a developer agent implements the plan in another session.

## 5. Plan check

Dispatch a read-only subagent on a mid-tier model (in OpenCode `claude-agent/sonnet`; in other tools the mid-tier model available) with this task:

> Compare the plan `<plan path>` with the spec `<spec path>`, the ADRs and `docs/architecture/` sections they cite or touch, and every `.agents/rules/*.md` file whose `paths` match files the plan creates or changes. Also search `src/` for each type, helper, test host, or specification the plan adds (`.agents/workflow.md`, Before coding, step 5). Report only problems, each with the plan task, the conflicting source (file and section), and one sentence: a contradiction between plan and spec, a plan step that breaks a rule or ADR, a spec requirement without a plan task, an existing type the plan duplicates, a value or name that differs between tasks. Do not suggest designs. Do not edit files.

Fix the problems whose answer is clear from the spec and the sources. Bring the rest to the owner in one message, most important first, then update spec and plan with the answers.

## 6. Commit and hand over

Invoking this skill is the owner's request to commit the spec and plan:

```
git add <spec> <plan>
git commit -m "docs: Add <story-id> spec and plan"
```

Do not push. Report: branch, spec and plan paths, the decisions still open (if any), and the next step: `implement-story <story-id>` in a new session.

## Answer mode

Later in this session the owner may say that the developer asked questions. The questions file is `docs/superpowers/notes/<story-id>-questions.md` (lowercase ID).

1. If the owner says the developer works on another PC, run `git pull --ff-only` first.
2. Answer every entry with status `open`: write the answer under it and set the status to `answered`. When the answer needs the owner (it changes behavior, scope, a convention, or anything listed in step 3), ask the owner first and write their answer.
3. When an answer changes a decision, update the spec or plan too, so they stay the source for the developer. Tell the owner which answers belong in an ADR, a rules file, or the story notes later.
4. Commit the questions file and any changed spec or plan (`docs: Answer <story-id> questions`). Do not push; tell the owner to push when the developer works on another PC.

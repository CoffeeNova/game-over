---
name: implement-story
description: Use when the owner asks to implement a backlog story of this repository from its committed spec and plan, by story ID (for example E06-F01-S01).
disable-model-invocation: true
---

# Implement story

You implement a story that was designed in another session. The spec and plan carry the design; the designer is not in this conversation. Questions for the designer go through a questions file, in batches, never one by one.

Input: a story ID. Extra text from the owner is a focus or constraint to honor. Talk to the owner in the language they write in; write all files in English.

This skill also runs outside OpenCode (for example in GitHub Copilot, when the owner says to read this file and follow it). Where a step names a tool you do not have, use the closest one you have.

## 1. Set up

1. Read `AGENTS.md` and what it requires before coding, including every `.agents/rules/*.md` file whose `paths` match files you will touch.
2. Find the branch: `git fetch origin`, then the local or remote branch whose name contains the lowercase story ID. Check it out and run `git pull --ff-only` when it tracks a remote branch. If the working tree has uncommitted changes from something else, stop and tell the owner.
3. Find the spec and plan: `git grep -l "<story-id>" -- docs/superpowers/specs docs/superpowers/plans`. Exactly one of each must match; otherwise stop and tell the owner what you found.
4. Read the spec, the plan, the story in `docs/backlog/epics/`, and the ADRs they cite.
5. Read the questions file `docs/superpowers/notes/<story-id>-questions.md` if it exists. Answered entries override the spec and plan.

## 2. Ask once, before coding

Read the whole plan against the spec, the ADRs, the rules, and the code it changes before you write anything. Look for contradictions, steps that break a rule or ADR, missing decisions, and types the plan adds that already exist in `src/`.

If you find any, write them all to the questions file (format below), then stop and tell the owner: how many questions, how many block the start, and that they go to the design session (`start-story` answer mode). If the owner works on another PC, commit the file (`docs: Ask <story-id> questions`) and ask the owner to push it. Resume when the owner says the answers are in: pull, read them, continue.

## 3. Implement

Implement the plan task by task with the superpowers executing-plans skill. If the owner chooses subagent-driven execution and your tool has subagents, use the superpowers subagent-driven-development skill instead.

- Stay within the story's scope. Existing code is not a precedent: follow the rules and ADRs.
- Delegate read-only exploration and build or test runs to cheaper subagents when your tool has them.
- A new question that does not block you: add it to the file with the assumption you took (`Assumed:`), and continue. One that blocks you (it changes behavior, security, data, an API contract, or anything that needs an ADR or the owner's approval): add it, stop, and tell the owner.
- Anything that adds a dependency, a convention, an ADR, a new kind of child data, or hosting cost needs the owner's OK, even if the plan has it.

## 4. Definition of done

Run the definition of done from `AGENTS.md` and `.agents/workflow.md` from `src/` (build, tests, architecture tests, CSharpier, inspection gate) and read the output yourself. Also update, where the change calls for it: docs, the OpenAPI document plus `bruno/`, e2e scenarios, `.agents/rules/tests.md` for new reusable test helpers, and the story status in the backlog. Report failures as they are.

## 5. Commit

Invoking this skill is the owner's request to commit on the story branch. Commit per plan task or per logical change, in the commit format of the user-level instructions. Never push, never touch PRs, remote branches, or tags.

## 6. Report

Stop and report:

- What changed, by area.
- Acceptance criteria mapped to their tests.
- Verification commands and their results.
- Deviations from the plan, and assumptions from the questions file that the designer has not confirmed yet.
- Open questions and follow-ups.
- Branch and commit list.

Next steps for the owner: push, open the PR, then `review-loop <PR>` in a new session.

## Questions file format

`docs/superpowers/notes/<story-id>-questions.md`, lowercase ID. Create it when you have the first question. Append; never renumber or delete entries.

```
# <story-id> questions

## Q1. <short title>
Status: open | Blocking: yes
Context: plan task 3; spec, section "Tokens"; ADR-0024
Question: <what is unclear or conflicting, and why it matters>
Options: A) <option>. B) <option>. Recommended: A, because <reason>.
Assumed: <only for non-blocking questions: what you did meanwhile>
Answer:
```

The designer fills `Answer:` and sets `Status: answered`.

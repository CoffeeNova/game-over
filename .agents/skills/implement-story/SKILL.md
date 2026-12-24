---
name: implement-story
description: Use when the owner asks to implement a backlog story of this repository from its committed spec and plan, by story ID (for example E06-F01-S01).
disable-model-invocation: true
---

# Implement story

You implement a story that was designed in another session. The spec and plan carry the design; the designer is in another conversation and listens on a channel branch. Questions for the designer go through that channel, in batches, never one by one, and you wait for the answers yourself: the owner carries nothing.

Input: a story ID. Extra text from the owner is a focus or constraint to honor. Talk to the owner in the language they write in; write all files in English.

This skill also runs outside OpenCode (for example in GitHub Copilot, when the owner says to read this file and follow it). Where a step names a tool you do not have, use the closest one you have.

## 1. Set up

1. Read `AGENTS.md` and what it requires before coding, including every `.agents/rules/*.md` file whose `paths` match files you will touch.
2. Find the branch: `git fetch origin`, then the local or remote branch whose name contains the lowercase story ID. Check it out and run `git pull --ff-only` when it tracks a remote branch. If the working tree has uncommitted changes from something else, stop and tell the owner.
3. Find the spec and plan: `git grep -l -E "^Story: <story-id>[[:space:]]*$" -- docs/superpowers/specs docs/superpowers/plans` (the whole line, so documents of other stories that only mention the ID do not match; `[[:space:]]*` allows a CRLF working copy). Exactly one of each must match; otherwise stop and tell the owner what you found.
4. Read the spec, the plan, the story in `docs/backlog/epics/`, and the ADRs they cite.
5. Read the channel: `bash .agents/scripts/story-comm.sh wait <story-id> developer 30` prints the designer's `ready` message and any answers. The branch name is the `Communication:` line of the spec. If the channel does not exist (exit 2 after one try), stop and tell the owner that the design session has not published the story.

## 2. Ask once, before coding

Read the whole plan against the spec, the ADRs, the rules, and the code it changes before you write anything. Look for contradictions, steps that break a rule or ADR, missing decisions, and types the plan adds that already exist in `src/`.

If you find any, send them all in one message (format below) and wait for the answers, with no help from the owner:

1. `bash .agents/scripts/story-comm.sh send <story-id> developer questions`, the body on stdin.
2. If at least one question blocks the start, listen: `bash .agents/scripts/story-comm.sh wait <story-id> developer 14400`. Exit 0 prints the answers; exit 2 means 4 hours of silence: stop and tell the owner. In a tool with background commands (OpenCode, Copilot terminal background mode), run it in the background with a command timeout of at least 4 hours, end your turn, and do not poll: the completion arrives as a notification and waiting costs no tokens. In a tool without them, use a short limit that fits its command timeout (for example 90) and run it again on exit 2.
3. Pull the story branch (`git pull --ff-only`): an answer may have changed the spec or plan. Answered entries override the spec and plan. Continue.

If every question is non-blocking, do not wait: send the message with the assumptions and continue to step 3.

## 3. Implement

Implement the plan task by task with the superpowers executing-plans skill. If the owner chooses subagent-driven execution and your tool has subagents, use the superpowers subagent-driven-development skill instead.

- Stay within the story's scope. Existing code is not a precedent: follow the rules and ADRs.
- Delegate read-only exploration and build or test runs to cheaper subagents when your tool has them.
- A new question that does not block you: send it with the assumption you took (`Assumed:`), and continue. One that blocks you (it changes behavior, security, data, an API contract, or anything that needs an ADR or the owner's approval): send it, then listen as in step 2 and continue with the answer.
- When a review by a subagent is required and the model it needs is unavailable, ask the owner which model to use instead. Never skip the review or report it as not done for that reason.
- Anything that adds a dependency, a convention, an ADR, a new kind of child data, or hosting cost needs the owner's OK, even if the plan has it: ask it as a blocking question; the design session takes it to the owner.

## 4. Definition of done

Run the definition of done from `AGENTS.md` and `.agents/workflow.md` from `src/` (build, tests, architecture tests, CSharpier, inspection gate) and read the output yourself. Also update, where the change calls for it: docs, the OpenAPI document plus `bruno/`, e2e scenarios, `.agents/rules/tests.md` for new reusable test helpers, and the story status in the backlog. Report failures as they are.

## 5. Commit

Invoking this skill is the owner's request to commit on the story branch. Commit per plan task or per logical change, in the commit format of the user-level instructions. Do not push the story branch or open its PR on your own: do both only when the owner asks for it, with the PR title from step 6. Never touch other PRs, other remote branches, or tags. Without that request, the only pushes are the messages of `story-comm.sh`.

Invoking this skill is also the owner's standing permission to run `story-comm.sh send` and `wait` whenever this skill calls for them, including the pushes to `comm/<story-id>` they make. Do not ask the owner before sending a message or starting to listen; the owner carries nothing and approves nothing on the channel.

## 6. Report

Do not send `done` to the designer: the designer session is idle for more than an hour by now, and waking it only costs tokens. Stop and report to the owner:

- What changed, by area.
- Acceptance criteria mapped to their tests.
- Verification commands and their results.
- Deviations from the plan, and assumptions sent on the channel that the designer has not confirmed yet.
- Open questions and follow-ups.
- Branch and commit list.
- One line: `Designer notification skipped, run bash .agents/scripts/story-comm.sh send <story-id> developer done to send`.

Next steps for the owner: push and open the PR unless you already did, then `review-loop <PR>` in a new session.

PR title: `<story-id>: <headline>`, with the uppercase story ID in place of the Conventional Commits type, for example `E09-F11-S01: Add the panel host with sign-in through the identity provider`. This applies to whoever opens the PR, including you when the owner asks you to, and overrides the user-level commit format for PR titles only. Include the suggested title in the report.

## Message format

The channel is the branch `comm/<story-id>` (lowercase ID) with one file, managed only through `.agents/scripts/story-comm.sh` (`send`, `wait`). Never check the branch out or edit the file by hand. Number questions from 1 across the whole story, never renumber. The message body never starts a line with `## M`. Body of a `questions` message:

```
### Q1. <short title>
Blocking: yes | no
Context: plan task 3; spec, section "Tokens"; ADR-0024
Question: <what is unclear or conflicting, and why it matters>
Options: A) <option>. B) <option>. Recommended: A, because <reason>.
Assumed: <only for non-blocking questions: what you did meanwhile>
```

The designer answers each `### Q<n>` in an `answers` message. This is a temporary working channel, like the spec and plan.

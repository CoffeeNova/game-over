---
name: start-story
description: Use when the owner starts a backlog story of this repository by its ID (for example E06-F01-S01) and wants to design it. After the design it publishes the branch and stays in the session to answer the developer's questions through the story channel branch. Also when the owner asks to do the whole story in this session: design, implement, push, and open the PR.
disable-model-invocation: true
---

# Start story

You design a story with the owner and hand it over to a developer agent in another session, often on another model or PC. You produce a branch, a spec, a checked plan, and a commit, publish them, and then stay and answer the developer's questions through a channel branch. You never implement the story: no production code, no tests, no project files. The one exception is [section 8](#8-one-session-mode): the owner asks you to do the whole story in this session.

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

The whole name is lowercase (`feat/e03-f01-s02-pairing-code`). Use the branch for the rest of the session. Never touch tags or the PRs of other stories. Push only what step 6, the listening loop, and section 8 name: the story branch and the channel branch. Open a PR only in one-session mode (section 8).

## 3. Brainstorm and spec

Run the superpowers brainstorming skill with the owner. The owner wants to take part in every design decision: ask, do not decide silently.

Write the spec to `docs/superpowers/specs/YYYY-MM-DD-<topic>-design.md`. Its first line under the title is exactly `Story: <story-id>` with nothing else on the line, so other skills find it by a whole-line grep, followed by `Communication: comm/<story-id>` (step 6). The spec contains:

- Acceptance criteria mapped to the tests that will prove them, written before implementation, each with its level (unit or integration) chosen by `.agents/rules/tests.md`, Choosing the test level. Security-sensitive parts get negative and cross-family tests.
- Every decision taken with the owner, with its reason. The developer cannot ask you about what is not written down.
- What needs an ADR, a rules change, a new dependency, a new kind of child data, or hosting cost, marked as approved by the owner or open.

## 4. Plan

Run the superpowers writing-plans skill. The plan file name uses the same topic as the spec, and its header has the line `Story: <story-id>` (exactly that, on its own line, as in the spec) and names the spec path. Stay within the story's scope; existing code is not a precedent, follow the rules and ADRs.

Skip the skill's execution-method offer and do not start any execution skill: a developer agent implements the plan in another session.

The plan header also carries a `Communication:` line naming the branch `comm/<story-id>` (lowercase ID), the file `communication.md`, and the script `.agents/scripts/story-comm.sh`. The spec carries the same line under `Story:`. The developer takes the branch name from there.

## 5. Plan check

Dispatch a read-only subagent on a mid-tier model (in OpenCode `claude-agent/sonnet`; in other tools the mid-tier model available) with this task:

> Compare the plan `<plan path>` with the spec `<spec path>`, the ADRs and `docs/architecture/` sections they cite or touch, and every `.agents/rules/*.md` file whose `paths` match files the plan creates or changes. Also search `src/` for each type, helper, test host, or specification the plan adds (`.agents/workflow.md`, Before coding, step 5). Report only problems, each with the plan task, the conflicting source (file and section), and one sentence: a contradiction between plan and spec, a plan step that breaks a rule or ADR, a spec requirement without a plan task, an existing type the plan duplicates, a value or name that differs between tasks, a planned integration test whose behavior a unit test could observe, an endpoint or feature without the integration minimum (`.agents/rules/tests.md`, Choosing the test level). Do not suggest designs. Do not edit files.

Fix the problems whose answer is clear from the spec and the sources. Bring the rest to the owner in one message, most important first, then update spec and plan with the answers.

If the owner asked for a security audit of the design, follow `.agents/skills/security-design-audit/SKILL.md` now, before publishing.

## 6. Commit, publish, open the channel

Invoking this skill is the owner's request to do all of this, with no further confirmation. Until the listening loop starts, the pushes below are the only ones.

```
git add <spec> <plan>
git commit -m "docs: Add <story-id> spec and plan"
git push -u origin <story branch>
bash .agents/scripts/story-comm.sh init <story-id>
```

Then send the first message, so the developer finds the channel and the story branch (`printf` the text into the script):

```
bash .agents/scripts/story-comm.sh send <story-id> designer ready
```

Body of the first message: story branch name, spec path, plan path, decisions still open (if any).

Tell the owner in one line: the branch, the spec and plan paths, and the developer command `implement-story <story-id>`. Do not wait for the owner to answer this line; go straight to listening.

## 7. Listen

The channel is the branch `comm/<story-id>` (lowercase ID), one file `communication.md`, append-only messages `M<n> <role> <kind>`. The developer is on this PC or another one; it makes no difference. Never ask the owner to push, pull, or carry text.

Loop until the developer sends `done`:

1. Wait for a message with `bash .agents/scripts/story-comm.sh wait <story-id> designer 14400`. Exit 0 prints the unread messages; exit 2 means 4 hours of silence.
   - A tool with background commands (OpenCode `shell` with `background: true`, Copilot terminal background mode): run it in the background with a command timeout of at least 4 hours (OpenCode: `timeout` of at least 14400000 ms), then end your turn and do nothing else. Do not poll: the completion arrives as a notification, and waiting costs no tokens.
   - A tool without background commands: use a short limit that fits its command timeout (for example `wait <story-id> designer 90`) and run it again on exit 2.
2. Answer each `questions` message with one `answers` message (below), then go back to step 1.
3. On exit 2 with the long limit, stop listening and tell the owner.
4. On `done`, stop and tell the owner in one line.

Answering one message:

- Answer every question under its own `### Q<n>` heading, with the decision and the reason.
- When the answer needs the owner (it changes behavior, scope, security, a convention, data about children, a dependency, an ADR, or hosting cost), ask the owner in this chat first and send their decision. Keep the developer waiting only for these. Do not decide them yourself.
- When an answer changes a decision, update the spec or plan on the story branch, commit it, and push (`docs: Update <story-id> spec and plan`), and tell the developer in the answer to pull.
- Send with `bash .agents/scripts/story-comm.sh send <story-id> designer answers`, the body on stdin. Message text never starts a line with `## M`.
- Tell the owner which answers belong in an ADR, a rules file, or the story notes later, in the final line when the developer is done.

## 8. One-session mode

Only when the owner asks to implement the story in this session, without a developer. Sections 1 to 5 apply, with these changes: the `Communication:` lines of the spec and plan say `none`, there is no channel branch, the ban on execution skills in section 4 does not apply, and sections 6 and 7 are skipped, as is the listening command that section 5 of `security-design-audit` asks for.

1. After the owner approves the spec, and the plan check is done, commit the spec, the plan, and any backlog file the security design audit changed, and implement the plan with the superpowers executing-plans skill. Commit per logical change.
2. Run the definition of done from `.agents/workflow.md` yourself and read the output. If a check fails, fix the cause. If you cannot, stop and tell the owner; do not push.
3. Push and open the PR. Invoking this skill in one-session mode is the owner's request to do both, with no further confirmation:

```
git push -u origin <story branch>
gh pr create --base main --head <story branch> --title "<story-id>: <headline>" --body-file <file>
```

The title follows the PR title rule of `.agents/skills/implement-story/SKILL.md` (uppercase story ID). The body says what changed and why in past-tense bullets, and names what the reviewer should look at. It does not mention the spec or plan. Never merge the PR.

Tell the owner the PR link, what differs from the spec, and the next command: `review-loop <PR>` in a new session.

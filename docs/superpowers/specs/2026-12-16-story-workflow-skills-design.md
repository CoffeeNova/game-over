# Story workflow skills

## Intent

The owner implements a story in several sessions, often on different models, tools, and PCs: pick a story (cheap model), design with the owner (strong model), implement (cheaper model or another tool), review in rounds, fix, merge. Today the glue between these sessions is manual: a hand-written start prompt, generated developer and reviewer prompts, and copying questions and review reports between chats. The goal is to replace that glue with repository skills and files, so the owner spends time on decisions, not on carrying text.

## Goals

- One skill per session type, each finding its inputs (story, spec, plan, questions) by story ID or PR, so no prompt has to be generated or pasted.
- Developer questions reach the design session through a file, asked in batches, also across PCs.
- The plan is checked against the spec, ADRs, and rules before implementation, so the developer finds fewer conflicts late.
- PR review rounds run as a loop from one session, with a fresh strong reviewer per round, and the owner confirms every round.

## Non-goals

- No change to `pr-review` and `pr-feedback` behavior when they are run directly.
- No automation of the owner's own final review and manual testing.
- No change to how brainstorming itself is done: the owner stays fully involved.

## Anti-goals

- Anything posted to GitHub without the owner's confirmation in that round. Pushes are limited to the story branch (once, by `start-story`) and the channel branch (by `story-comm.sh`); the developer never pushes the story branch.
- Skills that only work in OpenCode with Claude: `implement-story` must also work in another tool (Copilot) when the owner tells the agent to read the skill file.

## Approaches

Considered for the hand-off between design and implementation:

1. Implement in the design session with `subagent-driven-development`. Rejected by the owner: it spends Claude tokens on the strong model, and the owner uses other subscriptions for implementation.
2. A channel branch `comm/<story-id>` with one append-only file, read and written by both sessions through `.agents/scripts/story-comm.sh` (chosen). Works the same on one PC or two, needs no human to carry text, and keeps the story branch free of channel commits. Each session listens by polling `git fetch`.
3. Questions as draft PR comments. Rejected: public noise on the PR and a PR before any code.

Considered for review rounds:

1. One reviewer before the PR plus PR reviews (today). Duplicated work.
2. A loop in one session that dispatches a fresh reviewer subagent per round (chosen). Fresh context per round keeps the benefit of separate chats.

## Design

### Skills in `.agents/skills/`

| Skill | Session | Model | Does |
|---|---|---|---|
| `next-story` | new | cheap (Haiku) | Lists stories ready to start, with in-progress detection from branches and open PRs, and recommends one. Read-only. |
| `start-story <story-id>` | new | strongest | Branch, brainstorming, spec, plan, plan check, commit of spec and plan, hand-off line. Never implements. Also answers the questions file when the owner asks later in the same session. |
| `implement-story <story-id>` | new | any | Checks out the branch, reads spec, plan, and questions file, asks all questions it can find up front in one batch, implements the plan, runs the definition of done, commits, reports. |
| `review-loop <pr>` | new | any (orchestrator) | Runs review and fix rounds with subagents until the owner stops it. |

`start-story`, `implement-story`, and `review-loop` set `disable-model-invocation: true`, like the existing skills. `next-story` stays model-invocable so a script can start it.

### `next-story` script

`.agents/skills/next-story/next-story.sh`: Bash one-liner running `opencode run -m claude-agent/haiku --title "Next story" "<ask for the next-story skill>"`. Bash because it is glue around one CLI (deploy rules). Whether `opencode run` loads a skill from the message is verified during implementation.

### `start-story`

Replaces the owner's start prompt, minus implementation:

1. Read story, feature, epic, linked ADRs, security doc when relevant; confirm dependencies are done. Stop and ask on conflicts or uncovered conventions.
2. `git fetch origin`, create `<type>/<story-id>-<kebab-title>` from `origin/main` without tracking (`workflow.md`).
3. Brainstorming with the owner (superpowers), spec in `docs/superpowers/specs/`. The spec and plan headers name the story ID, so other skills can find them by grep.
4. Plan with `writing-plans`. Skip its execution-choice offer.
5. Plan check: a read-only subagent (Sonnet) compares the plan with the spec, the ADRs it touches, and the matching `.agents/rules/` files, and returns only contradictions and gaps. The design agent fixes what is clear and brings the rest to the owner in one message.
6. Commit spec and plan, push the story branch, create the channel branch, send the first message `ready` (invoking the skill is the owner's request for all of it). The spec and plan name the channel in a `Communication:` line.
7. Listen: loop on `wait`, answer each `questions` message with an `answers` message, until the developer sends `done` or four hours pass without a message. An answer that needs the owner (behavior, scope, security, convention, child data, dependency, ADR, cost) goes to the owner in the design chat first; the developer waits. A changed decision updates spec or plan on the story branch, pushed, and the answer tells the developer to pull.

### Channel

Branch `comm/<story-id>` (lowercase), created by the designer with one empty file `communication.md` and no other content. Messages are appended as `## M<n> <role> <kind> <UTC time>` plus a body; roles `designer` and `developer`; kinds `ready`, `questions`, `answers`, `done`. It is the owner's call that the branch name is the same for the whole story, and the file is the only thing that matters: same PC or different PCs behaves the same. `story-comm.sh` (`init`, `send`, `wait`) does all git work with plumbing commands and never touches the working tree. `wait` returns when the last message is from the other role: exit 0 prints the unread messages, exit 2 is a timeout (default 90 seconds). Where the tool has background commands with a completion notification, the agent runs `wait` once with a four-hour limit and ends its turn, so waiting costs no tokens; otherwise it uses short limits in the foreground and repeats on exit 2. No scheduler or tool-specific automation is needed. Questions are numbered `Q<n>` across the whole story. The channel is a temporary working document, like the spec and plan, and is deleted with the story.

Deviation to confirm: the script is Bash with `awk`, about 100 lines, although the user-level rule prefers a C# file-based app once a script has logic. Bash was chosen because the script must run unchanged in Copilot on any PC, and it only wraps `git`.

### `implement-story`

1. Check out the story branch, pull. Find spec and plan by story ID. Read `AGENTS.md` rules as usual. Read the channel.
2. Read the whole plan first. Collect every conflict with the spec, ADRs, rules, or code into one `questions` message. If one blocks the start, listen until the answers arrive, pull, continue. No human involved.
3. Implement with `executing-plans` (or `subagent-driven-development` when the tool has subagents and the owner picks it). New non-blocking questions are sent with the chosen assumption; blocking ones are sent and the developer listens.
4. Definition of done from `AGENTS.md` and `workflow.md`; read the output.
5. Commit (invoking the skill is the owner's request to commit). Never push the story branch.
6. Send `done` with the report summary, then report: changes by area, acceptance criteria mapped to tests, verification commands and results, deviations and assumptions, open questions, commits. Suggest opening the PR and running `review-loop`.

Works in Copilot when the owner says "read `.agents/skills/implement-story/SKILL.md` and follow it for <story-id>".

### `review-loop`

The orchestrator never reviews or fixes itself. Per round:

1. Dispatch a fresh reviewer subagent on Claude Opus (`claude-agent/opus` in OpenCode). This deliberately overrides the user-level default of cheaper subagents: review quality is the reason for this subagent. The reviewer follows `pr-review` up to the draft, writes the payload to the session scratch directory, and returns the draft without posting.
2. Show the draft. The owner edits or approves. Post only after an explicit yes (as `pr-review` step 8).
3. If the review has no findings, stop.
4. Dispatch a fixer subagent (Sonnet) that follows `pr-feedback` up to the commits, and returns the planned replies and resolutions without posting.
5. Show the replies and commits. After an explicit yes: the owner pushes (or allows the push), then the orchestrator posts replies and resolves threads.
6. Next round. After three rounds ask the owner whether to continue.

End: table of rounds with findings, outcomes, and commits; threads left open.

### Other changes

- `.agents/README.md`: list the new skills.
- `.agents/workflow.md`: one line pointing to the skills for the story flow.

## Left to the builder

- Exact wording of each skill, following the style of `pr-review` and `pr-feedback`.
- How `pr-review` and `pr-feedback` are told to stop before posting when run inside the loop: by an instruction in the subagent prompt, or by a short "loop mode" section in each skill.

# Story workflow skills Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add the `next-story`, `start-story`, `implement-story`, and `review-loop` skills and register them in `.agents/`.

**Architecture:** Each skill is a `SKILL.md` in `.agents/skills/<name>/`, written in the style of `pr-review` and `pr-feedback`. Skills find their inputs by story ID or PR. `review-loop` orchestrates `pr-review` and `pr-feedback` through subagents.

**Tech Stack:** Markdown skills, one Bash script, OpenCode CLI.

**Spec:** `docs/superpowers/specs/2026-12-16-story-workflow-skills-design.md`

## Global Constraints

- English, no em-dashes, no hard-wrapped paragraphs.
- Nothing outside `docs/superpowers/` links to or mentions files in `docs/superpowers/` by name. Skills may name the folders `docs/superpowers/specs/`, `plans/`, `notes/` as working locations.
- `start-story`, `implement-story`, `review-loop`: `disable-model-invocation: true`. `next-story`: model-invocable.
- Nothing is pushed or posted without the owner's explicit yes.

## Review Focus

- `implement-story` run in Copilot by "read the file and follow it": no OpenCode-only tool names without a fallback.
- Story with no spec or plan found by ID: the skill stops and says so, it does not guess.
- `review-loop` round where the owner rejects the whole draft: nothing is posted, the loop asks how to continue.
- Questions file absent: `implement-story` creates it only when it has questions.
- `next-story` with a story whose branch or open PR exists but status is still `Todo`: reported as in progress.

---

### Task 1: `next-story` skill and script

**Files:** Create `.agents/skills/next-story/SKILL.md`, `.agents/skills/next-story/next-story.sh`

- [ ] Write the skill: read `docs/backlog/README.md` (milestones, story order) and epic files; detect in-progress work from `Status`, `git branch -a`, and `gh pr list --state open`; output a table of ready stories (ID, title, track, what it unblocks, dependencies) plus one recommendation and blocked stories with reasons. Read-only.
- [ ] Write the script: `opencode run -m "${MODEL:-claude-agent/haiku}" --title "Next story" "Use the next-story skill."` from the repository root.
- [ ] Verify: run the script; expected output is the table.

### Task 2: `start-story` skill

**Files:** Create `.agents/skills/start-story/SKILL.md`

- [ ] Steps from the spec: read, branch, brainstorm, spec, plan (no execution offer), plan check subagent, commit, hand-off. Answer mode for the questions file.

### Task 3: `implement-story` skill

**Files:** Create `.agents/skills/implement-story/SKILL.md`

- [ ] Steps from the spec, questions file format, report format.

### Task 4: `review-loop` skill

**Files:** Create `.agents/skills/review-loop/SKILL.md`

- [ ] Round loop from the spec, subagent prompts for reviewer (Opus) and fixer (Sonnet) that stop before posting, posting done by the orchestrator after the owner's yes.

### Task 5: Register

**Files:** Modify `.agents/README.md`, `.agents/workflow.md`

- [ ] Add the four skills to the README table; add a story flow line to `workflow.md`.
- [ ] Verify: grep the new files for em-dashes and for `docs/superpowers/specs/2026` or `plans/2026` (no hits outside `docs/superpowers/`).
- [ ] Commit.

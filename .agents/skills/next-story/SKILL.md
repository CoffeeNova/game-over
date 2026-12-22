---
name: next-story
description: Use when the owner asks which backlog story of this repository to take next, or which stories are ready to start.
disable-model-invocation: true
---

# Next story

You tell the owner which stories can be started now and recommend one. You are read-only: you do not edit files, change story statuses, create branches, or commit.

## 1. Read the backlog

1. `docs/backlog/README.md`: milestones, current story coverage, and the story order per milestone (tracks and their order).
2. Every epic file in `docs/backlog/epics/`. A story starts with `### <ID> <Title>` followed by `Milestone: <M> | Status: <status> | Depends on: <IDs>`.

## 2. Find work in progress

The `Status` field lags behind: a story is often still `Todo` or `In progress` in `main` while its branch or PR exists. Check the real state:

```
git fetch origin --prune
git branch -a
gh pr list --state open --json number,title,headRefName
gh pr list --state merged --limit 20 --json number,title,headRefName
```

Branch names contain the story ID in lowercase (`feat/e03-f02-s01-child-profiles`). A story is:

- **Superseded** when its status is `Superseded by <ID>`, whatever branches or PRs carry its ID. Never list it; the named story replaces it.
- **Done** when its status is `Done` or a merged PR carries its ID.
- **In progress** when its status is `In progress`, or a branch or open PR carries its ID.
- **Todo** otherwise.

## 3. Pick ready stories

A story is ready when it is `Todo`, belongs to the current milestone (the earliest one with stories that are not done), and every `Depends on` entry is done. A dependency on a feature or epic ID without written stories is unclear: list the story under Blocked with that reason, never assume it is done.

## 4. Answer

In the owner's language. Keep it short:

1. Table of ready stories: ID and title, track (from the story order), its dependencies, and what it unblocks. Find the unblocked stories for every row by searching the `Depends on:` lines in `docs/backlog/epics/` for its ID; write `none` when nothing matches, never leave the cell unchecked.
2. One recommendation with the reason: the next story in the order of the track the owner works on (the track of the latest merged story), or a story that unblocks the most others when that is the stronger reason. Say which reason you used.
3. Blocked: stories next in their track order that are not ready, with the missing dependency or the in-progress branch or PR.
4. Stale status: stories whose `Status` field disagrees with the branches and PRs, so the owner can fix the backlog.
5. Notes only when they change the choice (for example a story that needs the dev compose stack running).

End with the command for the next step: `start-story <ID>` in a new session.

# End-to-end scenarios Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add the e2e scenario catalog with the scenarios of E02-F01-S01, the epic E15 with its harness stories, and the rule that every story writes its own scenarios.

**Architecture:** Documentation only. Scenarios live in `docs/operations/test-scenarios/e2e/` as plain Markdown, split into `server/` and `web/`. Backlog items in `docs/backlog/epics/E15-e2e-scenarios.md` automate them later.

**Tech Stack:** Markdown.

**Spec:** `docs/superpowers/specs/2026-12-06-e2e-scenarios-design.md`

## Global Constraints

- English, no em-dashes (U+2014), no hard-wrapped paragraphs.
- Minimal edits to existing files: change only the lines named in each task.
- Work on the current branch `feature/e02-f01-s01-email-registration` (the scenarios belong to that story). No commit unless the owner asks.
- Scenarios check results through the public API and the mail catcher; a database read is allowed only when a result cannot be observed otherwise, and the scenario states why.
- No Windows client scenarios.

## Review Focus

- A scenario that cannot be observed through the API today (account created, password kept) must say so and name the later story that makes it observable, not silently read the database.
- A scenario must not assert anything the API contract does not promise (for example the text of built-in validation messages).
- Error codes in scenarios must match the contract exactly: `PasswordTooShort`, `PasswordTooLong`, `PasswordNeedsLetterAndDigit`, `PasswordEqualsEmail`, `PasswordTooCommon`.
- The DoD rule must be findable by an agent that only reads `AGENTS.md` and `.agents/workflow.md`.
- Backlog counts and order in `docs/backlog/README.md` must stay consistent with the new stories.

---

### Task 1: Scenario catalog and registration scenarios

**Files:**
- Create: `docs/operations/test-scenarios/e2e/README.md`
- Create: `docs/operations/test-scenarios/e2e/server/registration.md`
- Create: `docs/operations/test-scenarios/e2e/web/README.md` (one paragraph: web scenarios are added by the panel stories; registration has no panel screen yet, its page is E02-F02-S01)

**Interfaces:**
- Produces: scenario IDs `SRV-REG-01` to `SRV-REG-05`, referenced by Task 2.

- [ ] **Step 1: Write `e2e/README.md`**

Sections: purpose (server and panel are independent applications, ADR-0017; Windows not covered, see E01-F03-S05 and `windows-sessions.md`); layout (`server/`, `web/`, one file per user journey); scenario format (ID, title, preconditions, Given / When / Then steps, expected results, automation status `Manual` | `Planned: <story ID>` | `Automated: <test name>` | `Retired`); ID scheme `SRV-<AREA>-NN` / `WEB-<AREA>-NN`, never reused; observation rule (API and Mailpit only; a database read needs a stated reason and the story that will remove it); the rule that each story writes or updates the scenarios of its feature (link to `.agents/workflow.md`); the environment (built images, PostgreSQL, Mailpit, see E15).

- [ ] **Step 2: Write `server/registration.md`**

Endpoint `POST /api/v1/registrations`, source story E02-F01-S01. All scenarios `Planned: E15-F02-S01`. Content per scenario:

- `SRV-REG-01` New parent registers: valid email and password, `202`, empty body. Account check: not observable through the API until E02-F01-S02 (verification email in Mailpit); until then a read-only database check that one unverified account with the normalized email exists, reason stated.
- `SRV-REG-02` Existing email gets the same response: register twice with different passwords; both `202`, same status, body, and headers except `Date`. The first password stays the one in force: observable after sign-in exists (E02-F02-S01); until then not checked end to end (nearest check: handler unit test).
- `SRV-REG-03` Password policy: one case per code with an example input (7 characters; 129 characters; `abcdefghij` below 15 without a digit; password equal to the email in other case; a password from the common list); `400` `application/problem+json` with the code under `password`. Plus a 15-character letters-only password is accepted (`202`).
- `SRV-REG-04` Malformed requests: missing email, invalid email, email longer than 254, missing password give `400`; a `text/plain` body gives `415`. Assert status and field name only, not message text.
- `SRV-REG-05` Email is normalized: register ` Parent@Example.com ` (spaces, mixed case), then `parent@example.com`; both `202`; one account. Observation same as SRV-REG-01.

- [ ] **Step 3: Verify**

Run: `rg -n "\x{2014}" docs/operations/test-scenarios/e2e` (expected: no matches) and read both files once for hard wraps.

### Task 2: Epic E15, backlog wiring, and the DoD rule

**Files:**
- Create: `docs/backlog/epics/E15-e2e-scenarios.md`
- Modify: `docs/backlog/README.md` (epics table, M1 count 43 to 46, server and web track order)
- Modify: `docs/backlog/epics/E01-platform.md` (E01-F03-S05 notes: one line linking the e2e catalog for the non-Windows part)
- Modify: `docs/backlog/epics/E02-identity.md` (E02-F01-S01 notes: one line linking `server/registration.md`)
- Modify: `.agents/workflow.md` (Definition of done: one bullet)

**Interfaces:**
- Consumes: scenario IDs from Task 1.

- [ ] **Step 1: Write the epic file**, in the format of the other epic files (goal, architecture links, feature table, `## Stories`, notes). Features:
  - `E15-F01` Scenario catalog: catalog and the per-story rule. MVP, Must.
  - `E15-F02` Server e2e: test project under `tests/E2E/` (NUnit, `HttpClient`), compose file with the `api` image, migration job, PostgreSQL, Mailpit; CI workflow on Linux runners building images from the commit under test. MVP, Must. Depends on E01-F04.
  - `E15-F03` Web panel e2e: Playwright for .NET (MIT, runs the Apache-2.0 driver) against the panel host image and the real API image. MVP, Must. Depends on E09-F11, E15-F02.

  Stories:
  - `E15-F01-S01` Scenario catalog: Milestone M1, Status Done (delivered by this plan).
  - `E15-F02-S01` Server e2e harness: M1, Todo, Depends on E01-F04-S05, E01-F03-S01. Criteria: compose stack from built images starts in CI; every server scenario in the catalog at story start is automated and its status updated; a scenario that needs the database uses a read-only helper and keeps its stated reason; job runs on pull requests to `main` with explicit step names (`deploy.md`); failure output names the scenario ID.
  - `E15-F03-S01` Web panel e2e harness: M1, Todo, Depends on E09-F11-S02, E15-F02-S01. Criteria analogous for `web/` scenarios, plus browsers installed in CI and screenshots or traces kept as artifacts on failure.

  Notes: Windows client out of scope for now (owner decision of 2026-12-06); automation stories for later journeys are added when a story writes their scenarios; a device is simulated through the API (device authorization grant).

- [ ] **Step 2: Wire the backlog README**: add the `E15` row (`End-to-end scenarios` | `Scenario catalog and automated server and panel scenarios against built images`); M1 heading `46 stories`; insert `E15-F01-S01` after `E02-F01-S01` in the server track, append `E15-F02-S01` to the server track and `E15-F03-S01` to the web track.

- [ ] **Step 3: Add the DoD bullet** in `.agents/workflow.md`: "A story that adds or changes a user flow writes or updates its e2e scenarios in `docs/operations/test-scenarios/e2e/` (server and panel separately); once the matching E15 harness exists, it also automates them."

- [ ] **Step 4: Add the two link lines** in E01-F03-S05 and E02-F01-S01 notes.

- [ ] **Step 5: Verify**

Run: `rg -n "\x{2014}" docs/backlog .agents/workflow.md docs/operations/test-scenarios` (expected: no matches); check every `E15-` ID in README exists in the epic file.

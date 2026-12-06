# End-to-end scenarios: design

## Intent

The owner wants the full user path (register, verify email, create a family, add a device, set a limit) checked automatically in CI against the built Docker images, not only by the in-memory host tests. First step: write the scenarios down as human-readable documents and add backlog items that automate them. No test code in this step.

## Goals

- A scenario catalog in the repository that a person can read and run by hand, and that automation stories implement one to one.
- Server scenarios and web panel scenarios are separate: the server and the panel are independent applications (ADR-0017).
- A new epic E15 with features and stories for the automation.

## Non-goals

- Windows client automation (owner decision of 2026-12-06: later, approach to be found). Windows steps stay in the manual checklists (E01-F03-S05, E06 `windows-sessions.md`).
- Test code, compose files, or workflows in this step.
- Load or security testing (E01-F02, E08).

## Approaches

| Approach | Trade-off | Decision |
|---|---|---|
| A. Own epic E15 "End-to-end scenarios" | All e2e work and coverage in one place; stories depend on stories of other epics | Chosen by the owner |
| B. Feature in E01 (platform) | Less structure; E01 is already large and the scenarios are product flows | Rejected |
| C. Scenarios inside each product epic | Close to features; a path across several epics has no owner | Rejected |

Web panel scenarios run against the real API image (full stack), not an API stub (owner decision). Contract compatibility is already checked by the OpenAPI contract check (E01-F04-S07); a stub would be a second server to maintain.

## Decided

- Location: `docs/operations/test-scenarios/e2e/`, next to the planned manual scenarios.
  - `README.md`: format, ID scheme, status values, how to add a scenario.
  - `server/<journey>.md` and `web/<journey>.md`: one file per user journey.
- Scenario format: ID, title, preconditions, steps as plain Given / When / Then lines, expected results, automation status (`Manual`, `Planned: <story ID>`, `Automated: <test name>`). Plain Markdown, not executable Gherkin.
- IDs: `SRV-<AREA>-NN` and `WEB-<AREA>-NN`, for example `SRV-REG-01`. IDs never change; a removed scenario keeps its ID marked `Retired`.
- Server scenarios use the public HTTP API (`/api/v1`, OAuth endpoints) and the mail catcher API; web scenarios use the browser and the mail catcher. Aim to check results through these only. Reading the database is allowed only when a result cannot be observed otherwise, and the scenario says why (owner decision).
- First content: only the scenarios of the done story E02-F01-S01 (registration). Every later story writes the scenarios of its own feature as part of the story; the catalog grows with the stories, not ahead of them (owner decision).
- The rule "a story that adds or changes a user flow writes or updates its e2e scenarios" goes into the definition of done in `.agents/workflow.md` and into the E15 epic file, so agents do it during each story.
- A device in server and web scenarios is simulated through the API (the device authorization grant a real PC would use), so pairing and mapping are covered without Windows.
- Milestone: the harness stories go into M1, at the end of the server and web tracks, so the M1 path is guarded before M2 changes it.

## Accepted proposals (owner may revise later)

- Epic E15 features:
  - E15-F01 Scenario catalog: the catalog itself (delivered by this work) and the rule that a story changing a user flow updates its scenarios.
  - E15-F02 Server e2e: harness story (test project under `tests/E2E/`, NUnit and `HttpClient`, compose file with the `api` image, migration job, PostgreSQL, Mailpit, a CI workflow on Linux runners that builds the images from the commit under test), then stories per journey.
  - E15-F03 Web panel e2e: harness story (Playwright for .NET, MIT, running the Apache-2.0 Playwright driver, adds the panel host image; depends on E09-F11-S02), then stories per journey.

- Each harness story automates the catalog scenarios that exist when it starts. Automation stories for later journeys are added to E15 when a story writes their scenarios.

## Left to the builder

- Exact wording and split of scenarios per journey file.
- Story sizes and `Depends on` fields, following the backlog format in `docs/backlog/README.md`.
- Updates to `docs/backlog/README.md` (epics table, M1 order and count) and a link from E01-F03-S05.

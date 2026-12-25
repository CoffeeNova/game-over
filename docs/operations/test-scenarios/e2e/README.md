# End-to-end scenarios

Human-readable scenarios for the server and the parent web panel, run against the built Docker images. The server scenarios are automated in `src/tests/e2e/GameOver.Server.E2ETests`; the web scenarios follow with [E15-F03](../../../backlog/epics/E15-e2e-scenarios.md). The Windows client is not covered here: its steps stay in the manual checklists (E01-F03-S05, `windows-sessions.md` and `windows-service-host.md` from E06).

## Layout

- `server/`: scenarios that use only the public HTTP API (`/api/v1`, OAuth endpoints) and the mail catcher API.
- `web/`: scenarios that use only the browser and the mail catcher, against the panel host image and the real API image.
- One file per user journey (for example `server/parents.md`).

The server and the panel are independent applications ([ADR-0017](../../../architecture/decisions/0017-independent-web-panel.md)), so their scenarios are written separately even when they cover the same flow.

## Who writes scenarios

Every story that adds or changes a user flow writes or updates the scenarios of its feature, as part of the story ([definition of done](../../../../.agents/workflow.md)). Once the matching E15 harness exists, the story also automates them.

## Scenario format

```
### SRV-PAR-01 Title

Status: Planned: E15-F02-S01
Source: E02-F05-S06

Preconditions:
- ...

Steps:
- Given ...
- When ...
- Then ...

Observation: how the result is checked, and any database read with its reason.
```

- ID: `SRV-<AREA>-NN` for server scenarios, `WEB-<AREA>-NN` for web scenarios. `AREA` is a short journey code (`PAR` for parent accounts). IDs are never reused or renumbered.
- Status: `Manual` (run by hand only), `Planned: <story ID>` (that story automates it; a feature ID while the feature has no story yet), `Automated: <test names>` (one or several, separated by commas), or `Retired` (kept for history, no longer valid).
- Source: the story that defined the behavior.
- Steps are plain Given / When / Then lines, not executable Gherkin. Name inputs and expected values exactly; do not assert text the API contract does not promise (for example built-in validation messages).

## Observation rule

Check results through what a real client sees: API responses, the mail catcher, the browser. Read the database only when a result cannot be observed otherwise. Such a read is read-only, and the scenario states why it is needed and which story will make it unnecessary.

## Environment

The scenarios run against the dev compose stack with the overlay `docker-compose.e2e.yml`: the built API image, the migration job, PostgreSQL, the mail catcher (Mailpit), and Zitadel with the bootstrap applied. A GitHub workflow runs the server suite every night on a Linux runner. Locally, start the same stack as described in [local development](../../server-development.md#run-the-server-e2e-tests).

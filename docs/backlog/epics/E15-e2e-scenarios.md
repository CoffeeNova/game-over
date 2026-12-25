# E15 End-to-end scenarios

Goal: user journeys are written down as human-readable scenarios and checked automatically in CI against the built Docker images, separately for the server and the parent web panel.

Scenarios: [catalog](../../operations/test-scenarios/e2e/README.md). Architecture: [ADR-0017](../../architecture/decisions/0017-independent-web-panel.md) (server and panel are independent applications).

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E15-F01 | Scenario catalog | Scenario format and catalog in `docs/operations/test-scenarios/e2e/`; every story that adds or changes a user flow writes or updates its scenarios | MVP | Must | |
| E15-F02 | Server e2e | Test project under `src/tests/e2e/` (NUnit, `HttpClient`); the dev compose stack (`api` image, migration job, PostgreSQL, Mailpit, and Zitadel) with an e2e overlay; CI workflow on GitHub Linux runners that builds the images from the commit under test | MVP | Must | E01-F04 |
| E15-F03 | Web panel e2e | Playwright for .NET ([MIT](https://github.com/microsoft/playwright-dotnet/blob/main/LICENSE), runs the [Apache-2.0](https://github.com/microsoft/playwright/blob/main/LICENSE) Playwright driver; check both against the ADR-0011 allowlist) against the panel host image and the real API image, on the same compose stack | MVP | Must | E09-F11, E15-F02 |

Notes:
- The Windows client is out of scope for now (owner decision of 2026-12-06); its steps stay in the manual checklists (E01-F03-S05, E06).
- A device in server and web scenarios is simulated through the API (a generated key pair, the pairing endpoints, and the JWT profile grant at the identity provider, as a real PC uses them, [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)), so pairing and account mapping are covered without Windows.
- Scenarios check results through the API, the mail catcher, and the browser. A read-only database query is allowed only when a result cannot be observed otherwise, with the reason stated in the scenario (owner decision).
- Each harness story automates the catalog scenarios that exist when it starts. After that, the story that writes a scenario also automates it ([definition of done](../../../.agents/workflow.md)); automation stories for larger journeys are added here when needed.

## Stories

### E15-F01-S01 Scenario catalog
Milestone: M1 | Status: Done | Depends on: E02-F01-S01

Acceptance criteria:
- The catalog README defines the layout (`server/`, `web/`), the scenario format, the ID scheme, the status values, and the observation rule.
- The scenarios of E02-F01-S01 are written in `server/registration.md` (`SRV-REG-01` to `SRV-REG-05`). The file was removed with the built-in registration on 2026-12-11 (E02-F01-S06); the IDs are not reused.
- The definition of done in `.agents/workflow.md` requires every story that adds or changes a user flow to write or update its scenarios.

### E15-F02-S01 Server e2e harness
Milestone: M1 | Status: Done | Depends on: E01-F04-S05, E01-F03-S01

Acceptance criteria:
- The dev compose with the overlay `docker-compose.e2e.yml` under `deploy/compose/` starts the built `api` image, the migration job, PostgreSQL, Mailpit, and Zitadel with memory limits; no secrets in the files.
- A test project under `src/tests/e2e/` (NUnit, Shouldly) runs the scenarios over HTTP against that stack; each test name contains its scenario ID, so a failure names the scenario.
- Every server scenario in the catalog when the story starts is automated, and its status changes to `Automated: <test name>`.
- No scenario reads the database; the first one that needs it adds one read-only helper.
- A CI workflow builds the images from the commit under test (not from the registry), runs the suite on a schedule and on manual dispatch (`workflow_dispatch`), not on pull requests, and names every job and step (`deploy.md`); actions are pinned by commit SHA. The workflow is not a required check for merging.
- `docs/operations/server-development.md` explains how to run the suite locally.

Notes:
- An overlay on the dev compose instead of a second stack: the identity provider, its bootstrap, and the settings exist once. The overlay only lets the API trust `X-Forwarded-For`, so each simulated PC has its own network address and rate limit. A local run writes into the dev database and stops the dev Zitadel for a short time.
- One project for the identity provider and the API scenarios (`GameOver.IdentityProvider.E2ETests` was renamed to `GameOver.Server.E2ETests`): the proxy limits password steps per address, and only one process can pace them.
- The pairing expiry is the real 10 minutes. It starts with the run and passes while other scenarios run, so the API needs no test setting.
- Not automated: `SRV-DID-03` and `SRV-DID-04` need unpairing (E04-F04), and `SRV-PAIR-11` needs a second parent in a family (E03-F03). Those features automate them.
- Login V2 can fail a registration although it created the user, when the read model of Zitadel needs longer than its retries of about 1.5 seconds. The setup of a scenario then signs in with the created user. The registration scenario itself stays strict, because a real parent would see the same error.

### E15-F03-S01 Web panel e2e harness
Milestone: M1 | Status: Todo | Depends on: E09-F11-S02, E15-F02-S01

Acceptance criteria:
- The e2e compose stack also starts the panel host image, pointed at the real API image.
- A test project under `src/tests/e2e/` runs the `web/` scenarios with Playwright for .NET; browsers are installed in CI; each test name contains its scenario ID.
- Every web scenario in the catalog when the story starts is automated, and its status is updated.
- On failure, screenshots and traces are kept as workflow artifacts.
- The suite runs in the same workflow as the server e2e suite, on a schedule and on manual dispatch.

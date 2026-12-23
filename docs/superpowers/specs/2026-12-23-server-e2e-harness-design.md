# Server e2e harness design

Story: E15-F02-S01
Communication: branch `comm/e15-f02-s01` (local, not pushed), file `communication.md`, script `.agents/scripts/story-comm.sh`

## Intent

Nothing checks today that the built images work together: the API image, the migrations, PostgreSQL, Mailpit, and the real Zitadel. Integration tests use a fake identity provider, so a Zitadel upgrade that changes a claim or a management call would pass CI. Nine e2e scenarios exist (`SRV-IDP-01` to `03`, `SRV-SIG-01` to `06`), but only a person runs them.

This story automates the server scenario catalog against the built images and runs it every night.

## Goals

- 31 more scenarios automated, so 40 of the 42 catalog scenarios run: PAR 5, FAM 6, PAIR 10, DID 2 (`SRV-DID-01`, `02`), DEV 3, ACC 4, IDP 1 (`SRV-IDP-04`).
- A nightly and manually started workflow that builds the images from the commit under test.
- A failure names its scenario ID and leaves container logs.
- A stack that is down fails the run in CI. Locally it stays inconclusive, as today.

## Non-goals

- No production code change. No limit, lifetime, or endpoint changes to suit a test (owner decision).
- `SRV-DID-03` and `SRV-DID-04`: they need unpairing (E04-F04).
- No panel scenarios (E15-F03) and no Windows client.
- No run on pull requests, and no required check.
- No change to `zitadel-bootstrap.cs`.

## Anti-goals

- A green nightly run that tested nothing.
- Tests that write to the database, or that bypass Login V2 for behavior a parent sees on its pages.
- Tokens, pairing codes, keys, or the admin token in test output or artifacts. The repository is public, so its workflow logs are too.

## Approaches

| Choice | Options | Picked by the owner |
|---|---|---|
| Stack | (1) small overlay on `docker-compose.dev.yml`; (2) separate `gameover-e2e` stack with its own volumes | (1). Option 2 needs a changed bootstrap, which otherwise overwrites the developer's User Secrets and `.env`, and still needs the dev stack stopped, because port 8080 is part of Zitadel's external address |
| Test project | (A) one project for all server scenarios; (B) a second project plus a shared library | (A). `PasswordPacer` works inside one process, so two projects running in parallel would hit the proxy's password limit |
| Scope | whole catalog, or only the 7 scenarios planned for this story | whole catalog, built in three stages |

Cost of (1) accepted by the owner: a local run writes test users and families into the dev database, and `SRV-PAIR-09` stops the dev Zitadel for a short time.

## Owner decisions (2026-12-23)

1. Scope: 31 scenarios in three stages. Every stage leaves a working suite, so stage 3 can move to its own story without rework.
2. Overlay stack and one test project (table above).
3. The run is nightly plus `workflow_dispatch`.
4. Product code never changes for a test. The start limit (20 per 10 minutes per network) is handled by giving every simulated PC its own address. `SRV-PAIR-02` waits for the real 10-minute expiry.
5. The backlog contradiction is fixed here: E15-F03-S01 says its suite runs "in the same workflow, on pull requests to `main`", but that workflow does not run on pull requests. New text: on a schedule and on manual dispatch.
6. The channel between the sessions is local, because the developer works on this PC. `story-comm.sh init <story-id> --local` creates it (added on this branch); `send` and `wait` find it on their own. Both sessions must use this clone or one of its worktrees.

Approved with this spec:

7. `SRV-PAR-04` no longer reads the database. `GET /api/v1/families/{familyId}` returns the member's email. No scenario then needs the database, so the read-only helper named in the story is not built. The criterion becomes "no scenario reads the database; the first one that needs it adds one read-only helper".
8. The step of `SRV-PAIR-07` with a second parent of the same family moves to a new scenario `SRV-PAIR-11`, `Planned: E03-F03`: no API adds a second parent yet. `PairingCodeErrorTests` covers the behavior at the integration level.
9. The pull request proves the workflow through a temporary `pull_request` trigger (section Workflow).
10. The `--local` mode of `story-comm.sh` ships on this branch.
11. The e2e project leaves `server.slnf` and stays in `linux.slnf` and `GameOver.slnx`. With the dev stack up, the backend loop `dotnet test --solution server.slnf` would otherwise run the whole suite, write into the dev database, and stop the shared Zitadel. ADR-0014 records the exception.

## Checked on the live dev stack (2026-12-23)

A throwaway program outside the repository ran against Zitadel v4.22.0 and the API image built from this commit. These are observations, not documented guarantees.

| Question | Observation |
|---|---|
| Can a test choose its client address? | Yes. With `Proxy__TrustedNetworks__0=172.16.0.0/12`, 21 starts with one `X-Forwarded-For` gave 20 times `201`, then `429`; a start with another address right after gave `201`. The container sees the Docker network's gateway as the remote address |
| How does a parent with an unverified email get a token? (FAM-02) | Sign in verified, do not call the API yet, set a new unverified email through the management API, then call the API with the same token: `POST /parents` gives `201` with `emailVerified: false`, `POST /families` gives `403` with `email-verification-required`. The JWT access token has no email claim, so the API asks userinfo, and caches that answer for the token's lifetime |
| Is the email change visible at once? | No. Userinfo still said verified directly after the change; the API saw the new value about 2 seconds later. Wait until userinfo shows the expected value before the first API call with that token |
| New token after an email or name change (PAR-04, PAR-05) | A new authorization in the same browser context returns a code without a password. This works for a changed email, a changed name, a request without `profile`, and another client. While the email is unverified it does not: Login V2 shows the account list |
| PAR-04 | After the email change, `POST /parents` gives `200` with the same ID, and `GET /families/{id}` shows the new email |
| PAR-05 | `login` becomes `Sam`, and stays `Sam` when the token has no `profile` scope |
| Another client (PAR-03) | A client created through `POST /management/v1/projects/{id}/apps/oidc` gets a token with the project audience; the API answers `401` to `POST /parents` and `GET /parents/me`. Once, the client was not usable right after creation, so wait for it |
| Device token (DID-01, DID-02) | `200` on the first try with `access_token`, `token_type`, `expires_in`, `id_token`, and no `refresh_token`. The metadata claim is an object with a base64 `family_id`. A foreign key gives `400` |
| Confirmation while Zitadel is stopped (PAIR-09) | `503` with `remainingAttempts` 2, then 1. Each call took 22 to 26 seconds. The poll stays `pending`. After the start, Zitadel answered within about 4 seconds, and the next confirmation gave `201` |
| Third failure in a row (PAIR-09) | **Not observed.** Another session on this PC started Zitadel in the middle of the check. The expected result (`remainingAttempts` 0, then the code error, poll `expired`) comes from reading `ConfirmPairingHandler` |
| Chromium download | Playwright's installer hung at 0 bytes for more than 10 minutes on this PC, so the check used the installed Edge. Half an hour later the same archive downloaded normally with curl. Cause unknown |

## Stack

New file `deploy/compose/docker-compose.e2e.yml`, always used on top of the dev file:

```yaml
services:
  api:
    environment:
      Proxy__TrustedNetworks__0: 172.16.0.0/12
      Proxy__TrustedNetworks__1: 192.168.0.0/16
```

The two ranges cover the networks Docker assigns by default. A comment in the file says why it exists: tests send `X-Forwarded-For`, so each simulated PC has its own rate limit partition. It is never used outside local and CI runs, and ports stay on `127.0.0.1`. The dev file already sets memory limits and contains no secrets.

Start order, the same locally and in CI: bootstrap `init`, `up` without the API, bootstrap `apply` (writes the API's audience, client ID, and key into `deploy/compose/.env`), `up` with `--profile api`.

## Test project

Rename `src/tests/e2e/GameOver.IdentityProvider.E2ETests` to `src/tests/e2e/GameOver.Server.E2ETests`, namespaces included. Existing test names and scenario IDs stay. Remove it from `server.slnf` (decision 11). Update `GameOver.slnx`, `linux.slnf`, `AGENTS.md`, `local-development.md`, and `.agents/rules/tests.md`.

The project still references no product project. The tests see the JSON a client sees, so a renamed contract property fails them. Small response records in the test project repeat only the fields the tests read; this is the reason for the copy.

No new package.

### Parts

| Part | Does |
|---|---|
| `E2ESettings` (extend) | API address, `E2E__Api__BaseUrl`, default `http://localhost:5081` |
| `StackProbe`, `E2EStack` (extend) | Also check `/health/ready` of the API. An unavailable stack is a failure when `GITHUB_ACTIONS` is `true`, otherwise inconclusive (the convention `Support/Elevation` already uses) |
| Compose runner (new) | Runs `docker compose` with both files from the repository root: stop and start a service, copy a file out of a container. Error text only, never arguments or output that can hold a secret |
| Zitadel admin (new) | Management API calls with the bootstrap's admin token, read from the `zitadel` container as `zitadel-bootstrap.cs` does and kept in memory: set email (verified or not), set first name, create and remove a client, count objects for `SRV-IDP-04`. Waits until a change is visible |
| Parent (new) | A signed-up parent with its open browser session. Gives a current access token, and a new one on request (other scopes, other client) without a password |
| API client (new) | Sends parent, device, and anonymous requests; returns status, headers, and JSON |
| Simulated PC (new) | An RSA 2048 key pair and its own random address in `198.18.0.0/15` (reserved for benchmarks, [RFC 2544](https://www.rfc-editor.org/rfc/rfc2544)). Starts and polls a pairing, builds the assertion, requests a token |

`OidcClient` gets the client and the scopes as parameters. `OidcClient`, `LoginV2`, `RedirectCapture`, `Mailpit`, `PasswordPacer`, and `Accounts` are reused, not copied.

### Rules for the tests

- Name: scenario ID, then `Method_Outcome_WhenCondition`, as the existing scenario tests.
- One test has one act. A scenario with several acts becomes several tests with the same ID; its status lists all of them.
- No test depends on another test or on run order. Scenario preconditions such as "SRV-DID-01 paired a PC" are arranged again.
- Each new parent costs one password step, so at least 11 seconds. Tests of one fixture may share a parent and family when they do not change them. Each test pairs its own PCs.
- Access tokens live 15 minutes. A test that waits longer or runs late asks its parent for a current token.
- Requests that confirm a pairing during the outage need a timeout of at least 60 seconds.
- Never retry a failed confirmation: each failure uses one of three attempts.
- Assertion messages and logs hold no token, code, key, or email.

### Scenarios that need care

| Scenario | How |
|---|---|
| `SRV-PAIR-02`, `SRV-PAIR-08` | The stack setup starts one pairing that nobody confirms. Both tests wait for the rest of its 10 minutes, then use it. The wait is at most 10 minutes for the whole run. Get the parent token after the wait |
| `SRV-PAIR-03` | One simulated PC sends 21 starts from its own address |
| `SRV-PAIR-08` | Compares the bodies without the trace ID: unknown, expired, confirmed by another parent, and malformed |
| `SRV-PAIR-09` | Four tests, one act each: the first failure, recovery, the third failure, and the next confirmation after it. Each stops Zitadel, always starts it again (also after a failed assertion or a timeout), and waits until it answers. The parent must have called the API before the stop, so its userinfo answer and the provider metadata are cached. If the third failure behaves differently from the scenario, ask on the channel, do not adapt the scenario |
| `SRV-PAIR-10` | A parent of its own. Ten unknown codes, then a valid code gives `429`; the PC's poll still returns `pending`; another parent's preview works |
| `SRV-PAR-03` | Creates a client with a random name, waits until it is usable, and removes it afterwards |
| `SRV-FAM-02` | The order in the table above |
| `SRV-IDP-04` | Runs `apply` once as arrange and once as act. Exit code 0, and every reported line ends with `unchanged`. One project, one `web-panel`, one `gameover-api` with one key, one `Mailpit` provider. `IdentityProvider:ParentClientId` of the API equals `Oidc:ClientId` of the panel host. Stored User Secrets are equal before and after; a difference is reported by key name, never by value |
| `SRV-DID-01` | Requests the token with a short retry, because the new key can take a moment to become usable |
| `SRV-ACC-03` | Waits a few seconds for the unmapping: it runs from an integration event after the commit |

## Workflow

New file `.github/workflows/e2e.yml`:

- Triggers: `schedule` at 02:17 UTC (not on the hour, when GitHub says delays are likely) and `workflow_dispatch`. `permissions: contents: read`. One run at a time.
- One job on `ubuntu-latest`, `timeout-minutes: 60`. Every step is named, actions use the commit SHAs of `ci.yml`; `actions/upload-artifact`, new in this repository, is pinned to v7.0.2.
- Steps: check out, set up .NET, cache NuGet, cache the Playwright browser, build the test project, install Chromium (own step, own timeout of 10 minutes, because the download hung here), bootstrap `init`, start the stack with `--build`, bootstrap `apply`, start the API, run the suite.
- On failure only: collect logs of `api`, `migrate`, `zitadel`, `zitadel-login`, and `identity-proxy`, and keep them as an artifact for 7 days. Never upload `.env`, User Secrets, or resolved compose configuration. The stack and its credentials exist only on that runner.
- Standard GitHub-hosted runners are [free for public repositories](https://docs.github.com/en/billing/concepts/product-billing/github-actions), so the hosting budget does not change.

Two GitHub rules go into the documentation: the failure mail goes to [whoever last changed the cron line](https://docs.github.com/en/actions/concepts/workflows-and-actions/notifications-for-workflow-runs), and a schedule in a public repository is [disabled after 60 days without activity](https://docs.github.com/en/actions/reference/workflows-and-actions/events-that-trigger-workflows#schedule).

A scheduled or manual workflow must exist on the default branch before it can run, so this one cannot be started before the merge. To prove it in the pull request, the developer adds a temporary `pull_request` trigger as the last commit of the branch. The developer does not push: the owner pushes and opens the pull request, the `Server e2e` run must be green, and the commit is reverted before the merge.

## Acceptance criteria and tests

All tests are e2e tests of `GameOver.Server.E2ETests`, unless noted.

| Criterion | Proof |
|---|---|
| Compose stack from the built image, migration job, PostgreSQL, Mailpit; memory limits; no secrets in the file | The workflow run. The overlay adds two settings; the dev file holds the rest |
| Scenarios run over HTTP; each test name contains its ID | Test names in the catalog |
| Every server scenario at story start is automated | 31 new and 9 existing. Exceptions with their reason in the catalog: `SRV-DID-03`, `SRV-DID-04` (`Planned: E04-F04`), and the moved step (`SRV-PAIR-11`, `Planned: E03-F03`) |
| Database helper | Not needed (decision 7) |
| Nightly and manual workflow, images from the commit under test, named steps, pinned actions, not required | A green run of `e2e.yml` on the pull request through the temporary trigger |
| A stack that is down fails in CI | Unit-level test of the decision (reachable or not, CI or not), next to the existing helper tests |
| Security-sensitive behavior has negative and cross-family scenarios | `SRV-PAR-03`, `SRV-FAM-02`, `04`, `06`, `SRV-PAIR-07`, `08`, `10`, `SRV-DID-02`, `SRV-DEV-02`, `SRV-ACC-04` |
| Local instructions | `local-development.md`; the developer follows them once from a stopped stack |

New helper logic that needs no stack (assertion building, settings, the CI decision, reading bootstrap output) gets helper tests like the existing ones.

## Stages

1. Rename, overlay, helpers, workflow, and the 7 `SRV-DEV` and `SRV-ACC` scenarios.
2. 18 regular scenarios: `SRV-PAR-01`, `02`, `05`; `SRV-FAM-01` to `06`; `SRV-PAIR-01`, `04`, `05`, `06`, `07`, `08`, `10`; `SRV-DID-01`, `02`.
3. 6 special scenarios: `SRV-PAIR-02`, `03`, `09`; `SRV-PAR-03`, `04`; `SRV-IDP-04`.

`SRV-PAIR-08` needs the expired pairing, so the shared pairing is built in stage 2.

## Documentation

- Scenario files: statuses. `families.md` names the e2e tests and keeps the integration tests in its observations. `parents.md`: `SRV-PAR-04` observes the email through the family, preconditions name the compose `api`. `device-pairing.md`: `SRV-PAIR-07` without the second parent, new `SRV-PAIR-11`. `device-identities.md`: `SRV-DID-03`, `04`.
- Catalog `README.md`: `Planned:` may name a feature while no story exists; a status may list several tests; the environment uses the overlay and Zitadel.
- `local-development.md`: one section for the whole suite: start commands with the overlay, settings, run time, that it writes to the dev database and stops Zitadel once per outage test, and that nobody else should use the stack during a run. Plus the workflow and the two GitHub rules.
- `E15-e2e-scenarios.md`: story status, notes, the changed criterion (decision 7), the exceptions, the E15-F02 row (Zitadel), and the E15-F03-S01 criterion (decision 5).
- Notes on E04-F04 and E03-F03: automate their waiting scenarios.
- `.agents/rules/tests.md`: the new helpers.

## Approvals

- ADR: one sentence in ADR-0014, section "Solution filters" (decision 11). New dependency, rule change, new kind of child data, hosting cost: none.
- Approved by the owner on 2026-12-23: decisions 1 to 11. Nothing is open.

## Notes for the developer

- The dev stack on this PC is shared with other sessions. One started Zitadel during the live check. Tell the owner before a full run, and suspect this first when `SRV-PAIR-09` fails locally.
- A worktree has no `deploy/compose/.env`. Copy it from the main clone. Do not run `init` for a new one: Zitadel's data exists already.
- Install Chromium before the first task that needs a browser. If the installer hangs again, stop it, delete `%LOCALAPPDATA%\ms-playwright\__dirlock`, and retry once; then tell the owner instead of changing the browser of the suite.

## Left to the developer

Class and file names, grouping of tests into fixtures, wait intervals within the limits above, and the exact log collection command.

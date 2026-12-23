# Manual test tooling design

Story: E01-F03-S08
Communication: comm/e01-f03-s08

## Intent

An AI agent (or the owner) tests a server feature by hand through one entry point: the skill `manual-test` and the script `dev-test.cs`. The agent gets a running system, a signed-in parent, and a paired PC without searching the documentation or writing its own scripts, and the owner's development data stays untouched.

Why now: the manual test of the transactional outbox (E01-F01-S09) worked, but most of its effort went into plumbing that the next agent would write again: a parent token without the Bruno app, a device token, a separate database, running from a worktree, and ways to provoke failures. The documentation described the parts, so another document would not remove that work.

## Goals

- One command brings up everything needed, also from a worktree.
- Parents and simulated PCs are created without a browser, email, or a VM.
- Bruno requests run with valid tokens that the agent never sees or handles.
- Everything the tools create can be removed with one command.
- The skill leads to the right document section instead of repeating it.

## Non-goals

- Windows client tests. The skill points to the VM section of `docs/operations/local-development.md` and to `docs/operations/test-scenarios/windows-sessions.md`. The whole path on a VM is E01-F03-S05.
- Automated e2e tests (E15).
- Splitting `local-development.md` (E01-F03-S09).
- Changing the API, its contract, or the compose file.

Anti-goals: the tools must never touch the database `gameover`, delete Zitadel users they did not create, print a token, or work against anything but `localhost`.

## Approaches

How the parent signs in decides the shape of the script:

| Approach | Trade-off |
|---|---|
| **A. Zitadel API (chosen by the owner)** | No browser and no email, works in any agent tool. Reads service tokens of the local Zitadel from Docker, as `zitadel-bootstrap.cs` already does. Does not exercise the registration page, which the e2e tests cover |
| B. Playwright, reusing the e2e test code | The real path of a parent, but needs Chromium, is limited to one password step per 10 seconds, and the code would have to move out of the test project |
| C. The agent signs in through its own browser tool | Almost no code, but needs such a tool and repeats the steps in every session |

Verified on 2026-12-23 against Zitadel v4.22.0 of the dev compose with a throwaway script:

- `login-client` creates a user with `POST /v2/users/human` (`email.isVerified: true`, no password), opens a session with `POST /v2/sessions` and only a user check, and finishes the authorization request with `POST /v2/oidc/auth_requests/{id}` ([flow](https://zitadel.com/docs/guides/integrate/login-ui/oidc-standard)). The authorize endpoint answers `302`; its `Location` carries the ID as `authRequest`.
- The code exchange returns a 15-minute access token and a refresh token, and the refresh works. The API accepts the token: `POST /api/v1/parents` and `POST /api/v1/families` return `201` with `emailVerified: true`.
- The proxy limits `POST /v2/sessions` to one request per 10 seconds, like password steps, so two parents in a row need a pause.
- `login-client` cannot delete a user (`403`); the token of `bootstrap` can (`200`).

## Decisions

Owner decisions of 2026-12-23:

| Decision | Reason |
|---|---|
| Script plus skill, no new document | The gap is repeated work, not missing text |
| Parent sign-in through the Zitadel API | Table above |
| A PC is simulated: RSA key, pairing through the public API, token from Zitadel. The command is called `fake-device` and its help says that it does not run Windows | To the server a PC is a key and a device record. The name must not suggest a VM |
| A separate, always empty database `gameover_test`, not a copy of `gameover` | Repeatable results; the owner's data stays untouched |
| Failure injection is SQL in the skill, not script commands | Each feature needs its own failures |
| Tokens and keys live in `.scratch/` and are never printed | `.scratch/` is git-ignored |
| The model may load `manual-test` by itself; `manual-test-plan` stays as it is and writes plans that `manual-test` runs | The entry point must be found without the owner naming it |
| Splitting `local-development.md` is its own story | It would bury this change in review |

Calls made while writing, for the owner to check:

- No `token` command. `bru` renews expired tokens itself, so a separate command would have no use.
- `up` run again rebuilds and restarts the API and keeps the data. This covers "fix the code and test again" and "kill the API and start it again".
- `parent` also creates the parent's family, because `fake-device` needs one. `--no-family` skips it for tests of family creation.
- Several parents and PCs are supported, because cross-family checks need two families.
- `fake-device` can stop after the start and finish later, because the Bruno collection hides the pairing code from the CLI output and no command would otherwise give the agent a key. Without this, wrong, reused, and foreign codes could not be tested.
- One test environment per machine. The compose stack, ports, and database are shared by all worktrees, so a second `up` from another worktree is refused.
- The script has no automated tests, like the two existing development scripts. The acceptance run below proves it.

## Script

`deploy/compose/scripts/dev-test.cs`, a file-based C# app run from `src/`. Its classes live in `deploy/compose/scripts/dev-test/*.cs` and are added with `#:include`; the entry file then has to start with `#!/usr/bin/env -S dotnet --` (CA2266). No packages.

```
dotnet run ../deploy/compose/scripts/dev-test.cs -- <command>
```

| Command | Behavior |
|---|---|
| `up` | Starts what is missing of the stack, creates `gameover_test`, publishes the API from the current checkout, applies migrations, starts the API on `http://localhost:5080`, waits for `/health/ready` |
| `parent [--no-family]` | Creates a verified parent, its account, and its family. Prints number, parent ID, and family ID |
| `fake-device [--parent <n>]` | Pairs a simulated PC with that parent's family. Prints number and device ID |
| `fake-device --start-only` | Only starts a pairing. Prints number, pairing ID, and the code the PC would show |
| `fake-device --finish <n>` | After the pairing was confirmed through `bru`, reads the identity and gets the token |
| `bru <request> [--parent <n>] [--device <n>] [--var <name>=<value>]... [--collection <folder>]` | Runs one request of the collection. `--collection` uses a changed copy, for example with a short request timeout |
| `cleanup` | Runs the host command `cleanup` against `gameover_test`; its exit code is the exit code of the script |
| `status` | Checkout, commit, API process ID and log path, database, parents, PCs. No secrets |
| `down` | Removes everything created |

`--parent` and `--device` are 1-based numbers in order of creation and default to the last one created. Exit codes: 0 success, 1 failure with one readable message, 2 wrong usage.

### State

`.scratch/dev-test/` of the **main checkout** (parent of `git rev-parse --path-format=absolute --git-common-dir`), so every worktree sees the same environment. `state.json` holds: checkout path and commit, compose services the script started, API process ID and start time, parents (user ID, parent ID, family ID, tokens, expiry), and devices (pairing ID, device ID once paired, parent number, private key, key ID, token endpoint, audience, scopes, token, expiry). It is saved after every created object, so `down` can remove a half-finished run. An exclusive lock file guards every read-change-write of the state, token renewal included, so parallel `bru` calls do not spend the same refresh token. `bru` and `cleanup` do not hold it while the request or the job runs. The folder also holds the published host and the logs.

### up

1. If a state exists for another checkout, stop and name that checkout. If port 5080 is taken by a process other than the recorded one, stop and name the port, on Windows also the process.
2. Read `deploy/compose/.env` of the main checkout; worktrees do not have it. If it or the User Secrets written by `zitadel-bootstrap.cs apply` are missing, stop and point to the "Set up" section of local development.
3. Record which compose services run, then `docker compose --env-file <main>/deploy/compose/.env -f <checkout>/deploy/compose/docker-compose.dev.yml up -d --wait --no-recreate identity-proxy`. Naming this service starts PostgreSQL, Zitadel, Login V2, and the proxy, and never `migrate`, which would migrate the owner's database. `--no-recreate` keeps running containers when the compose file of a worktree differs. Mailpit depends on `migrate` in the compose file, so it is started separately with `up -d --no-deps --no-recreate mailpit`; without it the API could not send email.
4. Create `gameover_test` when the state does not have it. If the database exists without a state, stop and tell the user to run `down`.
5. Stop the recorded API, then `dotnet publish` the host to `.scratch/dev-test/host/`. A separate folder keeps the build output of the checkout free, so tests and builds run while the API runs.
6. Run `migrate`, then start the API as a detached process with its output in `api.log`. Both take their environment from the matching profile in `launchSettings.json` with only `Database__ConnectionString` replaced, so a new setting needs no change here.
7. Poll `/health/ready` for up to 60 seconds. On failure print the last lines of the log.

### parent

The flow verified above, with the token of `login-client` copied from the Zitadel container. Client ID, client secret, and project ID come from the User Secrets `gameover-web-host`. The address is `dev-test-<8 hex>@example.com`, the first name `Tester<n>`. The user ID is saved right after creation. On `429` from the session call the script says so, waits for `Retry-After` (10 seconds without the header), and tries again up to three times. Then `POST /api/v1/parents`, and `POST /api/v1/families` unless `--no-family`.

### fake-device

1. Create an RSA key of 2048 bits.
2. `POST /api/v1/devices/pairing-requests`, then `POST /api/v1/devices/pairings` as the parent, then read the identity from the pairing status.
3. Get the token with a JWT assertion as described in `docs/operations/test-scenarios/e2e/server/device-identities.md`, with audience and scopes from the pairing status.

`--start-only` ends after the first request, and the preview and confirm requests then run through `bru` with `--var pairingUserCode=<code>`. The code is printed on purpose: it is what a PC shows on its screen, and it is only valid for a short time in the local system. `--finish` fails with a clear message while the pairing is pending or expired. `bru` refuses `--device <n>` for a PC without a token, and the default is the last PC that has one.

The API allows 20 pairing starts per network in 10 minutes; the script reports a `429` with its `Retry-After`.

### bru

- Renews the parent's and the device's token when less than two minutes are left.
- Writes a temporary Bruno environment file to `.scratch/dev-test/`: a copy of the collection's `environments/local.yml` with `baseUrl`, both tokens, `familyId`, `deviceId`, and the `--var` values appended (the last value of a name wins). It runs the pinned CLI version with `--env-file` in the `bruno/` folder of the checkout, and deletes the file in a `finally`. The CLI ignores `--env` next to `--env-file`, so the copy keeps the defaults of `local`. Tokens never appear in a command line. Verified: the CLI 4.4.0 accepts a YAML file outside the collection, and JSON values survive, which they do not with `--env-var` through `npx.cmd`.
- `--var` wins over the values the script sets, so a wrong ID or token can be sent on purpose.
- The Bruno output goes to the console unchanged.

### down

1. Stop the API only if the process ID and start time match the state.
2. Start PostgreSQL and Zitadel if they are stopped. Read the subjects in `identity.device_identities` of `gameover_test`: PCs paired by hand through Bruno have a Zitadel user too.
3. Delete these and the parents of the state in Zitadel with the token of `bootstrap`. `404` counts as deleted.
4. Drop `gameover_test`.
5. Stop the compose services that `up` started, and only those.
6. Delete `.scratch/dev-test/`.

A failed step is reported and keeps the state, so `down` can run again. Without a state, `down` drops `gameover_test` if it exists and says that Zitadel users of a lost run cannot be found.

## Skill

`.agents/skills/manual-test/SKILL.md`, model invocation allowed. Description: use when testing a server feature, story, or pull request by hand, calling the API, or checking results in the database. English, terse, links instead of copies. Sections:

1. **Scope:** server features here; Windows client, web panel, and automated e2e go to a table with the document for each.
2. **Before you start:** the checkout with the tested commit, the commit in the report, a plan from `.scratch/<story ID>-manual-test-plan.md` when there is one, otherwise a short scenario list that covers success, refusals, failure in the middle, repetition, concurrency, foreign family, and logs.
3. **Run:** the script commands in order, how to read the database (`docker exec gameover-dev-postgres-1 psql -U postgres -d gameover_test`), and where the API log is.
4. **Where to look:** a table from task to document section.
5. **Rules:** only `gameover_test`; no product code changes; never print tokens or `state.json`; a positive control next to every refusal; do not present a failure caused by the test setup as a product defect, find who can cause it in real use first; `down` at the end.
6. **Report:** tested commit, table of scenarios with results, defects with steps, what was not tested, what is left on the machine.

`.agents/skills/manual-test/references/failure-recipes.md` holds SQL and steps used in the outbox test, each with its cleanup:

| Recipe | Purpose |
|---|---|
| Audit triggers with transaction IDs | See rows that live for milliseconds, and prove that two changes share a transaction |
| Refuse trigger | Make an insert, update, or delete fail |
| Held advisory lock | Make a handler wait; includes the default command timeout of 30 seconds |
| Killed API | Crash in the middle of a delivery |
| Aborted request | Client timeout through the request's `settings.timeout` in a copy of the collection, run with `bru --collection` |
| Aged rows | Move a timestamp back instead of waiting, for example the 5 minutes of the outbox |
| Two parallel `cleanup` runs | Concurrency |
| Migration over existing data | In one checkout: switch to the `main` commit, `up`, add data, switch back to the branch, `up` again. `up` keeps the data and applies the new migrations. The `main` commit must contain the script |

## Other changes

- `bruno/Devices/report-accounts.yml`: the list becomes `{{accounts}}`, with today's list as the default in the environments `local`, `docker`, `dev`, and `prod`.
- `docs/operations/local-development.md`: a short section "Test environment" with the commands and the note that `login-client` can sign in as any user of the local Zitadel. `docs/operations/api-requests.md`: one sentence that points to `bru` for terminal use.
- `AGENTS.md`: one line under Commands: manual testing goes through the skill `manual-test`. `.agents/README.md`: the skill in the table.
- Backlog: E01-F03-S08 and E01-F03-S09.

## Acceptance checks

All are manual, on Windows with the dev stack. The scripts have no test project, and what matters here is behavior against the real Zitadel, Docker, and API.

| Criterion | Check |
|---|---|
| `up` works from a worktree and leaves `gameover` alone | Compare the migration history and row counts of `gameover` before and after |
| `up` twice keeps data and restarts the API | A family created before is still returned; the process ID changed |
| `up` from a second checkout is refused | Message names the first checkout |
| Parent and PC without a browser | `parent`, `fake-device`, then `bru Devices/get-current-device.yml` returns `200` |
| Pairing step by step | `fake-device --start-only`, a wrong code through `bru` returns `400`, the right code `201`, `--finish` gets a token |
| Migration over existing data | `up`, data, a throwaway migration, `up` again: data and migration are there. The recipe with `main` works only after this story is merged |
| Cross-family | Two parents created one right after the other; reading the first family as the second returns `404` |
| Token renewal | Set the expiry in `state.json` to the past; `bru` still gets `200` |
| Wrong token on purpose | `--var parentAccessToken=x` returns `401` |
| Several accounts | `bru Devices/report-accounts.yml --var accounts=[...]` with three accounts stores three rows |
| No secrets printed | The output of a full run contains no `eyJ`, no `PRIVATE KEY`, and no client secret |
| `down` removes everything | No `gameover_test`, no `dev-test-` user or paired PC in Zitadel, no `.scratch/dev-test/`, a stack that ran before still runs |
| `down` after an interrupted run | Stop `up` or `parent` halfway; `down` succeeds |
| The skill is enough | A fresh agent session, given only "test pairing by hand", runs the scenario without asking how to start the system |
| Formatting and warnings | `dotnet csharpier check --config-path .csharpierrc ../deploy/compose/scripts` passes; the script builds without warnings |

## Order

Implementation starts after the pull request of E01-F01-S09 is merged, on a branch from the updated `main`: the recipes for aged rows and a killed API need the table `families.outbox_messages` and the job `families-outbox`.

## Approvals

- ADR: none. The script is a development tool under the existing rules in `deploy.md`.
- New dependency, child data, hosting cost: none.
- Rules change: none.

## Left to the builder

File split inside `dev-test/`, message texts, and whether small helpers shared with `zitadel-bootstrap.cs` (running a command, reading User Secrets) move into a common included file. If they do, `zitadel-bootstrap.cs` must keep its behavior.

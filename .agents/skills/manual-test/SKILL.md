---
name: manual-test
description: Use when testing a server feature, story, or pull request of this repository by hand, calling its API with real tokens, or checking results in the database.
---

# Manual test

You test the server by hand against a real API, PostgreSQL, and identity provider. The script `deploy/compose/scripts/dev-test.cs` starts a separate environment and handles every token; you never need one yourself.

## 1. Scope

This skill covers server features: the API, its database, its cleanup jobs, and simulated PCs. For anything else, open the document in section 4.

## 2. Before you start

1. Work in the checkout that has the tested commit (`git worktree list`). The script runs the API of the checkout it lies in, uncommitted changes included. Note the commit for the report.
2. Use the plan `.scratch/<story ID>-manual-test-plan.md` when it exists.
3. Without a plan, write a short scenario list first: success, each refusal, a failure in the middle, repetition, two requests at the same time, a foreign family, and what the logs show.

## 3. Run

There is one environment per machine. Run `status` first: when it shows an environment that you did not start, somebody may be using it, so ask before you run `down` or `up`.

From `src/`, with Docker running (`$t` only shortens the examples):

```powershell
$t = '../deploy/compose/scripts/dev-test.cs'
dotnet run $t -- up                       # stack, empty database gameover_test, API on http://localhost:5080
dotnet run $t -- parent                   # verified parent with a family; run it twice for a foreign family
dotnet run $t -- fake-device              # paired PC in the family of the last parent, or --parent <n>
dotnet run $t -- bru Families/get-family.yml --parent 1
dotnet run $t -- status                   # numbers and IDs of parents and PCs, API process ID, log path
dotnet run $t -- down                     # always at the end
```

- `bru` runs one request file of `bruno/`, with the tokens, `familyId`, and `deviceId` of the chosen parent and PC (default: the last ones). Read the status line `<status> <method> <url>`, not the exit code: Bruno returns 0 for 4xx and 5xx too.
- `--var <name>=<value>` sets any variable of the request except the addresses `baseUrl` and `identityProviderUrl`, and wins over the values of the script, so you can send a wrong ID or token on purpose. The request file shows its variables as `{{name}}`. Take IDs from earlier output: values that one run stores are gone in the next.
- Pairing step by step: `fake-device --start-only` (no `--parent`: the confirming parent decides the family) prints the pairing ID and the code a PC would show. `bru Devices/preview-pairing.yml` and `bru Devices/confirm-pairing.yml` take `--var pairingUserCode=<code>`, `bru Devices/get-pairing-status.yml` takes `--var pairingId=<ID>`, and `fake-device --finish <n>` fetches the token of the PC afterwards.
- `up` again rebuilds and restarts the API and keeps the data: use it after a code change or a killed API.
- `cleanup` runs the cleanup jobs, for example delivery of stored events.
- Database: `docker exec gameover-dev-postgres-1 psql -U postgres -d gameover_test -c "<SQL>"`. The schemas are the module names, such as `identity`, `families`, `devices`; `\dt families.*` lists tables and `\d <table>` columns: look names up, do not guess them.
- API log: the path from `status`. The level starts the line: `warn:` and `fail:` mark what to read. `up` starts a new log.
- To make something fail or wait (refused write, lock, killed API, timeout, old rows, parallel jobs, migrations), use [failure recipes](references/failure-recipes.md).


## 4. Where to look

| Task | Document |
|---|---|
| All commands and options of the script | [Test environment](../../../docs/operations/server-development.md#test-environment) |
| Stack does not start, `.env` or User Secrets are missing | [Identity provider](../../../docs/operations/server-development.md#identity-provider) |
| Emails | [Read emails in Mailpit](../../../docs/operations/server-development.md#read-emails-in-mailpit) |
| Bruno collection | [API requests](../../../docs/operations/api-requests.md) |
| Known scenarios with expected results | [e2e server scenarios](../../../docs/operations/test-scenarios/e2e/server/), one file per area |
| Windows service and sessions | [Windows service](../../../docs/operations/windows-service.md), [Windows test VM](../../../docs/operations/windows-test-vm.md), [Windows sessions](../../../docs/operations/test-scenarios/windows-sessions.md) |
| Web panel | [e2e web scenarios](../../../docs/operations/test-scenarios/e2e/web/README.md) |
| Automated server scenarios | [Run the server e2e tests](../../../docs/operations/server-development.md#run-the-server-e2e-tests) |
| Writing a full test plan first | [manual-test-plan](../manual-test-plan/SKILL.md); the owner starts it |

## 5. Rules

- Write only to the database `gameover_test`. `gameover` holds the owner's data.
- Do not change product code, except a throwaway migration that a recipe asks for.
- Never print or copy tokens, User Secrets, `.env`, or the file `state.json` in `.scratch/dev-test/` of the main checkout.
- Next to every refusal, run a valid request that differs only in the tested property. Without it a refusal proves nothing.
- Never present a failure that your setup caused as a product defect. First find who can cause it in real use.
- Rate limits and attempt limits are intended, not defects. Before you report a refusal, check `DeviceRateLimits`, `PairingAttemptLimits`, `PairingRequest.MaxCompletionAttempts`, and the proxy rate limit in `deploy/compose/docker-compose.dev.yml` (parent sign-in; the script waits).
- Windows PowerShell 5.1 strips the quotes from JSON in `--var`. Use `pwsh` 7.3 or later, or Bash, for `--var 'accounts=[{"sid":"S-1-5-21-1-2-3-1001","displayName":"Anna","isAdmin":false}]'`.
- Bruno replaces `{{name}}` inside a value too when a variable with that name exists.
- Run `down` at the end, also after a failure. It removes what the script created and stops only the services that `up` started.

## 6. Report

- Tested commit, and whether the checkout had uncommitted changes.
- Table of scenarios: action, expected, actual, result, and the control request.
- Defects with steps to repeat them.
- What was not tested, and why.
- What is left on the machine: the output of `down`, and anything else you created.

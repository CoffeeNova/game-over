# Manual Test Tooling Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

Story: E01-F03-S08

Communication: branch `comm/e01-f03-s08`, file `communication.md`, script `.agents/scripts/story-comm.sh`

**Goal:** An agent or the owner tests a server feature by hand with one script (`dev-test.cs`) and one skill (`manual-test`).

**Architecture:** A file-based C# app drives the existing dev compose stack, a separate database, and a published copy of the API. It keeps what it created in one state file, so `down` can remove it. The skill tells the agent how to use the script and links to the documents.

**Tech Stack:** .NET SDK pinned in `src/global.json` (file-based app, no packages), Docker Compose, Zitadel v4.22.0 HTTP API, PostgreSQL 18 through `docker exec ... psql`, `@usebruno/cli@4.4.0`.

**Spec:** `docs/superpowers/specs/2026-12-23-manual-test-tooling-design.md`

**Branch:** `feat/e01-f03-s08-manual-test-tooling`, created from `origin/main` after the pull request of E01-F01-S09 is merged; it also brings this plan and the spec to `main`.

## Global Constraints

- Start only after the pull request of E01-F01-S09 is merged, on a branch from the updated `origin/main`.
- Read `.agents/rules/deploy.md`, `csharp.md`, and `csharp-style.md` first. Run every `dotnet` command from `src/`.
- Only `localhost`: API `http://localhost:5080`, Zitadel `http://localhost:8080`. No option or variable changes a host.
- Never open or change the database `gameover`. Never start the compose service `migrate`.
- Delete only Zitadel users recorded in the state or found in `identity.device_identities` of `gameover_test`.
- Never print or put into a command line: tokens, private keys, client secret, assertions, authorization codes, refresh tokens. Errors from Zitadel's token, session, and authorization calls report the step and the HTTP status, not the body. The pairing user code is the one exception and may be printed.
- Exit codes: 0 success, 1 failure with one readable message and no stack trace, 2 wrong usage.
- No packages, no new project, no change to the API, its contract, or the compose file.
- The script has no automated tests (owner decision). Each task ends with a check against the real stack.
- Nothing outside `docs/superpowers/` mentions the spec or this plan. No em-dashes; Markdown paragraphs are never hard-wrapped.

## Review Focus

- A secret in console output, including the error path of a failed token request (Tasks 3, 4, 5).
- `down` when `up`, `parent`, or `fake-device` was interrupted at any step (Tasks 2, 3, 4).
- The process ID in the state was reused by another program: `down` and `up` must not stop it (Task 2).
- Two `bru` calls at the same time with an expired token: both succeed (Task 5).
- A `--var` value with quotes, a colon, or `{{`: it arrives unchanged (Task 5).

---

### Task 1: Script skeleton, paths, and state

**Files:**
- Create: `deploy/compose/scripts/dev-test.cs`
- Create in `deploy/compose/scripts/dev-test/`: `Checkout.cs`, `TestState.cs`, `StateStore.cs`, `Command.cs`, `UserSecrets.cs`

**Interfaces (produces):**

```csharp
internal sealed record Checkout(string Root, string MainRoot, string Commit)
{
    public static Task<Checkout> Find(CancellationToken cancellationToken);
}

internal sealed class TestState // serialized to state.json
{
    public required string CheckoutRoot { get; init; }
    public required string Commit { get; set; }
    public required List<string> ServicesRunningBefore { get; init; }
    public bool DatabaseCreated { get; set; }
    public ApiProcess? Api { get; set; }
    public List<TestParent> Parents { get; init; }
    public List<TestDevice> Devices { get; init; }
}

internal sealed record ApiProcess(int Id, DateTimeOffset StartedAt);

internal static class StateStore
{
    public static Task<TestState?> Read(CancellationToken cancellationToken);
    public static Task Update(Func<TestState, Task> change, CancellationToken cancellationToken); // lock, read, change, write
    public static Task Create(TestState state, CancellationToken cancellationToken);
}
```

`TestParent`: `UserId`, `ParentId?`, `FamilyId?`, `AccessToken?`, `RefreshToken?`, `ExpiresAt?`. `TestDevice`: `PairingId`, `ParentNumber?`, `PrivateKeyPem`, `DeviceId?`, `Subject?`, `KeyId?`, `TokenEndpoint?`, `AssertionAudience?`, `Scopes?`, `AccessToken?`, `ExpiresAt?`.

**Requirements:**
- `dev-test.cs` starts with `#!/usr/bin/env -S dotnet --` (without it the build fails with CA2266), then one `#:include dev-test/<file>.cs` line per file. The file must have LF line endings and no BOM, or the first line does not work on Linux; add `deploy/compose/scripts/dev-test.cs text eol=lf` to `.gitattributes`.
- `Checkout.Root` comes from `AppContext.GetData("EntryPointFileDirectoryPath")`, as in `zitadel-bootstrap.cs`. `MainRoot` is the parent folder of `git rev-parse --path-format=absolute --git-common-dir`.
- The state folder is `<MainRoot>/.scratch/dev-test/`. Write `state.json` to a temporary file in the same folder and move it over the old one, so an interrupted write leaves a readable state.
- The lock is `<MainRoot>/.scratch/dev-test.lock`, opened with `FileShare.None`. It is outside the state folder so that `down` can delete the folder. Retry for up to 60 seconds, then fail with a message.
- `Command` and `UserSecrets` follow `zitadel-bootstrap.cs`. Either move them into included files that both scripts use, or keep small copies. If they move, `zitadel-bootstrap.cs -- apply` must report the same lines as before.
- One place parses the arguments. An unknown command, unknown option, missing value, or a number that is not positive prints the usage and returns 2. The usage text for `fake-device` says: "Simulates a paired PC for server tests. It does not run Windows."

- [ ] **Step 1:** Write the files with every command except `status` answering "not implemented" and returning 1. `status` without a state prints `No test environment.` and returns 0.
- [ ] **Step 2:** Check: `dotnet run ../deploy/compose/scripts/dev-test.cs -- status` prints the line and returns 0; without arguments and with `--parent 0` it returns 2; the build shows no warnings.
- [ ] **Step 3:** `dotnet csharpier check --config-path .csharpierrc ../deploy/compose/scripts` passes.

### Task 2: `up`, `status`, `cleanup`, and `down`

**Files:**
- Create in `deploy/compose/scripts/dev-test/`: `ComposeStack.cs`, `TestDatabase.cs`, `ApiHost.cs`, `UpCommand.cs`, `DownCommand.cs`, `StatusCommand.cs`
- Modify: `deploy/compose/scripts/dev-test.cs`

**Interfaces:**
- Consumes: `Checkout`, `StateStore`, `Command`, `UserSecrets`.
- Produces: `TestDatabase.Query(string sql, CancellationToken)` returning lines (`psql -At`), `ApiHost.Run(string command, CancellationToken)` returning the exit code, `DownCommand` with one method per removal step so Tasks 3 and 4 can fill in the user removal.

**`up`, in this order:**

1. Refuse when a state exists with another `CheckoutRoot`: name that folder and say to run `down` first. The same checkout with another commit is allowed; update `Commit`.
2. Refuse when port 5080 is in use and the recorded API is not running. On Windows name the process that holds it; elsewhere naming the port is enough.
3. Check `<MainRoot>/deploy/compose/.env` and the User Secrets `gameover-host` (`IdentityProvider:Audience`, `IdentityProvider:ParentClientId`, `IdentityProvider:Management:ServiceAccountKey`) and `gameover-web-host` (`Oidc:Audience`, `Oidc:ClientId`, `Oidc:ClientSecret`). Name missing keys, never values, and point to `docs/operations/local-development.md#set-up`.
4. Without a state, read the running services (`docker compose ... ps --services --status running`) and create the state **before** starting anything.
5. Start the stack. Both commands use the same prefix:

```
docker compose --env-file <MainRoot>/deploy/compose/.env -f <Root>/deploy/compose/docker-compose.dev.yml
  up -d --wait --no-recreate identity-proxy
  up -d --no-deps --no-recreate mailpit
```

6. Database. If `gameover_test` exists and `DatabaseCreated` is false: stop and say to run `down`. Otherwise set `DatabaseCreated = true`, save, then `CREATE DATABASE gameover_test`. On a repeated `up` create it again only if it is missing.
7. Stop the recorded API, then publish: `dotnet publish server/host/GameOver.Host/GameOver.Host.csproj -c Debug -o <state folder>/host -p:OpenApiGenerateDocumentsOnBuild=false`, working folder `<Root>/src`. The property keeps the committed API contract out of the run; check with `git status` that it does.
8. Run `migrate`, then start the API. Fail when `migrate` returns a code other than 0.
9. Poll `GET /health/ready` once per second for up to 60 seconds. Stop early when the process has exited. On failure print the last 30 lines of `api.log`.
10. Print the URL, the log path, the database name, the commit, and whether the checkout has uncommitted changes.

**Running the host:** `dotnet <state folder>/host/GameOver.Host.dll [migrate|cleanup]`, working folder `<state folder>/host`. The environment comes from the launch profile of the same name in `<Root>/src/server/host/GameOver.Host/Properties/launchSettings.json` (`GameOver.Host` for the API) with these changes: `Database__ConnectionString` = `Host=localhost;Port=5432;Username=postgres;Database=gameover_test`, and for the API `ASPNETCORE_URLS` = the `applicationUrl` of the profile, because launch profiles do not apply to a published DLL. The API starts with `ProcessStartInfo.StartDetached = true` and `StandardOutputHandle` and `StandardErrorHandle` set to a file handle on `api.log` (verified: the child keeps running and writing after the script exits).

**Stopping the API:** only when a process with the recorded ID exists and its start time differs from the recorded one by less than one second. Kill the process tree and wait for the exit. `up` and `down` share this.

**`cleanup`:** refuses without a state; prints the output of the job; returns its exit code; does not hold the state lock.

**`status`:** checkout, commit, API process ID with "running" or "not running", log path, database, then one line per parent (number, parent ID, family ID) and per PC (number, device ID or pairing ID, parent number, "paired" or "started").

**`down`:** the steps of the spec in its order, each reported. Compose services to stop: `postgres`, `zitadel`, `zitadel-login`, `identity-proxy`, `mailpit` without `ServicesRunningBefore`, with `docker compose ... stop <services>`, never `down`. When any of `postgres`, `zitadel`, `zitadel-login`, or `identity-proxy` is not running, start them first with the same `up -d --wait --no-recreate identity-proxy` command, because the user removal needs Zitadel and the drop needs PostgreSQL; the same stop rule applies to them afterwards. A missing database is not a failure in any step. Drop with `DROP DATABASE IF EXISTS gameover_test WITH (FORCE)`. A failed step does not hide the next ones: run what is still safe, keep the state, return 1. Do not drop the database when the user removal failed, since it holds the subjects.

**`down` without a state:** drop `gameover_test` if it exists (PostgreSQL not running: say so and return 1), say that Zitadel users of a lost run cannot be found, and return 0. Stop no service and no process.

- [ ] **Step 1:** Record the migration history and row counts of `gameover` (`select count(*)` per table in the schemas `identity`, `families`, `devices`).
- [ ] **Step 2:** Implement `up`, `status`, and `cleanup`.
- [ ] **Step 3:** Check from the worktree: `up` ends with a ready API; `status` shows it; `cleanup` returns 0 and names `families-outbox`; a second `up` shows a new process ID; `git status` is clean apart from your files.
- [ ] **Step 4:** Implement `down` without user removal.
- [ ] **Step 5:** Check: after `down` there is no `gameover_test`, no state folder, nothing on port 5080, and only the services that ran before still run. Repeat with the stack stopped before `up`, and with it running before.
- [ ] **Step 6:** Check the interruption: stop `up` with Ctrl+C during the publish, then `down` succeeds. Repeat with a state whose database does not exist, and with only `zitadel` stopped: `down` succeeds both times. Delete the state folder while `gameover_test` exists: `down` drops the database and prints the note. Edit the recorded process ID to one of another program: `down` leaves that program running.
- [ ] **Step 7:** Compare `gameover` with Step 1: no difference.

### Task 3: `parent`

**Files:**
- Create in `deploy/compose/scripts/dev-test/`: `ZitadelTokens.cs` (service tokens), `ZitadelUsers.cs` (create, delete), `ParentSignIn.cs`, `ApiClient.cs`, `ParentCommand.cs`
- Modify: `DownCommand.cs`, `dev-test.cs`

**Interfaces (produces):**

```csharp
internal static class ParentSignIn
{
    public static Task<ParentTokens> SignIn(string userId, CancellationToken cancellationToken);
    public static Task<ParentTokens> Renew(string refreshToken, CancellationToken cancellationToken);
}
internal sealed record ParentTokens(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);
```

**Service tokens**, copied out with `docker cp` to a temporary file that is deleted in a `finally`:

| Token | Path in `gameover-dev-zitadel-1` | Used for |
|---|---|---|
| `login-client` | `/zitadel/bootstrap/login-client.pat` | Create the user, session, finish the authorization request |
| `bootstrap` | `/zitadel/admin/admin.pat` | Delete users in `down` only; `login-client` gets `403` there |

**Sign-in flow**, verified on 2026-12-23 against Zitadel v4.22.0:

| # | Request | Details |
|---|---|---|
| 1 | `POST /v2/users/human` | `{"username":"<address>","profile":{"givenName":"Tester<n>","familyName":"Manual"},"email":{"email":"<address>","isVerified":true}}`. Address: `dev-test-<8 hex>@example.com`. Save `userId` from the response at once |
| 2 | `GET /oauth/v2/authorize` | No bearer token, do not follow redirects. `client_id`, `redirect_uri=http://localhost:5090/signin-oidc`, `response_type=code`, `scope`, `state`, `code_challenge`, `code_challenge_method=S256`. The answer is `302`; take the query parameter `authRequest` (starts with `V2_`) from `Location` |
| 3 | `POST /v2/sessions` | `{"checks":{"user":{"userId":"<userId>"}}}`. Returns `sessionId` and `sessionToken` |
| 4 | `POST /v2/oidc/auth_requests/<authRequest>` | `{"session":{"sessionId":"...","sessionToken":"..."}}`. Returns `callbackUrl`; take `code` from its query. Nothing listens on port 5090, and nothing calls that address |
| 5 | `POST /oauth/v2/token` | Form: `grant_type=authorization_code`, `code`, `redirect_uri`, `code_verifier`. Client ID and secret with HTTP Basic |

Scope: `openid profile email offline_access urn:zitadel:iam:org:project:id:<Oidc:Audience>:aud`. Renewal: `grant_type=refresh_token`, `refresh_token`, `scope`, HTTP Basic. Store the refresh token of each answer, because Zitadel can replace it.

Step 3 is limited to one request per 10 seconds by the proxy. On `429` print that the script waits, wait for `Retry-After` (10 seconds without the header), and try at most three more times.

Then call the API as the parent: `POST /api/v1/parents`, and unless `--no-family` `POST /api/v1/families` with the name `Test family <n>` and time zone `Europe/Madrid`. Bodies and statuses: `bruno/Parents/create-parent.yml` and `bruno/Families/create-family.yml`. Save after every step.

- [ ] **Step 1:** Implement the command.
- [ ] **Step 2:** Check: `parent` twice in a row succeeds, prints two different family IDs, and shows the waiting message at most three times each; `parent --no-family` prints no family ID; `families.families` has two rows.
- [ ] **Step 3:** Fill in the user removal of `down`: every `Parents[].UserId` through `DELETE /v2/users/<id>` with the `bootstrap` token; `404` counts as deleted.
- [ ] **Step 4:** Check: after `down`, `POST /v2/users` with a search for the user name prefix `dev-test-` finds nobody. Repeat after stopping `parent` with Ctrl+C while it waits on the limit.

### Task 4: `fake-device`

**Files:**
- Create in `deploy/compose/scripts/dev-test/`: `DeviceTokens.cs`, `FakeDeviceCommand.cs`
- Modify: `DownCommand.cs`, `dev-test.cs`

**Interfaces:**
- Consumes: `ApiClient`, `StateStore`, `TestDevice`.
- Produces: `DeviceTokens.Request(TestDevice device, CancellationToken)` returning access token and expiry.

**Flow:**

1. RSA key of 2048 bits. Save the private key and the pairing ID together, right after the start request.
2. `POST /api/v1/devices/pairing-requests` without a token: `publicKey` (PEM SubjectPublicKeyInfo), `osVersion` `Windows 11`, `clientVersion` `1.2.3`. Returns `pairingId`, `userCode`, `expiresAt`, `interval`.
3. `POST /api/v1/devices/pairings` as the parent: `familyId`, `userCode`, `name` `Test PC <n>`. Never repeat a failed confirmation: each failure uses one of three attempts.
4. `GET /api/v1/devices/pairing-requests/<pairingId>` returns `identity` with `deviceId`, `subject`, `keyId`, `tokenEndpoint`, `assertionAudience`, `scopes`. When it is still pending, poll at the returned interval for up to 30 seconds.
5. Token: assertion as in `docs/operations/test-scenarios/e2e/server/device-identities.md`, lifetime 5 minutes, with a random `jti`. `POST` to `tokenEndpoint` with `grant_type=urn:ietf:params:oauth:grant-type:jwt-bearer`, `assertion`, and `scope` joined by spaces. There is no refresh token: renewal is a new assertion. Refuse a token endpoint that is not on `http://localhost:8080`.

Modes: without an option all steps; `--start-only` steps 1 and 2, then print number, pairing ID, code, and expiry; `--finish <n>` steps 4 (one request, no polling) and 5, with a clear message for pending, expired, and unknown pairings. `--start-only` together with `--parent` or `--finish` is wrong usage. A parent without a family is refused with a hint to run `parent`. On `429` print `Retry-After` and return 1.

- [ ] **Step 1:** Implement the three modes.
- [ ] **Step 2:** Check: `fake-device` prints a device ID; `devices.devices` has the row with the family of the last parent; `fake-device --parent 1` lands in the first family; `--finish` right after `--start-only` says that the pairing is not confirmed yet.
- [ ] **Step 3:** Extend `down`: before the drop, read `select subject from identity.device_identities` and delete those users as well. A missing database or table (an interrupted `up`, or a `down` that failed after the drop) counts as no rows.
- [ ] **Step 4:** Check: after `down` no user of the read subjects exists in Zitadel (`GET /v2/users/<id>` returns `404`).

### Task 5: `bru` and the Bruno collection

**Files:**
- Create in `deploy/compose/scripts/dev-test/`: `BruCommand.cs`, `BrunoEnvironment.cs`
- Modify: `dev-test.cs`, `bruno/Devices/report-accounts.yml`, `bruno/environments/{local,docker,dev,prod}.yml`

**Requirements:**
- `report-accounts.yml`: replace the array with `"accounts": {{accounts}}`, and say in `docs` that the variable is a JSON array. Add to every environment, with today's value:

```yaml
  - name: accounts
    value: '[{ "sid": "S-1-5-21-1004336348-1177238915-682003330-1001", "displayName": "Masha", "isAdmin": false }]'
    description: JSON array of Windows accounts that Report Windows accounts sends.
```

- Renew the tokens of the chosen parent and PC inside `StateStore.Update` when less than two minutes are left. Read the state again inside the lock, so a second call sees the renewed token. When Zitadel refuses the refresh token, sign the parent in again by user ID.
- Environment file: the text of `<collection>/environments/local.yml` plus appended entries for `baseUrl`, `parentAccessToken`, `deviceAccessToken`, `familyId`, `deviceId`, then the `--var` values. The last entry of a name wins (verified). Do not combine `--env` with `--env-file`: the CLI then runs nothing. Write every value as a single-quoted YAML scalar with `'` doubled, and refuse a value with a line break.
- The file has a random name in the state folder, so parallel calls do not share it, and is deleted in a `finally`, also after Ctrl+C.
- Run `npx.cmd` on Windows and `npx` elsewhere: `--yes @usebruno/cli@4.4.0 run <request> --env-file <file>` in the collection folder. Output goes to the console unchanged; the exit code is Bruno's. Before starting, check that the request file exists inside the collection folder.
- Default collection is `<Root>/bruno`; `--collection <folder>` replaces it.
- `--parent` defaults to the last parent, `--device` to the last PC that has a token, so a PC from `--start-only` is never the default.
- Without a parent or PC the variables stay empty, so anonymous requests work. An explicit `--device <n>` for a PC without a token is an error.

- [ ] **Step 1:** Change the collection and check it without the script: `npx.cmd @usebruno/cli@4.4.0 run Devices/report-accounts.yml --env local` against the running API returns `401`. This proves only that the file still parses; the row with three accounts in Step 3 proves the body. Run that row a second time without `--var`: the default list returns `204` too.
- [ ] **Step 2:** Implement the command.
- [ ] **Step 3:** Check each line:

| Call | Expected |
|---|---|
| `bru Health/ready.yml` | `200` |
| `bru Parents/get-current-parent.yml` | `200` with the last parent ID |
| `bru Devices/get-current-device.yml` | `200` with the last device ID |
| `bru Families/get-family.yml --parent 2 --var familyId=<family of parent 1>` | `404`; with `--parent 1` it is `200` |
| `bru Parents/get-current-parent.yml --var parentAccessToken=x` | `401` |
| `bru Devices/report-accounts.yml --var 'accounts=[<three accounts, one named O''Neil: {{x}}>]'` | `204`, and three rows with the exact names in `devices.device_accounts` |
| `fake-device --start-only`, then `bru Devices/confirm-pairing.yml --var pairingUserCode=<wrong code>` | `400`; the right code gives `201`; then `--finish <n>` succeeds |
| Expiry of parent and PC in `state.json` set to the past, two `bru` calls at the same time | Both `200` |

If Bruno itself replaces `{{x}}` in the name, use a name without braces and note it in `docs/operations/api-requests.md`.

- [ ] **Step 4:** Check that no environment file is left in the state folder after success, failure, and Ctrl+C.

### Task 6: Skill `manual-test`

**Files:**
- Create: `.agents/skills/manual-test/SKILL.md`, `.agents/skills/manual-test/references/failure-recipes.md`
- Modify: `.agents/README.md`, `AGENTS.md`

**Requirements for `SKILL.md`:** the six sections of the spec. Frontmatter: `name: manual-test`, a `description` that starts with "Use when testing a server feature, story, or pull request of this repository by hand, calling its API with real tokens, or checking results in the database", and no `disable-model-invocation`. At most about 120 lines. "Where to look" links at least:

| Task | Document |
|---|---|
| Stack does not start, `.env` or User Secrets are missing | `docs/operations/local-development.md`, "Identity provider" |
| Emails | `docs/operations/local-development.md`, "Read emails in Mailpit" |
| Bruno collection | `docs/operations/api-requests.md` |
| Known scenarios with expected results | `docs/operations/test-scenarios/e2e/server/`, one file per area |
| Windows service and sessions | `docs/operations/local-development.md`, "Windows test VM", and `docs/operations/test-scenarios/windows-sessions.md` |
| Web panel | `docs/operations/test-scenarios/e2e/web/README.md` |
| Identity provider e2e tests | `docs/operations/local-development.md`, "Run the identity provider e2e tests" |
| Writing a plan first | `.agents/skills/manual-test-plan/SKILL.md` (the owner starts it) |

"Rules" also names the limits that look like defects: device reports 6 per minute per PC, pairing starts 20 per 10 minutes per network, parent sign-in one per 10 seconds, and three attempts per pairing code. It states that Windows PowerShell 5.1 strips the quotes from JSON in `--var`, so JSON values need `pwsh` 7.3 or later, or Bash.

**Content for `failure-recipes.md`.** All SQL runs with `docker exec -i gameover-dev-postgres-1 psql -U postgres -d gameover_test -v ON_ERROR_STOP=1`. Every helper lives in the schema `manual_test`; `drop schema manual_test cascade;` removes the helpers and the triggers that use them.

Audit trigger:

```sql
create schema if not exists manual_test;
create table manual_test.audit (
    id bigint generated always as identity,
    at timestamptz not null default clock_timestamp(),
    tx xid8 not null default pg_current_xact_id(),
    source text not null,
    operation text not null,
    data jsonb not null
);
create function manual_test.record_change() returns trigger language plpgsql as $$
begin
    insert into manual_test.audit (source, operation, data)
    values (tg_table_name, tg_op, case when tg_op = 'DELETE' then to_jsonb(old) else to_jsonb(new) end);
    return null;
end $$;
create trigger manual_test_audit after insert or update or delete on families.outbox_messages
    for each row execute function manual_test.record_change();
create trigger manual_test_audit after insert or update or delete on families.child_profiles
    for each row execute function manual_test.record_change();

select id, at, tx, source, operation from manual_test.audit order by id;
```

Equal `tx` values prove that two changes were committed together. A rolled-back change leaves no audit row.

Refuse trigger:

```sql
create schema if not exists manual_test;
create function manual_test.refuse() returns trigger language plpgsql as $$
begin
    raise exception 'manual test: % on % refused', tg_op, tg_table_name;
end $$;
create trigger manual_test_refuse before delete on families.outbox_messages
    for each row execute function manual_test.refuse();

drop trigger manual_test_refuse on families.outbox_messages;
```

Held advisory lock, in a background shell. The key must equal the one the code builds; look it up in the module (`DeviceAccountsLockKey` for this example, device ID in lowercase):

```
psql ... -c "select pg_advisory_lock(hashtextextended('device-accounts:<device ID>', 0))" -c "select pg_sleep(20)"
```

The lock ends with the session. Under 30 seconds the handler waits and succeeds; above that the default command timeout of Npgsql ends it, which is a failure caused by the test unless real use can hold the lock that long.

Aged rows:

```sql
update families.outbox_messages set occurred_at = now() - interval '6 minutes';
```

Then `dev-test.cs -- cleanup`; the job `families-outbox` takes rows that are at least 5 minutes old.

The remaining recipes are steps:
- **Killed API:** the handler takes the lock only when the removed child has a mapped Windows account. Prepare with `parent`, `fake-device`, then through `bru` report accounts, add a child, list the device accounts, and map one to the child. Then hold the lock, remove the child, stop the process ID from `status`, check that the outbox row is still there, release the lock, `up`, age the row, `cleanup`, check that the row is gone and the handler's effect is there.
- **Aborted request:** copy `bruno/` to `.scratch/`, set `settings.timeout: 2000` in the request, hold the lock, and run `bru <request> --collection <copy>`. The same preparation as above applies. Copy without `.env`, which holds the client secret, and delete the copy afterwards.
- **Two parallel `cleanup` runs:** run `status` once first so the script is built, then start two `cleanup` commands in the background and compare exit codes and rows.
- **Migration over existing data:** in one clean checkout `git switch --detach origin/main`, `up`, add data, `git switch -`, `up`. The older commit must contain `dev-test.cs`.

`AGENTS.md`, under Commands: `Testing a server feature by hand: use the skill [manual-test](.agents/skills/manual-test/SKILL.md).` `.agents/README.md`: one row next to `manual-test-plan`.

- [ ] **Step 1:** Write both files and the two index entries.
- [ ] **Step 2:** Run every recipe once against `gameover_test` exactly as written, and correct the text where it does not work. `main` has no `dev-test.cs` until this story is merged, so check the migration recipe without switching: `up`, add data, add a throwaway migration to a module, `up` again, check that the data and the new migration are there, then `down` and delete the migration.
- [ ] **Step 3:** Check that every linked path and heading exists.

### Task 7: Documentation

**Files:**
- Modify: `docs/operations/local-development.md`, `docs/operations/api-requests.md`, `docs/backlog/epics/E01-platform.md`

**Requirements:**
- `local-development.md`: section "Test environment" after "Run the API": purpose, the command table, where the state lives, one environment per machine, and the security note that the `login-client` token can sign in as any user of this local Zitadel, so it must never exist outside a development machine.
- `api-requests.md`: at "Bruno CLI" and at the end of "Parent sign-in" (today it says the CLI cannot run the flow) one sentence each that points to `dev-test.cs -- bru`.
- Story: status as `.agents/workflow.md`, Definition of done, requires, and notes on what the implementation settled and what it could not verify, following `.agents/workflow.md`.

- [ ] **Step 1:** Write the changes.
- [ ] **Step 2:** Search the changed files for em-dashes, hard-wrapped paragraphs, and links to `docs/superpowers`: none.

### Task 8: Acceptance run

- [ ] **Step 1:** Run every row of "Acceptance checks" in the spec in one session from the worktree, starting with `down`. Record the outcome per row in the story notes.
- [ ] **Step 2:** "No secrets printed": save the console output of the whole run to a file in `.scratch/`, then search it for `eyJ`, `PRIVATE KEY`, and the values of `Oidc:ClientSecret` and both service tokens. Print only the number of matches. It must be 0. Delete the file.
- [ ] **Step 3:** "The skill is enough": a fresh agent session on a mid-tier model gets only "Test device pairing by hand, including a wrong code and a code confirmed by another family." It must find the skill, run the scenarios, and clean up without questions about the setup. Fix the skill where it hesitated and repeat.
- [ ] **Step 4:** From `src/`: `dotnet csharpier check --config-path .csharpierrc ../deploy/compose/scripts`, `dotnet test --solution server.slnf`, and the inspection gate `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. All pass.
- [ ] **Step 5:** `git status` shows only the files of this plan, and `down` left nothing behind.

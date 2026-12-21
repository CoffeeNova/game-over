# Confirm pairing: design

Story: E04-F01-S02
Communication: branch `comm/e04-f01-s02`, file `communication.md`, script `.agents/scripts/story-comm.sh`

Backlog: [E04-F01-S02](../../backlog/epics/E04-devices.md#e04-f01-s02-confirm-pairing-endpoint). Architecture: [overview](../../architecture/overview.md) section 8.1, [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md), [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md), [ADR-0013](../../architecture/decisions/0013-expected-errors-as-unions.md), [ADR-0022](../../architecture/decisions/0022-scheduled-jobs-as-container-jobs.md), [security-and-privacy](../../architecture/security-and-privacy.md) sections 4, 5, 7. Builds on E04-F01-S01 (device registry, pairing requests) and E02-F05-S03 (device identities).

## Intent

A parent (Owner or Admin of a family) types the code shown on an unpaired PC into the web panel, sees what the PC reported, names the device, and confirms. The API then creates the PC's machine identity (Identity module, at the provider) and the `Device` row (Devices module); the PC's next poll returns `paired`. The two writes are not atomic, so the flow is a small protocol with a claim, idempotent retries by the same parent, a bounded number of attempts and time, and compensation that never leaves a device without an identity, and never leaves an identity usable without a device.

## Goals

- `POST /api/v1/devices/pairings/preview`: what the PC reported at start (OS, client version, start time), before confirming.
- `POST /api/v1/devices/pairings`: confirm a code for a family with a device name; returns the new device.
- One identical error for every code that is not usable by this caller: unknown, malformed, expired, used, claimed by another parent or for another family, abandoned, `xmin` conflict.
- Failed attempt limits per parent, per client network, and globally.
- Call order, retries, and compensation between Devices and Identity; the two open points from the S01 notes resolved.
- Cleanup job extended to compensate abandoned claims.

## Non-goals

- The panel screens (E09-F06-S01). This story writes requirements for them into that story's notes.
- Pairing on the PC (E04-F01-S03), unpairing (E04-F04), device list and rename (E04-F03).
- An audit log entry (the Security module and its audit log do not exist yet).
- A device status column (designed in E04-F04).

## Anti-goals

- A `Device` row without an active identity at any moment.
- A response, status code, or timing difference that tells a caller whether a code it does not own exists.
- A provider call caused by an anonymous request (the poll stays read-only).
- An identity at the provider left active for good after a failed or abandoned confirmation.
- Logging the user code, the device name, the public key, OS or client version.

## Constraints (from the code and earlier stories)

- `PairingRequest` (S01) has `DeviceId`, `ConfirmedAt`, `xmin` row version, a unique filtered index on `device_id`; `Confirm(deviceId, now)` claims a pending pairing once and returns `PairingUnavailableError` otherwise. `StateAt` returns `Pending`, `Expired`, `Confirmed`.
- The S01 poll maps `Confirmed` to `IDeviceIdentities.Find(deviceId)`: active identity gives `paired`, none gives `expired`.
- `Device.Create(familyId, name, platform, osVersion, clientVersion)` validates the name (1 to 60 characters, no control or bidirectional formatting characters) and client texts; the ID comes from `Entity` (`Guid.CreateVersion7()`, `protected init`).
- `ClientVersions` limits OS version (1 to 100) and client version (1 to 50) to `^[0-9A-Za-z .()_+-]+$` at start, so the preview cannot carry control, bidi, or look-alike characters (owner point 6 is met by S01; this story adds a test that the preview returns only such stored values).
- `IDeviceIdentities` (Identity `Contracts`): `Create` is idempotent per device ID and serialized by an advisory lock, `Find` returns active identities only, `Deactivate` is idempotent and also deactivates a machine user left by a create that failed before its row was stored. Each call commits on its own. `Create` returns `ConflictError` for an existing deactivated identity or a different family or key.
- Provider failures surface today as exceptions (`ExternalApiException` in `GameOver.BuildingBlocks.Infrastructure/Http`, plus timeouts), not as expected errors.
- Families has only the roles Owner and Admin, so "Owner or Admin of the family" means "member of the family". The caller's families come from `ICallerContext.FamilyIds`, read from current membership on every request.
- No API route assumes one family per parent; the family must be named in the request.
- `ExpiredPairingsCleanupJob` deletes unconfirmed pairings 1 hour after expiry and confirmed ones 24 hours after `ConfirmedAt`, with no advisory lock.

## Approaches

Owner decision of 2026-12-21: **A**.

- **A. Claim in the pairing, then identity, then device (chosen).** The pairing row holds the confirmation state. Order: commit the claim, create the identity, then create the `Device` and complete the pairing in one commit. A `Device` row exists only after its identity, so the registry, the device token check, and `/devices/me` stay unchanged. Cost: new fields and states on the pairing.
- B. Device first with status `Provisioning`, identity second, then `Active`. Rejected: a device row without identity exists, and every reader (token check, `/devices/me`, future lists) must skip `Provisioning`; one missed check is a hole. A device status belongs to E04-F04.
- C. Claim only, `202`, and a background job finishes. Rejected: no hosted services in the API (ADR-0022), and the hourly cleanup job would make the parent wait up to an hour.

## Owner decisions of 2026-12-21

1. A failed confirmation can be retried with the same code while the PC keeps showing it; when the attempts are used up, the PC gets `expired` and shows a new code.
2. Attempts are bounded both by count (3 completion attempts) and by time (10 minutes after the claim, not the rest of the code's lifetime).
3. Only the parent who claimed the code can retry; another parent, also of the same family, gets the identical code error.
4. Preview is a separate step before confirming (RFC 8628 section 5.4: the parent must notice a foreign PC before it joins the family). Failed previews and failed confirmations count against the same limits.
5. Failed attempt limits: 10 per 10 minutes per parent (backlog), 30 per 10 minutes per client network, 1000 per 10 minutes globally with a Warning log. Beta values: recorded in security-and-privacy and in E14-F03 to be reviewed before public launch, together with the S01 start, poll, and `MaxPending` values.
6. The identical code error is `400` validation problem with an error on the field `userCode`.
7. Additions from the owner, all binding:
   1. The 10-minute window after the claim is checked against time on every retry, never against a state set by the cleanup job, so a confirmation cannot be completed late before the job runs.
   2. An abandoned pairing first stores the state `abandoned`, then calls `Deactivate`. The cleanup job repeats `Deactivate` for abandoned rows until it succeeds and deletes the row only after that. Deleting unconfirmed rows one hour after expiry never touches claimed rows whose identity is not released. Test: `Deactivate` fails, the row stays, the next job run deactivates the identity.
   3. The attempt counter is increased in its own commit with the `xmin` token, so an attempt whose transaction rolled back still counts. The panel never retries a confirmation automatically (E09-F06-S01 note), or a short provider outage would use up all 3 attempts.
   4. A repeat after success returns the device only if the parent is still a member of the family and the device is not unpaired. A device that is no longer active gives the identical code error. A parent removed from the family gets `404` from the family check, which runs before any code is read, like every other family endpoint (owner decision of 2026-12-21, after the builder check). Test with a parent removed from the family.
   5. Every unusable code (unknown, malformed, expired, used, claimed by another parent or family, abandoned, `xmin` conflict) goes through one branch without any provider call before the decision that the code belongs to this caller (no timing oracle).
   6. OS and client version shown in the preview are restricted at start (met by S01, see Constraints).
   7. The residual risk "identity without device until the cleanup job runs" goes into security-and-privacy with the measures of points 7.1 and 7.2; the registry check refuses tokens of such an identity.

## Design

### States of a pairing (domain, `GameOver.Devices.Domain.Pairing`)

New fields on `PairingRequest` (all nullable or defaulted, expand-only migration):

| Field | Type | Set by |
|---|---|---|
| `FamilyId` | `Guid?` | claim |
| `DeviceName` | `string?` (max 60, `Device.NameMaxLength`) | claim, already validated by the `Device` name rules |
| `ClaimedBy` | `Guid?` (our parent ID) | claim |
| `CompletionAttempts` | `int`, default 0 | each completion attempt |
| `CompletedAt` | `DateTimeOffset?` | completion |
| `AbandonedAt` | `DateTimeOffset?` | abandonment |
| `IdentityReleasedAt` | `DateTimeOffset?` | cleanup job after a successful `Deactivate` |

`DeviceId` and `ConfirmedAt` keep their columns; `ConfirmedAt` is the claim time. Constants: `CompletionWindow = 10 minutes`, `MaxCompletionAttempts = 3`.

`StateAt(now)`:

| State | Condition |
|---|---|
| `Pending` | not claimed, `now < ExpiresAt` |
| `Expired` | not claimed, `now >= ExpiresAt` |
| `Claimed` | claimed, not completed, not abandoned, `now < ConfirmedAt + CompletionWindow`, `CompletionAttempts < MaxCompletionAttempts` |
| `ClaimLapsed` | claimed, not completed, not abandoned, window passed or attempts used up (computed, not stored; owner point 7.1) |
| `Completed` | `CompletedAt` set |
| `Abandoned` | `AbandonedAt` set |

Domain methods (names are the builder's call):

- `Claim(deviceId, familyId, deviceName, parentId, now)`: only from `Pending`; replaces or extends S01's `Confirm`. Otherwise `PairingUnavailableError`.
- A pure decision `ForConfirmation(parentId, familyId, now)` returning one of: claimable (pending), resumable (claimed by this parent for this family), completed by this parent for this family, lapsed by this parent for this family (abandon, then answer the code error), unavailable (everything else). It reads no provider and no other module (owner point 7.5).
- `RecordAttempt(now)`: only from `Claimed`; increments `CompletionAttempts`.
- `Complete(now)`: only from `Claimed`.
- `Abandon(now)`: from `Claimed` or `ClaimLapsed`.
- `ReleaseIdentity(now)`: only from `Abandoned`.

`Device.Create` gains the device ID as a parameter (an overload or a changed signature; builder's call), so the device gets the ID chosen at the claim and already given to Identity.

### Confirm flow (`Pairing/ConfirmPairing/`)

`ConfirmPairingCommand(FamilyId, UserCode, DeviceName)`, `union ConfirmPairingResult(DeviceModel, PairingCodeError, PairingCompletionFailedError, ValidationError, NotFoundError)`. `PairingCodeError` is the one identical error; `PairingCompletionFailedError(int RemainingAttempts)` reports a provider or storage failure that may be retried.

Steps:

1. **Family.** The family must be in `ICallerContext.FamilyIds`; otherwise `NotFoundError` (`404`). Runs before the code is read, so a foreign family never learns anything about codes. Use the one existing implementation of the membership check if one exists (search first, workflow step 5); otherwise add it once.
2. **Attempt limits** run before the handler (see Rate limits); a refused request reads no code.
3. **Name.** Validate with the `Device` name rules; `ValidationError` on `name` (`400`), not counted as a failed attempt.
4. **Code.** Parse with `UserCode.Parse`; a malformed code is `PairingCodeError`. Load the pairing by code.
5. **Decide** with the domain decision. Unavailable or not found: `PairingCodeError`. Lapsed claim of this parent: store `Abandon`, commit, call `IDeviceIdentities.Deactivate` (best effort: on failure log it, the job repeats it), then `PairingCodeError`.
6. **Claim** a pending pairing: new device ID (`Guid.CreateVersion7()`), `Claim(...)`, commit. An `xmin` conflict or the `device_id` unique violation gives `PairingCodeError`.
7. **Completed** by this parent for this family: return the device if the `Device` row is readable through the family-filtered repository and `IDeviceIdentities.Find` returns an active identity (owner point 7.4; "not unpaired" means exactly this until E04-F04 adds a status). Otherwise `PairingCodeError`. No new provider write. Membership needs no second check here: step 1 already refused non-members with `404`.
8. **Attempt** (new claim or resume): `RecordAttempt(now)` and commit in its own unit of work with `xmin` (owner point 7.3). A conflict gives `PairingCodeError` (two concurrent retries of one parent; the panel prevents double submits).
9. **Identity.** `IDeviceIdentities.Create(deviceId, familyId, publicKey)` with the normalized key stored at start.
10. **Device and completion.** `Device.Create(deviceId, familyId, deviceName, Windows, osVersion, clientVersion)` from the stored claim and start values, add it, `Complete(now)`, one commit. An `xmin` conflict here (the job abandoned the claim in between) rolls the device back; answer `PairingCompletionFailedError` with the remaining attempts.
11. **Failure in 9 or 10.** A provider failure or a `ConflictError` from `Create` gives `PairingCompletionFailedError(remaining)`. When no attempts remain: store `Abandon`, commit, call `Deactivate` best effort, then answer `PairingCompletionFailedError(0)`.

Retries use the stored family, name, and device ID; the name in a retry request is ignored (a retry with another family is `PairingCodeError` by the decision).

Provider failures as expected errors: Identity maps provider exceptions of `Create` (and `Deactivate`, `Find` as needed) to a new expected error in its contract, for example `IdentityProviderUnavailableError` added to the result unions, caught narrowly by exception type inside Identity (never `catch (Exception)`; csharp-style). Devices maps it to the attempt failure. Exceptions not mapped (for example a database outage) propagate to the global handler (`500`); the attempt was already counted in step 8, so the count stays correct, and the lapsed claim is abandoned by the next attempt or the job.

### Preview flow (`Pairing/PreviewPairing/`)

`PreviewPairingQuery(FamilyId, UserCode)`, `union PreviewPairingResult(PairingPreviewModel, PairingCodeError, NotFoundError)`. Same steps 1, 2, 4, 5 as confirm, read-only: succeeds for a pending pairing or a claim of this parent for this family within its window; everything else is `PairingCodeError`. Returns `OsVersion`, `ClientVersion`, `StartedAt`. No write, no provider call.

### Poll change (`GetPairingStatus`)

| State | Poll answer |
|---|---|
| `Pending` | `pending`, `expiresAt` = code expiry |
| `Claimed` | `pending`, `expiresAt` = `ConfirmedAt + CompletionWindow` (the PC must not renew the code while a parent completes it; resolves S01 open point 1) |
| `Completed` | `paired` if `IDeviceIdentities.Find` is active, otherwise `expired` (as in S01) |
| `Expired`, `ClaimLapsed`, `Abandoned` | `expired` |

The poll stays read-only (no abandonment, no provider writes).

### Cleanup job (`devices-pairings`)

Per run, each step in batches, each row in its own unit of work. Steps 1 and 2 call Identity, so they live in a Devices `Application` service that the job (in `Infrastructure`) calls first: ADR-0014 lets only `Application` use another module's `Contracts`.

1. **Abandon lapsed claims:** rows in `ClaimLapsed` (window passed, or attempts used up and the last attempt older than the window) get `Abandon(now)`, saved with `xmin`; a conflict means a request completed or abandoned it, skip.
2. **Release identities:** rows `Abandoned`, `IdentityReleasedAt` null, and `AbandonedAt + CompletionWindow <= now`, call `IDeviceIdentities.Deactivate(deviceId)`. `DeviceIdentityDeactivated` or `NotFoundError` sets `ReleaseIdentity(now)`. A failure is logged with the pairing and device IDs, the row stays, the job continues with the next row (owner point 7.2). The delay of one window after abandonment lets a provider create that outlived our request timeout finish before the job deactivates it, so a late machine user is caught (resolves S01 open point 2). The request-side `Deactivate` is only a first try; only the job sets `IdentityReleasedAt`.
3. **Delete:**
   - unclaimed rows 1 hour after `ExpiresAt` (as today, now explicitly excluding claimed rows);
   - completed rows 24 hours after `CompletedAt` (replaces "24 hours after `ConfirmedAt`");
   - abandoned rows 1 hour after `IdentityReleasedAt`;
   - claimed rows that are not abandoned and abandoned rows without `IdentityReleasedAt` are never deleted.

Concurrency with requests relies on `xmin` (both write the pairing row, the loser rolls back). Whether a `pg_try_advisory_xact_lock` per pairing is also needed (backend rule for jobs that touch rows a request may lock) is the builder's call: the request takes no advisory lock on the pairing, only Identity's per-device lock inside `Create` and `Deactivate`, which serializes those two already. The class comment that says no lock is needed is updated.

The job runs the Identity provider client, so the `cleanup` command needs the provider settings; commands already validate all start-validated options.

### API (`GameOver.Devices.Api`)

| Endpoint | Auth | Responses |
|---|---|---|
| `POST /api/v1/devices/pairings/preview` | `VerifiedParent`, attempt limits | `200` `PairingPreviewResponse` (`osVersion`, `clientVersion`, `startedAt`), `400` (`userCode`), `401`, `403`, `404`, `429` |
| `POST /api/v1/devices/pairings` | `VerifiedParent`, attempt limits | `201` `DeviceResponse` (the existing shape of `GET /devices/me`), `400` (`userCode` or `name`), `401`, `403`, `404`, `429`, `503` problem with extension `remainingAttempts` |

- Request records in `GameOver.Shared.Contracts.Devices`: `PairingPreviewRequest(familyId, userCode)`, `ConfirmPairingRequest(familyId, userCode, name)`, DataAnnotations at the edge (required, lengths; the domain checks again). The user code is in the body, never in the URL.
- `PairingCodeError` maps to `TypedResults.ValidationProblem` with one error on `userCode`, text: "The code is invalid, expired, or already used." Identical for every cause, including the `xmin` conflict.
- `PairingCompletionFailedError` maps to `503` problem with `remainingAttempts`; no `Retry-After` (the parent retries by hand).
- A repeat after success answers `201` with the same body.
- `Location` header: none (no `GET /devices/{id}` until E04-F03).
- `VerifiedParent` is re-exported as a constant in `GameOver.Devices.Application` (backend rule on policies of other modules), next to `DeviceAccessPolicies.DeviceToken`.
- OpenAPI document regenerated; `bruno/Devices/` gets preview and confirm.

### Rate limits (failed attempts only)

| Partition | Limit |
|---|---|
| parent ID (`ICallerContext`) | 10 failed per 10 minutes |
| client network (`ClientNetwork.Of`) | 30 failed per 10 minutes |
| global | 1000 failed per 10 minutes, Warning log when reached (no values besides the limit) |

- A failed attempt is a result of `PairingCodeError` from preview or confirm. Name errors, family `404`, `503`, and successes do not count.
- Before the handler: if any of the three has no permits left, `429` with `Retry-After`, and the code is not read. After the handler: a `PairingCodeError` takes one permit from each. Implemented as an endpoint filter with three in-memory partitioned fixed window limiters, `QueueLimit = 0`, registered in the Devices Api bootstrap (like the per-pairing poll filter). Concurrent requests may pass the check together and overshoot by a few; accepted.
- Runs after authentication, authorization, and family scope, like the other limits.
- Per instance, in memory (security section 5).

### Logging

- Information: claim (pairing, device, family, parent IDs), completion (pairing, device IDs), attempt failure (pairing, device IDs, remaining attempts; the exception through the logger), abandonment, identity released by the job.
- Warning: global attempt limit reached; job `Deactivate` failure.
- Never: user code, device name, public key, OS or client version.

### Data

- Migration `AddPairingConfirmation` on `devices.pairings`: the columns above (nullable, `completion_attempts` default 0), an index that serves the job's queries (for example on `confirmed_at` filtered to unfinished claims; builder's call).
- `devices.pairings` now stores the device name typed by a parent (may contain a child's name) until the row is deleted (at most 24 hours after completion or 1 hour after release): security section 7 is updated.
- Expand only: the running S01 API ignores the new columns.

## Acceptance criteria and tests

Levels follow `.agents/rules/tests.md`. Unit tests in `GameOver.Devices.UnitTests` (and `GameOver.Identity.UnitTests` for the Identity error mapping), integration tests in `GameOver.Host.IntegrationTests/Devices/`.

| # | Criterion | Tests | Level |
|---|---|---|---|
| 1 | State machine and decision | `StateAt` for every state incl. `ClaimLapsed` by time and by attempts; decision for each caller and state (own claim, other parent, other family, completed, lapsed, abandoned); `Claim`, `RecordAttempt`, `Complete`, `Abandon`, `ReleaseIdentity` refuse wrong states | unit |
| 2 | Confirm success | handler: claim, attempt, identity create, device with the claimed ID, complete; HTTP: `201` with the device, then `GET /devices/me` with the device's token works and the poll returns `paired` | unit + integration |
| 3 | Same parent retries after a provider failure | handler with a failing `IDeviceIdentities` substitute: `PairingCompletionFailedError(2)`, then success with the same device ID; integration: failing fake adapter gives `503` with `remainingAttempts`, retry gives `201` | unit + integration |
| 4 | Attempts exhausted | third failure abandons and calls `Deactivate`, answers `remainingAttempts: 0`; next confirm gives the code error; poll gives `expired` | unit + integration (poll) |
| 5 | Window checked by time | a retry after `ConfirmedAt + 10 min` with no job run gives the code error, abandons, deactivates | unit |
| 6 | Attempt counted despite rollback | the device commit fails after the attempt commit; the stored `completion_attempts` is incremented | integration (real transaction) |
| 7 | Identical code error | every cause (unknown, malformed, expired, used, other parent, other family, abandoned) gives `PairingCodeError` in the handler; HTTP maps it once to `400` on `userCode`; `xmin` conflict of two concurrent claims: one wins, the other gets `400` with the same body | unit + integration |
| 8 | No provider call before the decision | for each unusable code, `IDeviceIdentities` receives no call | unit |
| 9 | Preview | pending gives OS, client version, start time; unusable codes give the code error; preview writes nothing; values are those stored at start (allowlist from S01) | unit + integration (one success, one `400`) |
| 10 | Authorization | unverified parent `403`, no token `401`, device token refused, for both endpoints; endpoint authorization test passes | integration |
| 11 | Cross-family | `CrossFamily`: a parent of another family naming this family gets `404` for both endpoints; a member of family A naming family B is refused before the code is read | integration |
| 12 | Repeat after success | same parent gets `201` with the same device; parent removed from the family gets `404`; device whose identity was deactivated gives the code error | unit + integration (removed parent) |
| 13 | Attempt limits | 11th failed attempt of one parent `429` with `Retry-After`, another parent still served; network limit at 31; global limit at 1001 with a Warning (test host may lower limits only if the limits are injectable; otherwise unit-test the filter); successes and name errors do not count; a refused request does not read the code | integration (parent, network) + unit (global, counting rules) |
| 14 | Poll during a claim | claimed: `pending` with `expiresAt` of the window; lapsed: `expired` | unit + integration (claimed) |
| 15 | Cleanup | lapsed claims abandoned; `Deactivate` fails: row stays, next run releases and later deletes (owner point 7.2); claimed rows never deleted by the unconfirmed rule; completed rows deleted 24 h after completion; no release before one window after abandonment | integration |
| 16 | No personal data in logs | `LogCapture`: claim, completion, failure, abandonment, job logs contain no code, name, key, OS or client version | integration |
| 17 | Identity maps provider failures | provider exception during `Create` gives the new expected error, not an exception; the lock is released | unit (Identity) |
| 18 | Migration | existing migration tests cover the new migration | integration |

The host integration tests need a failing mode in the fake machine identity provider (fail N times, or fail at a chosen step); extend `FakeMachineIdentityProvider` or the existing `ConfirmedPairings` helper rather than adding a parallel one, and list new helpers in `.agents/rules/tests.md`.

## Documentation

- Backlog: S02 status and notes (decisions above); E14-F03 note to review the beta limits (confirmation 10/30/1000, start, poll, `MaxPending`); E04-F01-S03 note: `pending` may outlive the shown code's `expiresAt` while a parent completes the confirmation, renew only on `expired`; E04-F04 note: "not unpaired" in the repeat-after-success check becomes the device status; E09-F06-S01 notes: preview as its own step, never retry a confirmation automatically, show `remainingAttempts`, mark start time as the only reliable preview value, apply the device name rules.
- `security-and-privacy.md` section 4: confirmation flow, limits as beta values, identical error, residual risks below; section 7: `devices.pairings` stores the device name until deletion.
- `overview.md` section 8.1 step 3: preview before naming.
- E2E: `docs/operations/test-scenarios/e2e/server/device-pairing.md` gets preview, confirm, retry, and limit scenarios; runnability notes in `device-identities.md` and `devices.md` updated.
- OpenAPI, Bruno.
- No ADR: the cross-module order and compensation is designed in the story as `backend.md` requires; no architecture decision changes. No new dependency, no new kind of child data (the device name was already stored in `devices.devices`), no hosting cost.

## Residual risks

- An identity without a device exists between a failed or abandoned confirmation and the job's release, up to the window plus the hourly job interval (about 1 to 2 hours). Its token is refused by the registry check (no `Device` row), and the PC never receives its subject (the poll never answers `paired` for it). Measures: window checked by time on every retry (7.1), `abandoned` stored before `Deactivate`, job repeats `Deactivate` until it succeeds and deletes only after it (7.2).
- A provider create that finishes later than one window after abandonment is not caught by the job (assumption: provider calls time out within seconds, the window is 10 minutes).
- Limits are per instance and in memory; the global limit can be used up by an attacker with many accounts or networks, blocking confirmations for everyone for up to 10 minutes; the Warning makes it visible.
- The preview shows values the PC chose; only the start time is reliable.
- Code guessing as in S01, now bounded by the confirmed limits.

## Open points for the owner

None.

## Left to the builder

- Internal names, method split between domain and handler, folder layout inside the slices.
- How `Device.Create` receives the ID.
- The job index and whether the job also takes an advisory lock per pairing.
- Where in Identity the provider exceptions are mapped, within the rules (narrow catch by type).

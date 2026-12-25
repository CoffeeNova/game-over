# E04 Device enrollment

Goal: parents pair Windows PCs with the family and map each Windows account to a child.

Architecture: [overview](../../architecture/overview.md) section 8.1, [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md) (each PC is a machine identity at the identity provider, with a key pair generated on the PC).

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E04-F01 | Device pairing | Code shown on the PC, parent confirms in the panel; the PC's own key pair (private key with DPAPI) becomes its machine identity at the identity provider | MVP | Must | E02-F05, E06-F01 |
| E04-F02 | Windows account mapping | Device reports local accounts (SID, name, is-admin); parent maps accounts to child profiles or leaves them unmanaged; new accounts reported later | MVP | Must | E04-F01, E03-F02 |
| E04-F03 | Device list and status | Rename device, online state, last seen, client version, current active child | MVP | Must | E04-F01, E11-F01 |
| E04-F04 | Unpair device | From the panel: deactivate the device's machine identity at the identity provider and mark the device unpaired; device stops enforcing and shows "unpaired" | MVP | Must | E04-F01 |
| E04-F05 | Admin account warning | Persistent warning when a mapped child account has Windows admin rights, with a guide to fix it | MVP | Must | E04-F02 |

Notes on E04-F04: unpairing must cover a device whose PC never read its pairing result, leaving an active identity without a key holder. The "not unpaired" check of the confirmation repeat (E04-F01-S02) becomes the device status. Device authentication must also require the `Devices` row, together with the unpaired status, with one ADR update: the API refuses tokens already issued, which needs a Devices-side check on every request. Unpairing must also remove or expire the device's accounts (E04-F02-S01), because their 90 days start only with a new report. The feature automates the waiting scenarios `SRV-DID-03` and `SRV-DID-04` ([catalog](../../operations/test-scenarios/e2e/server/device-identities.md)).

## Stories

### E04-F01-S01 Device registry and pairing codes
Milestone: M1 | Status: Done | Depends on: E02-F05-S03

Pairing is shaped like the device authorization grant ([RFC 8628](https://www.rfc-editor.org/rfc/rfc8628)), but the API issues the codes and the identity provider issues the tokens ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)).

Acceptance criteria:
- The PC starts pairing anonymously with its RSA public key, OS, and client version: the API returns a pairing ID, an 8-character user code from an unambiguous alphabet, the expiry (10 minutes), and the polling interval. Starting is rate limited per client IP.
- Polling returns pending, expired, or, after confirmation, the device's identity at the provider (subject, token endpoint, and the scopes to request, from configuration). The response never contains a secret.
- Confirming a code (E04-F01-S02) creates a Device in the Devices module (family, name given by the parent, platform `Windows`, created at) and its machine identity (E02-F05-S03); a code works once.
- The device can read its own record (`GET /api/v1/devices/me`) and report OS and client version; it cannot read other devices (test).

Notes:
- Delivered in two pull requests (owner decision of 2026-12-15): the device registry and device endpoints first, then pairing requests: anonymous start and poll (`/api/v1/devices/pairing-requests`), `PairingRequest.Confirm` with single use in the domain and in the database (`xmin` concurrency token, unique `device_id`), and the `devices-pairings` cleanup job. The confirmation command, its call order, and compensation belong to S02; the PC flow belongs to S03.
- Limits: start 20 per 10 minutes per client network; poll 600 per minute per network, then 30 per minute per pairing ID. The network limit is the `PairingPoll` policy in the rate limiting middleware; the per-pairing limit is an endpoint filter that runs after it, so a request refused by its network creates no pairing partition, and no host-wide global limiter is needed (owner decision of 2026-12-17). Pending ceiling `Devices__Pairing__MaxPending`, default 2000, `503` with `Retry-After: 60`. Codes expire after 10 minutes; poll interval 5 seconds.
- Code collisions (owner decision of 2026-12-17): start draws a new code while the drawn one is taken, at most four draws, then fails. The unique index stays the last guard for two concurrent starts drawing the same free code.
- A confirmed pairing whose identity is missing or deactivated reads as `expired`, so the PC starts again.
- Cleanup deletes unconfirmed pairings one hour after expiry and confirmed ones 24 hours after confirmation.
- Security review and residual risks: [security and privacy](../../architecture/security-and-privacy.md#4-authentication-and-authorization).
- Manual check on 2026-12-17: Bruno CLI 4.4.0 against the API on the host with a freshly migrated PostgreSQL 18 returned `201` for start, then `200` with `pending` and interval `5` for poll; the API log held the pairing ID but no code, key, or client versions. Paired polling becomes manually checkable with S02.

### E04-F01-S02 Confirm pairing endpoint
Milestone: M1 | Status: Done | Depends on: E04-F01-S01

Acceptance criteria:
- `POST /api/v1/devices/pairings` with user code and device name, callable by Owners and Admins only, for their own family; returns the new device (cross-family test).
- Before confirming, the panel can show what the PC reported at the start (OS, client version, start time), so a parent can notice a code from a foreign PC ([RFC 8628 section 5.4](https://www.rfc-editor.org/rfc/rfc8628#section-5.4)).
- Invalid, expired, or already used codes return the same error (no oracle); tested.
- User code entry is rate limited (10 attempts per 10 minutes per parent); tested.
- Confirming writes into Devices and Identity (E02-F05-S03) and is not atomic: the story designs the call order, idempotent retries, and compensation, so a failure between the two leaves no paired device without an identity and no active identity without a device (tests with a failing fake adapter).

Notes (owner decisions of 2026-12-21):
- Endpoints: `POST /api/v1/devices/pairings/preview` (family ID and code, returns OS version, client version, and start time) and `POST /api/v1/devices/pairings` (family ID, code, device name, returns the device with `201`). Both need a verified Owner or Admin of the family, answer `404` for other families before any code is read, and limit the body to 8 KB (`413`).
- Flow: the confirmation claims the code and commits the claim, then creates the identity at the provider, then creates the device and completes the pairing. A failed completion answers `503` with `remainingAttempts` (3 attempts, counted in their own commit so an attempt whose transaction rolled back still counts). The same code can be retried by the parent who claimed it for 10 minutes after the claim, checked against time on every retry. When the attempts or the window are used up, the pairing is abandoned and the PC's poll reads `expired`.
- Only the claiming parent can retry; any other parent, also of the same family, gets the identical code error. A repeat after success returns the same device if the parent is still a member of the family and the device is not unpaired.
- Identical code error: `400` validation problem on the field `userCode`, the same for every unusable code, with no provider call before the code is decided to belong to the caller. An `xmin` conflict maps to it.
- Preview is a separate step. Only the start time is reliable; the PC chooses OS and client version.
- Failed attempt limits, beta values: 10 per 10 minutes per parent, 1000 per 10 minutes globally with a Warning log, and one preview or confirm request in flight per parent (`429` with `Retry-After`). Failed previews and failed confirmations count against the same limits; a refused request does not read the code. The per-network limit is dropped for these two endpoints: every parent call reaches the API through the panel host ([ADR-0016](../../architecture/decisions/0016-web-panel-bff.md)), so the API most likely sees one shared address (hypothesis, not verified on the deployed topology). See E01-F05 and E09.
- Compensation: the `devices-pairings` cleanup job abandons claims that lapsed, then repeats the identity `Deactivate` for abandoned pairings until it succeeds, one scope per row. Rows are deleted only after the identity is released, so no active identity outlives its pairing for long. The identity `Create` carries a deadline so a late create cannot start after the release.
- Poll: a claimed pairing reads `pending` while the parent completes the confirmation, also after the code's `expiresAt`; see E04-F01-S03 (renew only on `expired`).
- Device names: control, format, and line or paragraph separator characters and unpaired surrogates are refused.
- Identity without a `Device` row: device authentication checks only the identity module, so such an identity could authenticate as a device of its family for about one to two hours after a failed confirmation, longer during a provider outage or a large backlog (E04-F01-S04). No response before completion carries the device ID. Every device endpoint loads the `Device` row and answers `404` without it (tests for `GET /devices/me` and `PUT /devices/me/client`); the rule is in the backend rules. Requiring the row inside device authentication moves to E04-F04.
- Residual risks and review answers: [security and privacy](../../architecture/security-and-privacy.md#4-authentication-and-authorization).
### E04-F01-S03 Pairing on the PC
Milestone: M1 | Status: Todo | Depends on: E06-F05-S01, E07-F07-S01

Acceptance criteria:
- An unpaired service generates an RSA key pair; the private key is stored with DPAPI (user scope under the LocalSystem account, [ADR-0030](../../architecture/decisions/0030-windows-client-local-storage.md)) in protected storage and never leaves the PC.
- The service starts pairing with the public key, publishes the code to agents running in administrator sessions, and polls at the interval returned by the API.
- On success it gets access tokens from the identity provider with the JWT profile grant ([RFC 7523](https://www.rfc-editor.org/rfc/rfc7523)), retries briefly while the new key becomes usable, renews tokens before they expire, and switches to paired mode without restart.
- Expired codes are renewed automatically while unpaired.

Notes: a `pending` poll may outlive the shown code's `expiresAt` while a parent completes the confirmation, so renew the code only on `expired`, never on time alone. Stop automatic renewal 24 hours after the first start until an administrator restarts pairing on the PC, and test the stop. Show codes only in administrator sessions, never in a child's session. Back off when start returns `503`. Choose the retry policy for polling and for the wait for the new key in this story; `Microsoft.Extensions.Http.Resilience` is allowed since E01-F01-S08 ([ADR-0029](../../architecture/decisions/0029-windows-client-server-connection.md)).

### E04-F01-S04 Pairing compensation under backlog and failures
Milestone: M1 | Status: Done | Depends on: E04-F01-S02

The `devices-pairings` cleanup job took at most 200 pairings per step and run, always from the head of the queue, and an exception on one row stopped the run and every cleanup job after it.

Acceptance criteria:
- With more eligible pairings than one batch, one run handles all of them or stops at the time limit (test).
- Rows that keep failing do not block later rows (test).
- A failure on one row does not stop the other rows, the second step, the delete step, or the other cleanup jobs, and the run still reports failure (test).
- A provider outage ends the compensation at the time limit; the next run continues (test).
- Rows left after a run are logged with their count and oldest age, without personal data (test).

Notes (owner decisions of 2026-12-23):
- No deadline is guaranteed for releasing an identity. Required instead: failing rows never hold up others, failures are visible, and one run handles the whole queue within its time limit.
- Each step pages by `Id` in batches of 200 until the queue is empty. There is no stop after several provider failures in a row, because permanently failing rows at the head would block the rest again. The time limit is 10 minutes for both steps together, checked between rows.
- A failed row, an unavailable provider included, makes the run fail after all steps and deletes. A conflict with a parallel request and a row that is gone are not failures. Reaching the time limit is a Warning.
- The `cleanup` command runs the remaining jobs after one failed and exits with 1. `catch (Exception)` around one row or one job is allowed by [ADR-0022](../../architecture/decisions/0022-scheduled-jobs-as-container-jobs.md).
- Not chosen: keeping 200 rows per run (200 failing rows still block the rest), and ordering by last attempt time (needs a migration and a write per failure; add it if slow failing rows ever use up the time limit).
- Finding: a backlog does not need an outage. A parent who aborts the confirmation request after the claim is committed leaves a claim that lapses without counting as a failed attempt. This was read from the code, not reproduced. The confirm endpoint is unchanged; the start limit bounds such claims.
- Overlapping runs stay harmless: `xmin` on the pairing makes the loser roll back, the Identity module locks per device, and `Deactivate` is idempotent.
- Residual risks: [security and privacy](../../architecture/security-and-privacy.md#4-authentication-and-authorization).

### E04-F02-S01 Account inventory endpoint
Milestone: M1 | Status: Done | Depends on: E04-F01-S01

Acceptance criteria:
- `PUT /api/v1/devices/me/accounts` replaces the device's account list (SID, display name, is-admin); unknown SIDs are added as unmapped; missing SIDs are marked removed, not deleted, and keep their mapping when they return.
- A parent reads the family's devices (`GET /api/v1/families/{familyId}/devices`) and the accounts of one device (`GET /api/v1/devices/{deviceId}/accounts`, without SIDs).
- Parents map or unmap an account to a child of the same family (`PUT /api/v1/devices/{deviceId}/accounts/{accountId}`); mapping to a child of another family fails (test).
- On `ChildProfileRemoved`, unmap the child's device accounts without changing other mappings (test). Lost events are handled by the transactional outbox (E01-F01-S09).
- A removed account is deleted 90 days after it was marked (test).
- A device holds at most 200 stored accounts, removed ones included (test).

Notes:
- Owner decisions of 2026-12-22: the PC reports the accounts of all real people, not only children; one full-list `PUT`; the route names our account ID, not the SID, which would reach request logs; a list holds 1 to 50 accounts, at most 6 reports per minute per device, and an empty list is refused; an invalid or duplicate SID refuses the whole list; display names are cleaned, never refused; any family member may list and map; several accounts, also administrator ones, may map to one child; removed accounts are not shown; a foreign device, a foreign child, and an unknown child give the same `404`; removing a child and unmapping share no transaction; mapping at the moment a child is removed is not guarded.
- Reports of one device are serialized by a PostgreSQL advisory lock taken before the stored list is read, so overlapping reports cannot fail on the unique index, merge two lists, or delete an account that just returned. The cleanup job takes the same key with a try-lock per device and skips a locked device until its next run (ADR-0022).
- Above 200 stored accounts, removed ones are deleted early, unmapped before mapped, then the longest removed. The report itself is never refused for this reason.
- `ChildProfileRemoved` is delivered through the outbox since E01-F01-S09 ([ADR-0031](../../architecture/decisions/0031-transactional-outbox.md)). Known limit: an event lost before that leaves an account mapped to a child that no longer exists until a parent changes it.
- A PC controls its own report, so someone with administrator rights on it can send a false list. New SIDs cannot grow the table past the cap but can push out removed, unmapped accounts early. The 90 days start only when a later list arrives.
- SID forms accepted: `S-1-5-21-` and `S-1-12-1-` with four 32-bit numbers. That the second is the form of Microsoft Entra accounts is not verified on an Entra-joined PC (E04-F02-S02).

### E04-F02-S02 Account inventory on the PC
Milestone: M1 | Status: Todo | Depends on: E04-F01-S03

Acceptance criteria:
- The service enumerates local user profiles that can sign in interactively (local and Microsoft accounts), resolves SID, display name, and membership in the local Administrators group, and uploads the list after pairing and on change.
- Built-in and service accounts are excluded (unit test with fixture data).

Notes (from E04-F02-S01): send nothing when the list could not be collected completely; one request at a time; cut names to 256 characters; repeat after `429` and `5xx`; send the full list periodically, not only on change, so a delayed older report cannot hide a new account for long; confirm the SID form of Microsoft Entra accounts on a real PC (`whoami /user`), because a different form makes the API refuse the whole list.

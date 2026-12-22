# Account inventory and mapping: design

Story: E04-F02-S01
Communication: OpenCode session `ses_d62042a38ffd3W8ipUzJCVyOsM` on this PC, no channel branch (owner decision of 2026-12-22)

Questions go straight to that session with the Code Mode tool `tools.opencode.session.prompt({ sessionID, text })`. This replaces every `story-comm.sh` step of the `implement-story` skill: there is no branch `comm/e04-f02-s01`, and its absence is not a reason to stop. The first message must contain the developer's own return address (the `sessionID` global in Code Mode, or `OPENCODE_SESSION_ID` in the shell); the answers are sent there. The question format of the skill stays the same.

Status: approved by the owner on 2026-12-22.

## Intent

A PC reports the Windows accounts of the real people who use it. A parent decides which account belongs to which child; every other account stays unmanaged. Time accounting and limits build on this mapping later, so it must not be lost by a reporting glitch and must never cross families.

## Goals

- The device replaces its account list with one idempotent request.
- A parent sees the family's PCs and the accounts of each PC, and maps or unmaps an account.
- Removing a child unmaps that child's accounts.
- Accounts that disappeared from the PC are deleted 90 days later.

## Non-goals

- Collecting the accounts on the PC, and filtering out built-in and service accounts (E04-F02-S02).
- Durable event delivery: a new story, E01-F01-S09, after this one.
- Device rename, online state, last seen (E04-F03), unpairing (E04-F04), admin warning flow (E04-F05).
- Notifying parents about a new account. Blocking account creation on the PC.
- Sending the mapping to the PC (E06-F06-S01).
- Panel screens (E09-F06-S02).

## Decisions taken with the owner (2026-12-22)

| # | Decision | Reason |
|---|---|---|
| 1 | The PC reports all accounts of real people, not only children | The service runs once per PC under the system account and cannot know who is a child. The parent needs the list to choose from, and must see new accounts, which could be used to avoid limits |
| 2 | One full-list `PUT`. No separate endpoints for created or deleted accounts | A full list repairs itself after a PC was offline |
| 3 | Two read endpoints for parents are added to the story: the family's devices and the accounts of one device | The mapping screen E09-F06-S02 cannot be built without them |
| 4 | An account missing from the list is marked removed and keeps its mapping. If it returns, the mark is cleared and the mapping is still there | [Windows never reuses a SID](https://learn.microsoft.com/en-us/windows-server/identity/ad-ds/manage/understand-security-identifiers), so it is the same account. One incomplete list must not switch control off for good |
| 5 | A removed account is deleted 90 days after it was marked, by the existing hourly cleanup job, with its mapping | Same period as detailed usage intervals. The period starts only when a list without the account arrives, so a PC that is off loses nothing |
| 6 | ADR-0014 gets a short addition: a cleanup job may delete family-owned rows of all families by age | First job that writes family-owned data; the ADR asks for an update in that case |
| 7 | Child removal is handled by the event `ChildProfileRemoved` alone. A transactional outbox comes in a separate story after this one | The owner prefers an outbox to a reconciliation job because every module can use it, and wants this story without it |
| 8 | Removing a child and unmapping its accounts do not share a transaction | ADR-0014: no transaction spans modules |
| 9 | No protection against mapping an account to a child at the moment the child is removed | Practically impossible; not worth the complexity |
| 10 | Any member of the family (Owner or Admin) may list and map | Both roles manage devices |
| 11 | Several accounts may map to one child, also on one PC. An administrator account may be mapped | The admin warning is E04-F05 |
| 12 | Removed accounts are not shown to parents | Nothing to manage |
| 13 | A foreign device, a foreign child, and an unknown child all answer the same `404` | Nothing can be learned about other families |
| 14 | A list holds 1 to 50 accounts, at most 6 requests per minute per device. An empty list is refused | An empty list is almost certainly a bug, and accepting it would mark every account removed |
| 15 | An invalid or duplicate SID refuses the whole list and changes nothing | A partly applied list would be misleading |
| 16 | Display names are cleaned, never refused: invisible characters are dropped, long names are cut | A child may be able to change the name of their own Microsoft account, and a refused name would block reporting for the whole PC |
| 17 | Names and SIDs never appear in logs | They identify people |
| 18 | The mapping route is `PUT /devices/{deviceId}/accounts/{accountId}` with our own GUID, not the SID as the story said. The read endpoint returns no SID | A SID in the URL would reach the request logs of proxies, the hosting ingress, and later telemetry. The panel does not need it |
| 19 | At most 200 stored accounts per device, removed ones included. When a report would exceed that, removed accounts are deleted early: unmapped ones first, then those removed longest ago. The report itself is never refused for this reason | The owner requires a cap (audit note 1). The number and the order are the designer's choice. Refusing the report would hide new accounts from parents. A device cannot create mappings, so a flood of new SIDs does not push out the mapped accounts |

Open points: none.

## Approaches

How to keep the mapping correct when the event about a removed child is lost:

| Approach | Trade-off | Outcome |
|---|---|---|
| Event plus hourly reconciliation in the cleanup job | Little code, no new table; every module needs its own reconciliation | Rejected by the owner |
| Transactional outbox | One mechanism for all modules; new table, delivery code, own ADR. Repeated delivery is also about hourly (ADR-0022) | Chosen, as a later story; this story uses the event alone |
| Hourly reconciliation without the event | Least code; the mapping stays for up to an hour after every removal | Rejected |

Accounts are a table and aggregate of their own, not part of `Device`: the PC writes name and admin flag, the parent writes the mapping, and neither overwrites the other.

## API

All under `/api/v1`, tag `Devices`. Records live in `GameOver.Shared.Contracts.Devices`.

| Endpoint | Policy | Success | Errors |
|---|---|---|---|
| `PUT /devices/me/accounts` | `DeviceToken` | `204` | `400`, `401`, `404` (no `Device` row), `413`, `429` |
| `GET /families/{familyId}/devices` | `ParentAccount` | `200`, array of `DeviceResponse`, oldest first, empty when there are none | `401`, `403`, `404` |
| `GET /devices/{deviceId}/accounts` | `ParentAccount` | `200`, array of `DeviceAccountResponse` | `401`, `403`, `404` |
| `PUT /devices/{deviceId}/accounts/{accountId}` | `ParentAccount` | `204` | `400`, `401`, `403`, `404` |

- `ReportAccountsRequest(accounts)`, item `ReportedAccount(sid, displayName, isAdmin)`.
- `DeviceAccountResponse(id, displayName, isAdmin, childId)`. `displayName` is `null` when nothing readable is left after cleaning. Sorted by display name, then ID.
- `MapAccountRequest(childId)`: a child ID maps, `null` unmaps. The property must be present: `{}` is `400`, so a client mistake cannot unmap an account.
- `ParentAccount` matches the child endpoints. It is re-exported in `DeviceAccessPolicies`.
- `PUT /devices/me/accounts` has its own per-device rate limit policy (not shared with `/devices/me/client`) and a 128 KB body limit, which fits 50 accounts with fully escaped 256-character names.
- Request records and commands that carry names or SIDs override `ToString`.

## Behavior

### Report (device)

1. Load the caller's `Device` row; without it answer `404`.
2. Validate the list: 1 to 50 items, every SID valid, no duplicates. Any problem is a `ValidationError` and nothing is written. Error texts never contain a SID or name.
3. Load all accounts of the device, including removed ones.
4. For every reported SID: add it unmapped, or update name and admin flag and clear the removed mark.
5. Mark every stored account that is not in the list as removed now. An account already marked keeps its first removal time.
6. If the device now has more than 200 stored accounts, delete removed ones down to 200: unmapped before mapped, then the earliest removal time, then ID. Accounts in the list are never deleted; there are at most 50, so 200 can always be reached.

A valid SID is `S-1-5-21-` or `S-1-12-1-` followed by exactly four decimal numbers without leading zeros, each fitting 32 bits. The first form covers local and domain accounts, also those linked to a Microsoft account. That the second form is the one of Microsoft Entra accounts is still to verify, see Security design audit.

Name cleaning: drop control, format, line separator, and paragraph separator characters and unpaired surrogates; trim; cut to 256 characters without splitting a character; empty becomes `null`. The character check is shared with `DeviceName`, which refuses the same characters.

### Read (parent)

- Devices: `404` unless the caller is a member of `familyId`; filter by that family, not by all families of the caller.
- Accounts: load the device through the family filter, `404` when missing; return accounts that are not removed.

### Map (parent)

1. Load the account by ID through the family filter. Answer `404` when it is missing, belongs to another device than the route names, or is removed.
2. For a child ID, ask the Families module whether the child exists **in the account's family**. A parent who belongs to two families must not map an account of one to a child of the other. Answer `404` otherwise.
3. Set or clear the mapping. Repeating the request changes nothing.

The check is a new interface in `GameOver.Families.Contracts` (`IChildProfiles.Exists(familyId, childId)`), implemented in `Families.Application`.

### Child removed

A handler of `ChildProfileRemoved` in `Devices.Application` loads the accounts of that family mapped to the child, including removed ones, clears the mapping, and saves through the Devices unit of work. Running it twice changes nothing.

### Cleanup

New `ICleanupJob` `devices-accounts`: deletes accounts whose removal time is 90 days ago or earlier, in batches of 1000, across families through `FamilyScope.AcrossFamilies`.

### Concurrency

No locks (designer's call, to keep it simple):

- The unique index on device and SID is the last guard for two overlapping reports of one PC. The loser fails with `500` and the PC sends the list again.
- The parent's request and the PC's report update different columns.
- The delete repeats its condition on the row, so an account reported again in the meantime stays. A report that loses this race fails with `500` and is repeated.

### Logging

Device ID and the counts of reported, added, removed, and early deleted accounts; account, device, and child IDs on mapping; child ID and count on unmapping by event. Never a SID or a name.

## Data

Table `devices.device_accounts`, new migration, expand only:

| Column | Notes |
|---|---|
| `id` | GUID from code |
| `family_id` | `IFamilyOwned`, concurrency token |
| `device_id` | foreign key to `devices.devices`, cascade delete |
| `sid` | at most 64 characters, unique together with `device_id` |
| `display_name` | nullable, at most 256 characters |
| `is_admin` | |
| `child_id` | nullable, no foreign key (other module), indexed |
| `removed_at` | nullable, indexed |

Approved by the owner: storing SID, name, and admin flag for all people who use a PC, adults included. No new dependency and no hosting cost.

## Acceptance criteria and tests

Unit tests in `GameOver.Devices.UnitTests`, integration tests in `GameOver.Host.IntegrationTests/Devices/`.

| # | Criterion | Level |
|---|---|---|
| 1 | SID validation: both accepted forms; refused: built-in and service SIDs, missing or extra parts, leading zeros, a number above 32 bits, trailing newline, empty | unit |
| 2 | Name cleaning: bidirectional and zero-width characters, NUL, trim, cut at 256 without splitting a surrogate pair, nothing left gives `null` | unit |
| 3 | Report: unknown SID added unmapped; known SID updated and mapping kept; missing SID marked removed with mapping kept; a second list without it keeps the first removal time; a returning SID clears the mark and keeps the mapping | unit |
| 4 | Report refuses 0 and 51 accounts, a duplicate, and an invalid SID, and changes nothing | unit |
| 5 | Report over HTTP stores the list, then replaces it; `400`; `404` without a `Device` row; `401` for a parent token and no token; `413`; `429` with `Retry-After` while another device is still served | integration |
| 6 | Device A cannot change accounts of device B of the same family | integration |
| 7 | The device list holds only the devices of the named family, also for a parent of two families; `CrossFamily` | integration |
| 8 | The account list hides removed accounts and contains no SID; `CrossFamily` | integration |
| 9 | Map, remap, unmap; repeat is harmless; `404` for unknown, removed, and other-device accounts and for a child that does not exist | unit |
| 10 | Mapping over HTTP; a child of another family gives `404`, also when the parent belongs to both families; `{}` gives `400`; `CrossFamily`; the `404` bodies are equal except for the trace ID | integration |
| 11 | Every parent endpoint refuses a device token and a missing token; the endpoint authorization test passes | integration |
| 12 | `DELETE` of a child unmaps its accounts, including removed ones, and leaves other children's mappings (through HTTP and the real event) | integration |
| 13 | Cleanup deletes at exactly 90 days, keeps younger and present accounts, works across families and for more than one batch, and is idempotent | integration |
| 14 | The unique index refuses a second row for the same device and SID | integration |
| 15 | No SID or name in logs for report, mapping, unmapping, a refused list, and an unhandled exception | integration |
| 16 | Limits in the request records match the domain constants | unit |
| 17 | Stored accounts of a device never exceed 200 after a report: exactly 200 deletes nothing; above it, unmapped removed accounts go first, then the longest removed; accounts in the list and mapped accounts stay while unmapped removed ones are left | unit |

## Documentation

- ADR-0014, Family isolation: decision 6. The sentence that no job writes family-owned data yet is replaced.
- `security-and-privacy.md`: section 4 the cleanup job exception next to the `ExecuteDelete` residual risk; section 5 the new rate limit; section 7 the account inventory (what is stored, for whom, 90 days, at most 200 per device, never logged) and in Retention.
- `overview.md` section 7: `DeviceAccount` row gets the removal time and the 90 days.
- `.agents/rules/backend.md`: the exception of decision 6 in the family scope rule.
- `docs/operations/local-development.md`: the new cleanup job.
- `.agents/rules/tests.md`: new shared test helpers.
- E2E scenarios: new `docs/operations/test-scenarios/e2e/server/device-accounts.md`.
- OpenAPI document and Bruno requests for the four endpoints.
- Backlog:
  - E04-F02-S01: status, acceptance criteria (account ID in the route, read endpoints, 90 days, lost events moved to the outbox story), and notes with the decisions.
  - E04-F02-S02: send nothing when the list could not be collected completely; one request at a time; cut names to 256 characters; repeat after `429` and `5xx`; send the full list periodically, not only on change; confirm the SID form of Entra accounts on a real PC.
  - E04-F04: unpairing must also remove or expire the device's accounts, because their 90 days never start without a new report.
  - New E01-F01-S09, transactional outbox, with its own ADR, depending on this story. It names the first event (`ChildProfileRemoved`), repeated delivery without a request caller, and the family scope handlers then need.
  - E06-F06-S01: depends on E01-F01-S09; usage must store the child it belongs to, because an account can be remapped, unmapped, or deleted before its usage expires.
  - E09-F06-S02: the endpoints to use and a placeholder for a `null` name.
  - `docs/backlog/README.md`: E01-F01-S09 in the M1 order after this story.

## Known limits and residual risks

- Until E01-F01-S09, a lost event leaves an account mapped to a child that no longer exists until a parent changes it. The outbox does not repair events lost before it. Accepted before the first external family.
- A PC controls its own report. Someone with administrator rights on it, or any verified parent who pairs a self-made device, can send a false list for that device. Ever new SIDs cannot grow the table beyond 200 rows per device, but they can push out removed unmapped accounts before their 90 days end.
- The 90 days start only when a later list arrives, so accounts of an unpaired or discarded PC stay until its `Device` row is deleted. E04-F04 must cover this.
- A delayed older report that is processed after a newer one can hide a new account until the next report. E04-F02-S02 adds a periodic full report.
- The rate limit is in memory and per API instance, like the others.

## Security design audit (2026-12-22)

Verdict: passed, no defects. Its first note led to decision 19, which was added after the audit and not audited again. The others are covered under Known limits and residual risks.

To verify: the SID form of Microsoft Entra accounts. If a real SID differs from `S-1-12-1-` plus four 32-bit numbers, the whole list of such a PC is refused and parents see no new accounts. Experiment: run `whoami /user` on an Entra-joined PC and compare. Several independent third-party converters use exactly this form; no Microsoft document was found, and the development PC is not Entra-joined.

## Left to the builder

Internal names, folder layout inside the slices, index details, and how the batch delete is written.

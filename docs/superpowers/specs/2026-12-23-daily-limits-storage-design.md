# Store and edit daily limits: design

Story: E05-F02-S01
Communication: branch `comm/e05-f02-s01` (local, not pushed), file `communication.md`, script `.agents/scripts/story-comm.sh`

## Intent

A parent reads and replaces the daily limits of a child: one shared limit and one device limit for each PC of the child, per weekday. Every change is kept as a version, so the family can later see which limits applied at a moment and who changed them. Sync (E06-F06-S01), child status (E05-F02-S02), and the panel editor (E09-F03-S01) build on the stored policy.

Goals: two endpoints, versioned storage, no lost updates between two parents, a device limit that ends when the PC is unlinked from the child.

Non-goals: allowed time windows, grants, evaluation of the time left, nudges to PCs, a screen or endpoint for the history, "restore an old version", the retention job (E13-F04).

Anti-goals: a limit that disappears without a parent's action; a parent's change silently overwritten; data about a removed child left behind.

## Prerequisite

E01-F01-S09 (transactional outbox) is merged into `main`, and this branch was updated from `main` on 2026-12-25. This design uses `AddIntegrationEvent`, `AddOutbox()`, `IIntegrationEvent.FamilyId`, and `SystemCaller` from it. The plan was compared with the merged code.

## Terms

- **Linked PC**: a device with at least one row in `devices.device_accounts` mapped to the child, including an account marked as removed from the PC. The mapping of such an account is kept and applies again as soon as the account returns, so the parent must still see its limit.
- **Unlinked**: the last mapping of the child on that PC was changed by a parent (unmapped, or mapped to another child).

## Approaches

| Approach | Trade-off | Outcome |
|---|---|---|
| A. Policies asks Devices for the linked PCs on `GET` and `PUT`; an integration event resets the limit after unlinking | List of PCs is always current, the reset is in the history, usual mechanisms of the project. Needs reliable events, hence the prerequisite | Chosen by the owner |
| B. Devices stores when a PC was linked, and a limit is valid only for that link; no event | No event to lose, but the policy changes without a new version and the history does not show the reset | Rejected |
| C. Policies keeps its own copy of the links from events | One lost or late event and a new PC is missing from the policy | Rejected |

## Decisions

Owner decisions of 2026-12-23:

| # | Decision | Reason |
|---|---|---|
| 1 | A PC that is unlinked and linked again starts as unlimited, like a new PC | Simpler and more predictable |
| 2 | Only a parent's action resets a limit. An account that disappears from the PC's report does not | One incomplete report must not lift a child's limit |
| 3 | The reset creates a new policy version | The history shows when and why the limit ended |
| 4 | Optimistic concurrency at the API with `ETag` and `If-Match`: `412` when stale, `428` when the header is missing | HTTP standard ([RFC 9110, 13.1.1](https://www.rfc-editor.org/rfc/rfc9110.html#section-13.1.1), [RFC 6585, 3](https://www.rfc-editor.org/rfc/rfc6585.html#section-3)) |
| 5 | `xmin` protects the write in the database, not an advisory lock | Uniform with pairing and with the rule in `backend.md` |
| 6 | Each version stores all limits, the time of the change, the parent ID, and the reason. No name or email | Answers: which limits applied, who changed them, what the old values were |
| 7 | A save without a difference creates no version | Keeps the history readable |
| 8 | Removing a child deletes the policy and all versions. Old versions are kept for 1 year by E13-F04; the current policy never expires | Data minimization, the retention already set for audit data |
| 9 | `ETag` covers the version and the list of linked PCs; `PUT` names exactly the linked PCs | A strong `ETag` must change with the representation. The owner saw this as a correction and did not object |
| 10 | Server module layers `Domain` and `Application` may reference `GameOver.Shared.Policy`, named explicitly in the architecture test; that project may have no external dependency except NodaTime | One rule for limits on server and PC; the library stays pure rules without I/O |
| 11 | The outbox story goes first; the channel to the developer is local | See Prerequisite; the developer works on the same PC |

Designer's calls (the developer may question them): the names, storage as JSONB, a separate version table that also holds the current version, 3 attempts for the reset, and the shape of the entity tag.

## API

Both endpoints require the `ParentAccount` policy, so Owners and Admins of the child's family can use them, like the child endpoints. An unknown child and a child of another family give the same `404`.

### `GET /api/v1/children/{childId}/policy`

`200` with a strong `ETag` header:

```json
{
  "shared": { "monday": 120, "tuesday": 120, "wednesday": 120, "thursday": 120, "friday": 180, "saturday": null, "sunday": null },
  "devices": [
    { "deviceId": "0198...", "limits": { "monday": 60, "tuesday": 60, "wednesday": 60, "thursday": 60, "friday": 60, "saturday": 60, "sunday": 0 } }
  ]
}
```

- `devices` holds every linked PC, ordered by ID, also when all its days are unlimited. Names are not included; the panel has them from the device list.
- A child without a stored policy has version 0 and is unlimited everywhere. `GET` writes nothing.

### `PUT /api/v1/children/{childId}/policy`

Same body as the `GET` response. `200` returns the stored policy and its new `ETag`.

| Status | When |
|---|---|
| `400` | A weekday, `shared`, `devices`, `deviceId`, or `limits` is missing (a missing day must not silently mean unlimited); a value outside 0 to 1440; a `null` device entry; `devices` is not exactly the set of linked PCs (extra, missing, or repeated); `If-Match` is malformed or `*` |
| `404` | Unknown child or another family |
| `412` | No tag in `If-Match` equals the current tag, or another save won the race |
| `428` | No `If-Match` header |

- Order of checks: request shape and header, then `404`, then `412`, then the set of PCs. A stale editor gets `412` and not a confusing `400` about a PC it does not know.
- `*` is refused, although HTTP allows it, because it would switch the protection off. `If-Match` may hold several tags; a weak tag never matches (strong comparison).
- The entity tag is opaque to clients: `"<version>.<hash>"`, where the hash is the first 16 hexadecimal characters of SHA-256 over the sorted linked device IDs. The server builds the current tag and compares strings; it never parses a version out of the header.
- `412` and `428` are problem details without the current policy: the client sends `GET` again.

`If-Match` and `ETag` are new in this project. `backend.md` gets the rule: a resource that several people edit as a whole returns a strong `ETag` and requires `If-Match` on `PUT`.

## Storage (schema `policies`)

`child_policies`, one row per child after the first change:

| Column | Content |
|---|---|
| `id` | Key, created in code |
| `family_id`, `child_id` | No foreign keys to other modules. Unique index on `child_id` |
| `version` | Integer, starts at 1 |
| `shared_limits` | `jsonb`, seven weekdays |
| `device_limits` | `jsonb`, a list of device ID and seven weekdays. Only PCs with at least one limited day are stored |
| `xmin` | Row version |

`child_policy_versions`, one row per version, the current one included, never updated:

| Column | Content |
|---|---|
| `id`, `family_id`, `child_id`, `version` | Unique index on `child_id` and `version` |
| `shared_limits`, `device_limits` | As above |
| `changed_at` | From `TimeProvider`. The version applies from here until the next one |
| `changed_by` | Parent ID, `null` for a reset |
| `reason` | `ParentEdit` or `DeviceUnlinked`, stored as text |

Both entities are aggregate roots and `IFamilyOwned`; versions are not a child collection, so loading a policy does not load its history. Policy and version are saved in one transaction. The JSON property names are a stored contract: E05-F03 adds allowed windows additively.

## Domain and reuse

`ChildPolicy` holds the shared `DailyLimits` and the device limits, and owns the rules: replace all limits, reset one PC, drop fully unlimited PCs, increase the version only when something changed. `DailyLimits` comes from `GameOver.Shared.Policy` with its range check. A changed policy produces its `ChildPolicyVersion`.

Architecture rule (decision 10):

- `ReferenceRules`: a module `Domain` and `Application` may reference the shared project named `Policy`. `Contracts`, `Infrastructure`, and `Api` may not, except through what they already see transitively; the web ban does not change.
- `PackageRules`: `GameOver.Shared.Policy` may reference no package except `NodaTime` ([ADR-0028](../../architecture/decisions/0028-nodatime-time-zone-rules.md)) and no framework.
- `ReferenceRules`: `GameOver.Shared.Policy` may reference no other project.
- I/O through .NET itself is already covered by `DirectInfrastructureCallViolations`.
- ADR-0014 (projects table, building blocks, Enforcement) records the rule and the reason. ADR-0027 and ADR-0028 already say that the server runs the engine.

`Infrastructure` maps `DailyLimits` to JSON. It uses the type through its reference to `Domain`; it needs no direct reference.

## Calls to other modules

- `GameOver.Families.Contracts.Children.IChildProfiles` gets `Task<Guid?> FindFamily(Guid childId, CancellationToken cancellationToken)`: the family of a child in the caller's scope, otherwise `null`. The route has no family ID, and a parent may belong to several families.
- `GameOver.Devices.Contracts` gets its first interface, `IChildDevices`: `Task<IReadOnlyList<Guid>> List(Guid familyId, Guid childId, CancellationToken cancellationToken)`, the distinct linked PCs ordered by ID.

`GameOver.Policies.Application` references `Families.Contracts`, `Devices.Contracts`, and `Identity.Contracts` (the policy name is re-exported as a constant).

## Saving a change

1. Find the family of the child; `404` when there is none.
2. Load the policy, then ask Devices for the linked PCs. This order matters: a parallel change after the load is caught by `xmin`.
3. Compare the tags; `412`.
4. Compare the set of PCs; `400`.
5. Change the policy. Without a difference, answer `200` with the current policy and tag.
6. Save policy and version. A concurrency conflict, or a unique violation of the index on `child_id` or on `child_id` and `version`, becomes `412`.

The conflict is turned into a result by a commit port of the module, like `IPairingCommits` in Devices. It is a separate small adapter because the index names and the error differ per module.

## Unlinking a PC

- `DeviceAccount` raises a domain event when its child changes from a child to another child or to none. Mapping to the same child, or mapping an unmapped account, raises nothing.
- Devices declares it as the integration event `ChildAccountUnmapped(FamilyId, DeviceId, ChildId)` with the name `devices.child-account-unmapped`, and gets its own outbox table.
- Policies handles it: load the policy; when there is none, or it has no limit for the PC, stop. Then ask `IChildDevices`; when the PC is still linked, stop. Otherwise reset the limit and save a version with the reason `DeviceUnlinked`.
- The handler loads the policy before it asks for the links. A parent who links the PC again and saves a limit in between changes `xmin`, the save conflicts, and the next attempt finds the PC linked.
- On a conflict it tries again, at most 3 times, then throws, and the outbox repeats the event.
- The question "still linked?" covers a second account of the same child on the PC and a late repeated event: a new limit set after linking again is never deleted. In that rare case an old limit may also stay. The error is on the strict side.

## Removing a child

Policies subscribes to `ChildProfileRemoved` and deletes the policy and all versions of the child in that family. A conflict is retried in the same way. A repeated event finds nothing. No repair of earlier events is needed, because no policy exists before this story.

Unmapping the child's accounts in Devices also raises `ChildAccountUnmapped`; its handler and this one may run in any order.

## Security and privacy

- Cross-family: the child is found only inside the caller's family scope; both tables have the family filter and the write guard. A PC of another family, or of another child, is not in the set of linked PCs and gives `400` without telling whether it exists.
- Devices cannot call the endpoints.
- New stored data: a parent ID next to a child's limits. Approved by the owner on 2026-12-23. `security-and-privacy.md` section 7 describes both tables, the retention, and the deletion.
- Logs hold child, family, device, and parent IDs and the version. No limits.

## Acceptance criteria and tests

| Criterion | Test | Level |
|---|---|---|
| Version per change, old ones kept | Version increases by one on a change; no version without a difference; first save of only unlimited values stores nothing; version row holds limits, time, parent, reason | Unit |
| | `PUT` twice stores two version rows and one current row, `jsonb` reads back equal | Integration |
| Device limit per PC and shared limit | Fully unlimited PC is not stored; reset touches one PC only; missing, extra, repeated, and foreign PCs give a validation error | Unit |
| `GET` and `PUT` | `GET`, `PUT`, `GET` round trip with a new `ETag` | Integration |
| | `400` once through HTTP for a value outside the range, and once each for a missing weekday and a `null` device entry (they depend on the JSON and validation wiring) | Integration |
| | `404`, `412`, `428` once each | Integration |
| | Tags: stale, one of several, weak, malformed, `*`; the tag changes with the version and with the linked PCs, and not with their order | Unit |
| No lost update | Two saves with the same tag that both passed the check: one `200`, one `412`, one new version; also for the first save of a child | Integration |
| Roles and access | Owner and Admin may read and save; `401` without a token and with a device token; `403` without a parent account | Integration |
| Cross-family | `GET` and `PUT` through `CrossFamily`; a parent of two families gets the child's own family in the stored rows | Integration |
| New child and new PC are unlimited | `GET` before any save; `GET` after mapping a PC lists it as unlimited | Integration |
| Unlinking resets | Unmap and map again through the API: unlimited, a version with `DeviceUnlinked` | Integration |
| | Mapping the account to a sibling raises the event for the first child, whose limit the handler resets (same wiring as unmapping) | Unit |
| | A second account of the child keeps the limit; a still linked PC, no policy, and no limit change nothing; retry after a conflict; throws after 3 conflicts | Unit |
| | The domain event is raised for unmap and for another child, and not for the same child, a first mapping, or an account removed from the PC | Unit |
| | An account that disappears from a report keeps the limit | Integration |
| Child removal | `DELETE` of a child removes its policy and versions and leaves a sibling's | Integration |
| Linked PCs | `IChildDevices` returns distinct IDs, includes accounts marked removed, excludes other families and children | Integration |
| Architecture | Allowed and forbidden references to `Policy` per layer; a planted package, framework, or project reference of `GameOver.Shared.Policy` is reported; `NodaTime` is allowed | Fitness |
| No limits in logs | `PUT` logs IDs and version only | Integration |
| User flows | `SRV-POL-01` to `SRV-POL-04` against the built image | E2E |

## Documentation

- ADR-0014: the reference rule and the purity rule (decision 10). ADR-0027: a consequence line on the reset after unlinking.
- `overview.md` section 7: the Policy row and a row for its versions; section 8.2 step 1: the version itself records who changed the policy and when, and the general audit log (E03-F06) is separate. `security-and-privacy.md` section 7.
- `backend.md`: `ETag` and `If-Match`, and the module reference to `GameOver.Shared.Policy`. `tests.md` for new helpers.
- OpenAPI document with `If-Match`, `412`, and `428`; Bruno requests in a new folder `bruno/Policies/`; a new scenario file `docs/operations/test-scenarios/e2e/server/policies.md`, automated in `GameOver.Server.E2ETests` by this story, because the server harness (E15-F02-S01) exists.
- Backlog: status and notes of this story; its dependency on E01-F01-S09, and that story before this one in the order in `docs/backlog/README.md`; note in E09-F03-S01 (send `If-Match`, on `412` load again and tell the parent that the data changed); note in E13-F04 (delete version rows older than 1 year by the time the next version replaced them; the current policy is another table).

No new dependency and no hosting cost. Nothing needs further approval.

## Rollout

Two additive migrations: the first tables of `policies`, and the outbox table of `devices`. The previous release keeps working. A mapping changed by the previous release during a deployment raises no event, so an old limit can stay; no limits exist before this release, so this only matters after a rollback.

## Known limits

- An account that was removed from the PC and is deleted after 90 days (or evicted earlier) ends the link without an event. The stored limit is then hidden, disappears with the next save, and applies again if the PC is linked before that. Strict side.
- An unlink that runs between the check and the save of a `PUT` can leave a limit for an unlinked PC, with the same effect.
- A `PUT` that runs at the same moment as the removal of the child can leave a policy row without a child. It holds IDs and limits only.

# E05 Screen time policies

Goal: parents define when and how long each child may use PCs; the same rules are evaluated identically on the server and on the PC.

Architecture: [overview](../../architecture/overview.md) sections 6.5, 7, 8.2 to 8.4.

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E05-F01 | Policy engine | Shared deterministic library: inputs (device and shared limits, usage per PC, targeted grants, current instant, time zone), outputs (allowed now, time left, next change). Exhaustive unit tests including DST changes and midnight | MVP | Must | E01-F01 |
| E05-F02 | Daily limits | Device and shared daily limits per weekday per child; versioned policy storage | MVP | Must | E05-F01, E03-F02 |
| E05-F03 | Allowed time windows | One or more allowed windows per weekday | MVP | Must | E05-F02 |
| E05-F04 | Shared limit | Shared daily limit across a child's PCs; server provides other devices' totals in the sync payload | MVP | Must | E05-F02, E06-F06 |
| E05-F05 | Extra time grants | Parent grants extra minutes for today, remotely, for one PC or all PCs of the child; PIN grants from devices target their PC and are recorded with the PIN used | MVP | Must | E05-F02 |
| E05-F06 | Time requests | Child requests more time from the PC; parents approve or decline in the panel | MVP | Should | E05-F05, E11-F01 |
| E05-F07 | Lock now | Parent locks a child's PCs immediately until a chosen time | MVP | Should | E05-F02 |
| E05-F08 | Policy presets | Quick presets (school day, weekend, holidays) | MVP | Could | E05-F03 |

## Stories

### E05-F01-S01 Policy engine: daily limit
Milestone: M1 | Status: Done | Depends on: E01-F01-S03

The shared, pure evaluation used by both the server and the PC.

Acceptance criteria:
- Input: policy (device limit and shared limit, each 0 to 1440 minutes per weekday or unlimited), the evaluated PC, the family day's usage in seconds per PC, the family day's grants with their target (one PC or all PCs), current instant, family IANA time zone. Output: allowed now, seconds left (or unlimited), local date, instant of the next day start. Rule: [ADR-0027](../../architecture/decisions/0027-device-and-shared-daily-limits.md).
- A public function returns the family day (local date, start, end) of an instant, so callers sum usage and grants on the same boundaries as the engine.
- No I/O, no clock access, no static state; deterministic (table tests).
- Time zone rules from NodaTime's embedded TZDB ([ADR-0028](../../architecture/decisions/0028-nodatime-time-zone-rules.md)); an unknown time zone ID is an expected error.
- Tests cover midnight rollover, DST start and end in `Europe/Berlin`, a day whose midnight is skipped, unlimited limits, limit 0, device limit versus shared limit, usage on other PCs, grants for all PCs, for this PC, and for another PC, usage over the limit, invalid inputs.

Notes: allowed time windows are M2 (E05-F01-S02). Other PCs' usage totals reach the PC in M2 (E05-F04); until then callers pass only the current PC's usage. Implemented in `GameOver.Shared.Policy` (`FamilyCalendar.Day`, `DailyLimitEngine.Evaluate`).

### E05-F02-S01 Store and edit daily limits
Milestone: M1 | Status: Done | Depends on: E05-F01-S01, E03-F02-S01, E01-F01-S09

Acceptance criteria:
- Each child has a policy with a version number; every change creates a new version (old versions kept for audit).
- The policy holds a device limit for each PC of the child and a shared limit ([ADR-0027](../../architecture/decisions/0027-device-and-shared-daily-limits.md)).
- `GET` and `PUT /api/v1/children/{id}/policy` for Owners and Admins; validation: 0 to 1440 minutes per weekday or null for unlimited, for every limit.
- New children and newly mapped PCs default to unlimited, so devices always receive a policy.
- Cross-family tests.

Notes:
- A save needs the `ETag` of the read in `If-Match`, so two parents cannot silently overwrite each other. The tag covers the version and the linked PCs, and `PUT` names exactly those PCs.
- A linked PC has an account mapped to the child, also one currently removed from the PC. A device limit ends only when a parent unlinks the PC ([ADR-0027](../../architecture/decisions/0027-device-and-shared-daily-limits.md)).
- A save without a difference creates no version. Every version is kept with its time, reason, and parent ID.
- Known limits, all on the strict side: an account that stays removed from a PC and is deleted ends the link without an event, so its hidden limit applies again if the PC is linked before the next save; a save checks after its commit that the child and its PCs are still there, so only a process that stops, a database error, or repeated conflicts between the two can leave a limit for an unlinked PC, or the policy of a child removed during that save; when the reset for an unlinked PC fails and the parent links the PC again before the retry, the PC keeps its old limit.

### E05-F02-S02 Child status for the panel
Milestone: M1 | Status: Todo | Depends on: E05-F02-S01, E06-F06-S01

The panel shows what the PC enforces without running the policy engine itself ([ADR-0017](../../architecture/decisions/0017-independent-web-panel.md)).

Acceptance criteria:
- `GET /api/v1/children/{id}/status` for Owners and Admins returns, for each PC of the child: local date, today's usage in seconds, seconds left (or unlimited), allowed now, instant of the next change. Values come from the shared policy engine on the server with the stored usage, grants, and family time zone.
- Same results as the engine for the same inputs (test); cross-family test.

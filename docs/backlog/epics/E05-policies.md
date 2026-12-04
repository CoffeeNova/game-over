# E05 Screen time policies

Goal: parents define when and how long each child may use PCs; the same rules are evaluated identically on the server and on the PC.

Architecture: [overview](../../architecture/overview.md) sections 6.5, 7, 8.2 to 8.4.

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E05-F01 | Policy engine | Shared deterministic library: inputs (rules, limit mode, usage, grants, server time, time zone), outputs (allowed now, time left, next change). Exhaustive unit tests including DST changes and midnight | MVP | Must | E01-F01 |
| E05-F02 | Daily limits | Daily limit per weekday per child; versioned policy storage | MVP | Must | E05-F01, E03-F02 |
| E05-F03 | Allowed time windows | One or more allowed windows per weekday | MVP | Must | E05-F02 |
| E05-F04 | Limit mode | Per-child setting: shared across PCs (default) or per PC; server provides other devices' totals in the sync payload | MVP | Must | E05-F02, E06-F06 |
| E05-F05 | Extra time grants | Parent grants extra minutes for today, remotely; PIN grants from devices are recorded with the PIN used | MVP | Must | E05-F02 |
| E05-F06 | Time requests | Child requests more time from the PC; parents approve or decline in the panel | MVP | Should | E05-F05, E11-F01 |
| E05-F07 | Lock now | Parent locks a child's PCs immediately until a chosen time | MVP | Should | E05-F02 |
| E05-F08 | Policy presets | Quick presets (school day, weekend, holidays) | MVP | Could | E05-F03 |

## Stories

### E05-F01-S01 Policy engine: daily limit
Milestone: M1 | Status: Todo | Depends on: E01-F01-S03

The shared, pure evaluation used by both the server and the PC.

Acceptance criteria:
- Input: policy (daily limit per weekday, limit mode), today's usage in seconds, today's grants, current instant, family IANA time zone. Output: allowed now, seconds left, local date, instant of the next day boundary.
- No I/O, no clock access, no static state; deterministic (property-based or table tests).
- Tests cover midnight rollover, DST start and end in `Europe/Berlin`, a day without a configured limit (unlimited), limit 0, grants added on top of the limit.

Notes: allowed time windows are M2 (E05-F01-S02). Shared mode inputs from other devices are M2.

### E05-F02-S01 Store and edit daily limits
Milestone: M1 | Status: Todo | Depends on: E05-F01-S01, E03-F02-S01

Acceptance criteria:
- Each child has a policy with a version number; every change creates a new version (old versions kept for audit).
- `GET` and `PUT /api/v1/children/{id}/policy` for Owners and Admins; validation: 0 to 1440 minutes per weekday or null for unlimited.
- New children get a default policy (unlimited) so devices always receive a policy.
- Cross-family tests.

### E05-F02-S02 Child status for the panel
Milestone: M1 | Status: Todo | Depends on: E05-F02-S01, E06-F06-S01

The panel shows what the PC enforces without running the policy engine itself ([ADR-0017](../../architecture/decisions/0017-independent-web-panel.md)).

Acceptance criteria:
- `GET /api/v1/children/{id}/status` for Owners and Admins returns: local date, today's usage in seconds, seconds left (or unlimited), allowed now, instant of the next change. Values come from the shared policy engine on the server with the stored usage, grants, and family time zone.
- Same results as the engine for the same inputs (test); cross-family test.

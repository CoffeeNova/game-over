# ADR-0010: Offline-first client with push-as-nudge sync

Status: Proposed

## Context

PCs lose connectivity; the server is a single VM without high availability. Enforcement must never depend on the server being reachable, and a child with time left must never be blocked by an outage.

## Decision

- The Windows service enforces the last known policy indefinitely when offline.
- Usage intervals and events are stored locally and uploaded idempotently (client-generated IDs and sequence numbers).
- The server pushes small nudges over SignalR; the client then pulls the full sync payload over REST. The client also syncs every 5 minutes and at startup.
- The sync payload includes server time and the family time zone; the client uses them with a monotonic clock for day boundaries.

## Alternatives

- Server-authoritative enforcement: fails offline.
- Push full state over SignalR: duplicate code paths, lost messages lose state.

## Consequences

- One sync endpoint and one code path for state.
- Cross-device daily limits are eventually consistent; small overruns are accepted.

## Update 2026-12-25: time on the PC

Owner decisions. Principle: a child loses time only through the parents' rules, never through a fault of the clock or of Game Over.

- Current time: the service keeps an anchor in memory, a UTC time and the uptime of Windows at that moment. Now is the anchor plus the uptime passed since. The uptime includes sleep and hibernation ([interrupt time](https://learn.microsoft.com/en-us/windows/win32/sysinfo/interrupt-time), read with `GetTickCount64`), unlike the clock that measures usage ([ADR-0005](0005-windows-client-service-agent.md)). `Environment.TickCount64` is not used: its behavior during sleep was not checked.
- Start: the anchor is the later of the PC's clock and the stored last known moment, so a clock that fell back gives no new daily limit. The PC's clock is read only here, so the error of a run is one constant.
- Every start of the service, after a reboot or not, is unverified until server time arrives. After a start without a connection the PC's clock is trusted, also when it shows tomorrow: children rarely stay offline for long.
- Server time replaces the anchor. The first one also fixes the correction of the run, and usage recorded in that run with unverified time is moved by it, even when this uses up today's limit at once. Records of earlier runs stay, because their error is unknown. The network delay of the server time is ignored.
- The last known moment and the family time zone are one row of the local database. Accounting writes the moment when it differs by a minute or more, sync writes it always. It moves back only while the time is verified, so a failed read at start cannot replace it with the time of a wrong PC clock.
- The family's day is unknown before the first sync, and when the time zone is unknown to this version. Nothing may be blocked because of it.
- Usage is divided by day when it is summed, with one function for server and PC (`FamilyDay.Overlap`).
- A block is never sudden: when time runs out unexpectedly during use (moved records, a sync, a changed limit), the child is warned first and gets time to leave the game.

| Approach to the day boundary | Trade-off | Outcome |
|---|---|---|
| Store whole intervals, compute the share of a day when summing | Moved records and a changed time zone need no extra work. Consumers call the shared function instead of adding durations | Chosen |
| Split the interval at midnight when recording | Simple sums, but moved records and a changed time zone need a new split | Rejected |
| Store the local date in the interval | Simplest query, but the date must be recomputed on every change, and the server must trust it | Rejected |

Accepted limits:

- Offline with a wrong clock that is behind: each start continues from the last known moment, so days pass only while the PC runs, and a new daily limit can come late. Ends with the next sync.
- Offline after the clock was ahead once: the last known moment is ahead too, with the same effect until the next sync.
- For up to one accounting step after server time arrives, today's usage does not include the moved records.
- A run that ends before server time arrives keeps its times forever.

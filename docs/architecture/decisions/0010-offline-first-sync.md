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

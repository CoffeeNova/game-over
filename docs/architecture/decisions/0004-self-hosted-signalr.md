# ADR-0004: SignalR hosted inside the API process

Status: Accepted

## Context

Devices and the parent panel need near-instant updates (policy changes, time requests, device status). Azure SignalR Free allows 20 concurrent connections; Standard costs $1.61 per unit per day ([pricing](https://azure.microsoft.com/en-us/pricing/details/signalr-service/)). Expected load: ~60-70 connections.

## Decision

ASP.NET Core SignalR runs in the API process at `/hubs/family`. Groups per family (parents) and per device. Messages are nudges (`SyncRequired`, `TimeRequestCreated`, `DeviceStatusChanged`), never the source of truth; clients fetch state through REST.

## Alternatives

- Azure SignalR Service: over budget, Azure-specific.
- Polling only: simpler but slow feedback or many requests.
- Separate realtime container: more memory and a broker for no benefit at this scale.

## Consequences

- No extra cost.
- With more than one API instance, a Redis backplane or Azure SignalR becomes necessary (configuration change).
- Because messages are nudges, lost messages only delay updates until the next periodic sync.

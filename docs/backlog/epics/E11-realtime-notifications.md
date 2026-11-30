# E11 Realtime and notifications

Goal: changes reach devices and parents within seconds; important events reach parents by email.

Architecture: [ADR-0004](../../architecture/decisions/0004-self-hosted-signalr.md), [ADR-0010](../../architecture/decisions/0010-offline-first-sync.md).

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E11-F01 | SignalR hub | `/hubs/family`, token auth for parents and devices, groups per family and per device, nudges from integration events, scope checks | MVP | Must | E02-F05 |
| E11-F02 | Transactional email | Provider selection (free tier, EU processing), templates in English and Russian: verification, reset, invitation, tamper alert, time request | MVP | Must | E01-F01 |
| E11-F03 | Notification preferences | Per parent: which events trigger email | MVP | Should | E11-F02 |

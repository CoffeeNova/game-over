# E04 Device enrollment

Goal: parents pair Windows PCs with the family and map each Windows account to a child.

Architecture: [overview](../../architecture/overview.md) section 8.1, [ADR-0008](../../architecture/decisions/0008-identity-openiddict.md), [ADR-0024](../../architecture/decisions/0024-external-parent-identity-provider.md) (device credentials stay on OpenIddict in the API, independent of the parent identity provider).

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E04-F01 | Device pairing | Device code shown on the PC, parent confirms in the panel, device-bound credential issued and stored with DPAPI | MVP | Must | E02-F05, E06-F01 |
| E04-F02 | Windows account mapping | Device reports local accounts (SID, name, is-admin); parent maps accounts to child profiles or leaves them unmanaged; new accounts reported later | MVP | Must | E04-F01, E03-F02 |
| E04-F03 | Device list and status | Rename device, online state, last seen, client version, current active child | MVP | Must | E04-F01, E11-F01 |
| E04-F04 | Unpair device | Revoke the device credential from the panel; device stops enforcing and shows "unpaired" | MVP | Must | E04-F01 |
| E04-F05 | Admin account warning | Persistent warning when a mapped child account has Windows admin rights, with a guide to fix it | MVP | Must | E04-F02 |

## Stories

### E04-F01-S01 Device registry
Milestone: M1 | Status: Todo | Depends on: E02-F05-S03

Acceptance criteria:
- Confirming a device code creates a Device in the Devices module (family, name given by the parent, platform `Windows`, created at).
- The device can read its own record (`GET /api/v1/devices/me`) and report OS and client version; it cannot read other devices (test).

### E04-F01-S02 Confirm pairing endpoint
Milestone: M1 | Status: Todo | Depends on: E04-F01-S01

Acceptance criteria:
- `POST /api/v1/devices/pairings` with user code and device name, callable by Owners and Admins only; returns the new device.
- Invalid, expired, or already used codes return the same error (no oracle); tested.

### E04-F01-S03 Pairing on the PC
Milestone: M1 | Status: Todo | Depends on: E06-F05-S01, E07-F07-S01

Acceptance criteria:
- An unpaired service requests a device code, publishes it to agents running in administrator sessions, and polls the token endpoint at the interval returned by the server.
- On success the refresh token is stored with DPAPI (machine scope) in protected storage; the service switches to paired mode without restart.
- Expired codes are renewed automatically while unpaired.

### E04-F02-S01 Account inventory endpoint
Milestone: M1 | Status: Todo | Depends on: E04-F01-S01

Acceptance criteria:
- `PUT /api/v1/devices/me/accounts` replaces the device's account list (SID, display name, is-admin); unknown SIDs are added as unmapped; missing SIDs are marked removed, not deleted.
- Parents map or unmap an account to a child of the same family (`PUT /api/v1/devices/{id}/accounts/{sid}`); mapping to a child of another family fails (test).

### E04-F02-S02 Account inventory on the PC
Milestone: M1 | Status: Todo | Depends on: E04-F01-S03

Acceptance criteria:
- The service enumerates local user profiles that can sign in interactively (local and Microsoft accounts), resolves SID, display name, and membership in the local Administrators group, and uploads the list after pairing and on change.
- Built-in and service accounts are excluded (unit test with fixture data).

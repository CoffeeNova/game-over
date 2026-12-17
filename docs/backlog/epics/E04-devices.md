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

Notes on E04-F04: unpairing must cover a device whose PC never read its pairing result, leaving an active identity without a key holder. The operational process must also cover residual provider machine users without an Identity row or a key holder.

## Stories

### E04-F01-S01 Device registry and pairing codes
Milestone: M1 | Status: In progress | Depends on: E02-F05-S03

Pairing is shaped like the device authorization grant ([RFC 8628](https://www.rfc-editor.org/rfc/rfc8628)), but the API issues the codes and the identity provider issues the tokens ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)).

Acceptance criteria:
- The PC starts pairing anonymously with its RSA public key, OS, and client version: the API returns a pairing ID, an 8-character user code from an unambiguous alphabet, the expiry (10 minutes), and the polling interval. Starting is rate limited per client IP.
- Polling returns pending, expired, or, after confirmation, the device's identity at the provider (subject, token endpoint, and the scopes to request, from configuration). The response never contains a secret.
- Confirming a code (E04-F01-S02) creates a Device in the Devices module (family, name given by the parent, platform `Windows`, created at) and its machine identity (E02-F05-S03); a code works once.
- The device can read its own record (`GET /api/v1/devices/me`) and report OS and client version; it cannot read other devices (test).

Notes: PR 1 delivered the device registry and device endpoints; this branch supplies anonymous start and poll, single-use domain and database guards, and cleanup. Work is in progress on the provisioning and compensation protocol for S02; the PC flow belongs to S03. Start allows 20 requests per network per 10 minutes; poll allows 600 per network and then 30 per pairing ID per minute. The configurable pending ceiling defaults to 2000. Codes expire after 10 minutes; the returned poll interval is 5 seconds. The owner-requested security review and accepted PostgreSQL duplicate-key logging exception are recorded in [security and privacy](../../architecture/security-and-privacy.md#4-authentication-and-authorization).

Manual check: Bruno CLI 4.4.0 against an isolated local API and migrated PostgreSQL returned `201` for start, then `200` with `pending` and interval `5` for poll. The CLI output contained no pairing code. Confirmation and paired polling await S02.

### E04-F01-S02 Confirm pairing endpoint
Milestone: M1 | Status: Todo | Depends on: E04-F01-S01

Acceptance criteria:
- `POST /api/v1/devices/pairings` with user code and device name, callable by Owners and Admins only, for their own family; returns the new device (cross-family test).
- Before confirming, the panel can show what the PC reported at the start (OS, client version, start time), so a parent can notice a code from a foreign PC ([RFC 8628 section 5.4](https://www.rfc-editor.org/rfc/rfc8628#section-5.4)).
- Invalid, expired, or already used codes return the same error (no oracle); tested.
- User code entry is rate limited (10 attempts per 10 minutes per parent); tested.
- Confirming writes into Devices and Identity (E02-F05-S03) and is not atomic: use the S01 claim and compensation protocol so a failure between the two leaves no paired device without an identity and no authorized identity without a device (tests with a failing fake adapter).

Notes: require `VerifiedParent` Owners or Admins; limit failed confirmations per parent, per client network, and globally, with a high global limit and a warning when it is reached. Map an `xmin` concurrency conflict to the same error as an expired or used code. Commit `Claim`, call Identity `Create` with a `CreateBudget` cancellation token, then save `Device.Create` and `Complete` in one Devices transaction. Compensate failures and uncertain commits only through `PairingCompensator`; a repeated confirmation after a lost response returns the same `PairingUnavailableError`. Apply `Device.Create` name restrictions against control and bidirectional formatting characters to the panel input. The preview is a weak signal: the PC controls OS and client version; only the start time is reliable.

### E04-F01-S03 Pairing on the PC
Milestone: M1 | Status: Todo | Depends on: E06-F05-S01, E07-F07-S01

Acceptance criteria:
- An unpaired service generates an RSA key pair; the private key is stored with DPAPI (machine scope) in protected storage and never leaves the PC.
- The service starts pairing with the public key, publishes the code to agents running in administrator sessions, and polls at the interval returned by the API.
- On success it gets access tokens from the identity provider with the JWT profile grant ([RFC 7523](https://www.rfc-editor.org/rfc/rfc7523)), retries briefly while the new key becomes usable, renews tokens before they expire, and switches to paired mode without restart.
- Expired codes are renewed automatically while unpaired.

Notes: stop automatic renewal 24 hours after the first start until an administrator restarts pairing on the PC, and test the stop. Show codes only in administrator sessions, never in a child's session. Back off when start returns `503`. Renew a code only after `expired` or `404` for its pairing ID; do not infer expiry from PC time or reject `pending` because the original expiry has passed.

### E04-F02-S01 Account inventory endpoint
Milestone: M1 | Status: Todo | Depends on: E04-F01-S01

Acceptance criteria:
- `PUT /api/v1/devices/me/accounts` replaces the device's account list (SID, display name, is-admin); unknown SIDs are added as unmapped; missing SIDs are marked removed, not deleted.
- Parents map or unmap an account to a child of the same family (`PUT /api/v1/devices/{id}/accounts/{sid}`); mapping to a child of another family fails (test).
- On `ChildProfileRemoved`, unmap the child's device accounts without changing other mappings (test). Account for lost events with an idempotent reconciliation job or a durable outbox decision before relying on the event alone.

### E04-F02-S02 Account inventory on the PC
Milestone: M1 | Status: Todo | Depends on: E04-F01-S03

Acceptance criteria:
- The service enumerates local user profiles that can sign in interactively (local and Microsoft accounts), resolves SID, display name, and membership in the local Administrators group, and uploads the list after pairing and on change.
- Built-in and service accounts are excluded (unit test with fixture data).

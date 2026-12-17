# Device registry and pairing codes: design

Story: [E04-F01-S01](../../backlog/epics/E04-devices.md#e04-f01-s01-device-registry-and-pairing-codes). Architecture: [overview](../../architecture/overview.md) section 8.1, [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md), [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md), [ADR-0013](../../architecture/decisions/0013-expected-errors-as-unions.md), [ADR-0022](../../architecture/decisions/0022-scheduled-jobs-as-container-jobs.md), [security-and-privacy](../../architecture/security-and-privacy.md) sections 4, 5, 7. Builds on E02-F05-S03 (device identities) and E02-F05-S04 (device tokens).

Revised on 2026-12-15 after a builder check and an AppSec review requested by the owner (findings H1 to H3, M1 to M5, L1 to L5; see "Security review" at the end) and the owner's decisions on it.

The owner subsequently approved the claim, compensation, and two-phase revocation protocol below. Its requirements supersede the earlier confirmation and retention design.

## Intent

A Windows PC that is not yet paired starts pairing anonymously with the RSA public key it generated, gets a short code to show to a parent, and polls until a parent confirms the code (E04-F01-S02). After confirmation the poll returns what the PC needs for the JWT profile grant at the identity provider. A paired PC reads its own device record and reports its OS and client version. Pairing is shaped like the device authorization grant ([RFC 8628](https://www.rfc-editor.org/rfc/rfc8628)), but the API issues the codes and the identity provider issues the tokens.

## Goals

- Device registry in the Devices module: the `Device` aggregate and its table, created by confirmation in S02.
- Pairing requests: start, poll, single-use confirmation in the domain and in the database, retention.
- Device endpoints `GET /api/v1/devices/me` and `PUT /api/v1/devices/me/client`.
- Rate limits on the anonymous endpoints that work for several PCs behind one IP (a home with several children, CGNAT) and a global ceiling that protects the database.
- A trusted proxy setting, empty by default, so the per-IP limits can see the real client IP behind the Container Apps ingress once E01-F05 verifies it there.
- Requirements for S02 and S03 that this design's risk analysis depends on, written into their backlog notes.

## Non-goals

- Confirming a code: the command, the endpoint `POST /api/v1/devices/pairings`, the preview for the panel, and the code entry rate limits (E04-F01-S02). S01 supplies the pairing transitions, compensation, identity revocation, and registration gate used by S02.
- Pairing on the PC (E04-F01-S03), account inventory (E04-F02), device list and rename (E04-F03), unpairing (E04-F04).
- The trusted networks for Azure and their verification on the deployed `dev` (E01-F05, note added by this story).
- A distributed rate limiter for several API replicas (stage 2 of the scaling path).
- Proof of possession of the private key at start (AppSec M4, owner decision 4, see Security review).

## Anti-goals

- A pairing ID or poll response that works as a credential. Tokens come only from the provider with the PC's private key.
- Storing a provider subject in the Devices module (ADR-0024): the poll reads the identity through `IDeviceIdentities.Find`.
- Logging the user code, the public key, the client IP, the device name, the OS version, or the client version.
- A second implementation of the public key check outside Identity.
- Trusting `X-Forwarded-For` by default.
- A uniqueness rule on public keys without proof of possession: a public key is not a secret, so such a rule would let an attacker register a victim PC's key first and block its pairing (owner decision 4).

## Constraints

- Identity already offers `IDeviceIdentities` (`Create`, `Find`, `Deactivate`) in `GameOver.Identity.Contracts.Devices`; `Find` returns only active identities as `DeviceIdentityModel` (device ID, subject, key ID, token endpoint, assertion audience, scopes).
- The public key rules live in `GameOver.Identity.Domain.Devices.DevicePublicKey` (PEM SubjectPublicKeyInfo, RSA 2048 to 4096 bits, at most 2048 characters, normalized on parse).
- Device tokens are checked by the `DeviceBearer` scheme and the `DeviceToken` policy (`DevicePolicies` in Identity `Contracts`); the caller is `DeviceCaller(DeviceId)` in `ICallerContext`, and the family scope comes from the registry row.
- `POST /api/v1/devices/pairings` is reserved by the backlog for confirmation (S02).
- No rate limiting and no forwarded headers handling exist in the code yet. The ASP.NET Core rate limiter (`Microsoft.AspNetCore.RateLimiting`) and forwarded headers middleware are part of the shared framework: no new package.
- The `cleanup` container job runs hourly (E01-F05, ADR-0022), so a retention of one hour means one to two hours in practice.
- The dev compose runs the API without a proxy in front of it; only Zitadel is behind Traefik.

## Approaches

Owner decisions of 2026-12-15 (chat):

1. Scope split with S02. S01 builds the domain, data, start, poll, device endpoints, compensation, and Identity revocation. S02 builds the confirmation command and endpoint using those primitives. Integration tests create a completed pairing with a test helper.
2. Client IP behind the ingress. Chosen: 2, the per-IP limits plus forwarded headers handling, off by default, tested now; the Azure values and their verification go to E01-F05. Rejected: 1, limits on `RemoteIpAddress` only with all header handling deferred. A local proxy cannot show how the Container Apps ingress sets `X-Forwarded-For`, how many hops it adds, or whether the container is reachable around it.
3. Rate limit numbers, revised by the owner's question about several PCs in one home: the poll limit is per pairing, not per IP, with a wide per-IP cap.
4. AppSec review decisions: see "Security review".

## Design

### Domain (`GameOver.Devices.Domain`)

`Devices/Device` (aggregate root, `IFamilyOwned`):

| Field | Type | Notes |
|---|---|---|
| `Id` | `Guid` | from `Entity` (v7) |
| `FamilyId` | `Guid` | family scope |
| `Name` | `string` | 1 to 60 characters, trimmed; given by the parent in S02 |
| `Platform` | `DevicePlatform` | enum, only `Windows` |
| `OsVersion` | `string` | 1 to 100 characters, client text allowlist |
| `ClientVersion` | `string` | 1 to 50 characters, client text allowlist |
| `CreatedAt` | `DateTimeOffset` | UTC from `TimeProvider` |

- `static DeviceCreateResult Create(Guid familyId, string name, DevicePlatform platform, string osVersion, string clientVersion, DateTimeOffset now)`, `union DeviceCreateResult(Device, ValidationError)`. Used by S02 and by the test helper. The device ID is created by `Entity` before Identity is called, so S02 can pass it to `IDeviceIdentities.Create`. Name validation in S01: length and trimming, plus no control characters (Unicode category `Cc`) and no bidirectional formatting characters (U+200E, U+200F, U+202A to U+202E, U+2066 to U+2069), because the name is shown to other parents (AppSec M1).
- `ReportClient(string osVersion, string clientVersion)` validates and replaces both values; returns a union with `ValidationError` or a nullable error (builder's call within the style rules; no placeholder return).
- Client text allowlist (AppSec M1): `OsVersion` and `ClientVersion` match `^[0-9A-Za-z .()_+-]+$` within their lengths. The PC controls these values, and the panel shows them to a parent before confirming (S02), so they cannot carry look-alike text, control, or bidi characters. Checked in the domain (`Device`, `Pairing.Start`), not only at the edge, because `ReportClient` and the test helper do not pass the edge. The pattern and lengths are constants in one domain type (for example `ClientText`) used by both aggregates.

`Pairing/Pairing` (aggregate root, not family-owned: it has no family before confirmation, and after confirmation the device holds the family):

| Field | Type | Notes |
|---|---|---|
| `Id` | `Guid` | from `Entity` (v7); the pairing ID returned to the PC |
| `UserCode` | `string` | 8 characters, stored without the separator, unique |
| `PublicKey` | `string` | normalized PEM from Identity |
| `OsVersion`, `ClientVersion` | `string` | as reported at start, same rules as `Device` |
| `StartedAt`, `ExpiresAt` | `DateTimeOffset` | `ExpiresAt = StartedAt + 10 min` |
| `DeviceId` | `Guid?` | set by `Claim`; unique when not null |
| `ClaimedAt` | `DateTimeOffset?` | set by `Claim` |
| `CompletedAt` | `DateTimeOffset?` | set by `Complete` |
| `FailedAt` | `DateTimeOffset?` | set by `Abandon` |
| `RevokedAt` | `DateTimeOffset?` | set on a failed pairing after Identity commits the tombstone |

- `static PairingStartResult Start(UserCode code, string publicKey, string osVersion, string clientVersion, DateTimeOffset now)`, `union PairingStartResult(Pairing, ValidationError)` (the key arrives already normalized by Identity).
- State is `Pending` or `Expired` before claim, `Provisioning` after claim and before completion or failure, `Completed` after completion, and `Failed` after abandonment. `Completed` and `Failed` are mutually exclusive terminal states. The provisioning deadline is `ClaimedAt + ProvisioningLifetime`.
- `Claim` records the device ID before Identity creation. `Complete` records completion in the transaction that creates the device. `Abandon` records failure, and `MarkRevoked` records that Identity committed the tombstone. All transitions use the pairing's `xmin` concurrency token.
- `UserCode` value type: alphabet `BCDFGHJKLMNPQRSTVWXZ` ([RFC 8628 section 6.1](https://www.rfc-editor.org/rfc/rfc8628#section-6.1), 20 consonants, 20^8 values, about 34.6 bits), length 8, `Display` form `XXXX-XXXX`. `Parse` (normalizes case, removes `-` and spaces) is built here for S02 and unit-tested. Generated through a port (`IUserCodeGenerator`) so tests can fix the value; the production implementation uses `RandomNumberGenerator.GetInt32`, and a test checks that the production registration resolves to it (AppSec L2).
- Expiry 10 minutes and poll interval 5 seconds are constants (`Pairing.Lifetime`, `Pairing.PollInterval`); the interval is returned to the PC, so the client never hard-codes it.

### Identity contract change

New in `GameOver.Identity.Contracts.Devices`: `IDevicePublicKeys` with `DevicePublicKeyCheckResult Normalize(string publicKey)`, `union DevicePublicKeyCheckResult(NormalizedDevicePublicKey, ValidationError)` where `NormalizedDevicePublicKey(string Pem)`. Implemented in `Identity.Application` over `DevicePublicKey.Parse`, registered in Identity's bootstrap. Reason: the key check is a security check owned by Identity, so Devices calls it instead of re-implementing it; the pairing stores the normalized PEM, so S02 passes exactly the form `IDeviceIdentities.Create` stores and its idempotency holds. Names are the builder's call within the rules.

`IDeviceIdentities` also exposes blocking `Revoke` and nonblocking `TryRevoke`. Both create a permanent tombstone and deactivate any local identity in a transaction under the same per-device advisory lock as `Create`; `Create` checks the tombstone before contacting the provider. `TryRevoke` returns busy instead of waiting for that lock. The transaction contains no provider call.

Identity's cleanup job deactivates machine users by device ID without holding the request lock. It marks provider cleanup complete only after a successful pass at least `InFlightBound` after tombstone creation. A provider failure leaves that Identity cleanup marker unset and eligible for retry; it does not undo the committed tombstone or the failed pairing's `RevokedAt`. A `400` followed by a stale lookup must not be interpreted as proof of deactivation.

`IDeviceRegistrations` lives in Identity.Contracts. Devices.Application implements the cross-module adapter and uses a Devices-owned port implemented in Infrastructure for an uncached read by device ID and family ID. Device token authorization requires both an active identity and a matching registration.

The complete `IDeviceIdentities.Create` path was measured sequentially against the isolated dev-compose Zitadel v4.22.0 and a migrated PostgreSQL 18 Testcontainer on one Windows host. After five warm-ups, 200 samples gave p50 266.7 ms, p95 423.8 ms, p99 904.8 ms, and maximum 1191.7 ms; all 205 generated provider users were individually deleted. The host had eight logical processors, Docker 29.4.2, and .NET SDK 11.0.101. This is a local, lightly loaded sample, not a deployment load test or a proven provider-processing bound.

Use management HTTP total timeout 5 seconds and attempt timeout 2 seconds, both above the observed p99 for the whole Create path. Set `CreateBudget` to 30 seconds, over 33 times the observed p99 and enough for several bounded management calls. Set `ProvisioningLifetime` to 60 seconds: 30 seconds for Create, 20 seconds for Complete, and a 10-second clock-skew allowance. Set `InFlightBound` to 60 seconds, twelve times the management total timeout. Set abandonment `lock_timeout` to 5 seconds, over five times the observed whole-Create p99. The allowances are engineering margins, not measured worst-case guarantees; warn and count budget overruns and reassess under deployment load.

One isolated-provider probe observed `200` for the first deactivate by ID, `400` for a repeated deactivate, a subsequent `200` lookup reporting `USER_STATE_INACTIVE`, and `404` when deactivating an unknown ID. This is an observation of one run, not a general consistency guarantee.

### Application (`GameOver.Devices.Application`)

Vertical slices:

- `Pairing/StartPairing/`: `StartPairingCommand(PublicKey, OsVersion, ClientVersion)`, handler, `union StartPairingResult(PairingStartedModel, ValidationError, PairingCapacityError)`. Steps:
  1. Check the global ceiling: count pending pairings (not confirmed, `expires_at > now`) through a specification; at the configured maximum return `PairingCapacityError` and log a Warning (no values besides the configured maximum).
  2. Normalize the key through `IDevicePublicKeys`; validate the client texts.
  3. Generate a code, start the pairing, add it.
  4. Return the ID, display code, expiry, and interval.
  
  The count and the insert are not serialized, so concurrent starts can pass the ceiling by a few rows; that is accepted (the ceiling protects storage, not an exact number). Code collision: the unique index makes the save fail; infrastructure maps the specific unique violation, and the handler retries with a new code up to 3 times, then throws (about 1 in 10^7 per attempt at the ceiling).
- `Pairing/GetPairingStatus/`: the query reads without writing. Provisioning before its deadline returns pending with the provisioning deadline. For overdue provisioning, the endpoint invokes the abandonment attempt in a fresh scope and repeats the query once; a concurrency conflict is an expected result. Completed reads `IDeviceIdentities.Find(deviceId)` and returns paired only for an active identity. Failed and expired pairings return expired.
- A shared pairing compensator reads committed state in a fresh scope: completed succeeds without revocation; failed is revoked; provisioning is abandoned before revocation. After an `xmin` conflict it rereads once; on abandonment timeout it does not revoke and returns service unavailable. Poll and cleanup use this compensator, as must S02.
- `Devices/GetCurrentDevice/`: query, handler, `union GetCurrentDeviceResult(DeviceModel, NotFoundError)`. Reads by the caller's device ID from `ICallerContext` (`DeviceCaller`), through the family-filtered repository and a specification by ID.
- `Devices/ReportClient/`: command with OS and client version, handler, `union ReportClientResult(DeviceModel, ValidationError, NotFoundError)`.
- A re-export of the device policy in `Devices.Application`, named so it does not clash with Identity's `DevicePolicies` (for example `DeviceAccessPolicies.DeviceToken`), per the backend rule on policies of other modules.
- Mapping with Mapperly (`DeviceMapper`, `PairingMapper`).

Specifications: `PairingById`, `DeviceById`, `PendingPairingsAt(now)` for the count.

Option `PairingOptions` (owner decision of 2026-12-15: the ceiling is configurable), section `Devices:Pairing`, bound from environment variables:

- `MaxPending` (`int`, default 2,000), validated at start to be at least 1 (`ValidateOnStart`); `Devices__Pairing__MaxPending`.
- Added to each `launchSettings.json` profile whose command reads it (the API and the `migrate` and `cleanup` commands validate all start-validated options) with the value 2000, and to the settings table in local development.
- The rate limits, the code lifetime, and the poll interval stay constants.

### Data (`GameOver.Devices.Infrastructure`)

- `DevicesDbContext` maps `devices` and `pairings`. The device registry migration remains separate from `AddPairings`.
- `devices.devices`: `id`, `family_id`, `name` varchar(60), `platform` (string conversion), `os_version` varchar(100), `client_version` varchar(50), `created_at`. Index on `family_id`.
- `devices.pairings`: `id`, `user_code` char(8) unique, `public_key` varchar(2048), `os_version` varchar(100), `client_version` varchar(50), `started_at`, `expires_at`, `device_id`, `claimed_at`, `completed_at`, `failed_at`, and `revoked_at`; the last five are nullable. The device ID has a filtered unique index. The owner confirmed that `AddPairings` was not applied in a deployed environment, so that migration may be updated in place.
- The `xmin` token protects every transition, including concurrent completion and abandonment. The filtered unique index on `device_id` is a second guard. Pairings are not family-owned. S02 maps concurrency conflicts to `PairingUnavailableError`.
- No client IP is stored.
- Cleanup abandons overdue provisioning and tries to revoke failed pairings without waiting for the Identity lock. Busy entries remain for the next run. Expected per-entry failures are logged and do not stop processing other entries; failed runs are surfaced.
- Delete unclaimed pairings one hour after expiry, completed pairings 24 hours after completion, and failed pairings one hour after revocation. Never delete failed pairings without revocation; warn with the pairing ID when they are over 24 hours old. Each deletion remains batched and idempotent.

### API (`GameOver.Devices.Api`)

| Endpoint | Auth | Responses |
|---|---|---|
| `POST /api/v1/devices/pairing-requests` | anonymous, rate limit `PairingStart`, body at most 8 KB | `201` `PairingRequestResponse` (`pairingId`, `userCode` in display form, `expiresAt`, `interval` in seconds), `400` validation problem, `413`, `429` with `Retry-After`, `503` with `Retry-After` at the global ceiling |
| `GET /api/v1/devices/pairing-requests/{pairingId:guid}` | anonymous, rate limit `PairingPoll` | `200` `PairingStatusResponse` (`status`: `pending`, `expired`, `paired`; `expiresAt` and `interval` for pending; `identity` for paired: `deviceId`, `subject`, `keyId`, `tokenEndpoint`, `assertionAudience`, `scopes`), `404`, `429`, `503` if abandonment times out |
| `GET /api/v1/devices/me` | `DeviceToken` | `200` `DeviceResponse` (`id`, `name`, `platform`, `osVersion`, `clientVersion`, `createdAt`), `401`, `404` |
| `PUT /api/v1/devices/me/client` | `DeviceToken`, rate limit `DeviceReport` | `204`, `400`, `401`, `404`, `429` |

- Requests and responses are records in `GameOver.Shared.Contracts.Devices`, validated with DataAnnotations at the edge (`services.AddValidation()` in the Devices Api bootstrap), including the client text pattern; the domain checks it again.
- The body limit on the start endpoint comes from request size metadata on the endpoint; the builder confirms that the minimal API honors it and covers it with a test (Kestrel's default is about 30 MB).
- The two anonymous endpoints are added to the anonymous allowlist of the endpoint authorization test.
- The pairing ID is not a secret: it shows a status and, after confirmation, public data (subject, key ID, endpoints, scopes) that is useless without the PC's private key. A v7 GUID has at least 62 random bits (RFC 9562), so IDs are not enumerable.
- The host maps the Devices endpoints (`MapDevicesEndpoints`) and adds the Devices module if not yet added.

### Rate limits

| Policy | Partition | Limit | Why |
|---|---|---|---|
| `PairingStart` | client network | 20 per 10 minutes, fixed window | each unpaired PC starts once and renews about every 10 minutes for at most 24 hours (S03), so 20 PCs behind one address pair at the same time |
| `PairingPoll` (first) | client network | 600 per minute | about 50 polling PCs behind one address; stops one address from spraying random IDs |
| `PairingPoll` (second) | pairing ID (route value) | 30 per minute | the PC polls every 5 s (12 per minute) plus retries; PCs behind one address do not share it |
| `DeviceReport` | device ID from `ICallerContext` | 6 per minute | security and privacy section 5 asks for limits per device |

- Client network (AppSec H2): an IPv4 address as is; an IPv4-mapped IPv6 address (`::ffff:a.b.c.d`) as its IPv4 address; any other IPv6 address as its /64 prefix ([RFC 7421](https://www.rfc-editor.org/rfc/rfc7421)). A request without a remote IP (in-process test server) falls into one shared partition; tests set the IP explicitly.
- Built with the ASP.NET Core rate limiter (`AddRateLimiter`, named policies, `PartitionedRateLimiter.CreateChained` for the poll). Policies are registered by the Devices Api bootstrap. Every policy has `QueueLimit = 0` (AppSec M5); `RejectionStatusCode = 429` and `Retry-After` from the lease metadata.
- Chain order for the poll: the client network limiter first. `PartitionedRateLimiter.CreateChained` stops at the first refused lease, so a request refused by the network limit creates no partition for its pairing ID; each network adds at most 600 pairing partitions a minute.
- Partition memory: the default partitioned limiter removes a partition once its limiter has been idle for more than 10 seconds; a fixed window limiter reports idle only after its window replenishes, so a partition lives at most its window plus about 10 seconds ([DefaultPartitionedRateLimiter source](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Threading.RateLimiting/src/System/Threading/RateLimiting/DefaultPartitionedRateLimiter.cs)).
- Pipeline position: `UseRateLimiter()` runs after `UseAuthentication`, `UseAuthorization`, and `UseFamilyScope`, because `DeviceReport` partitions by the device ID from `ICallerContext` (AppSec, clarification of M5). The anonymous policies do not depend on that order.
- In-memory: limits are per API instance, enough for one replica (scaling stage 0).
- Limits are constants next to the policies, not settings.

### Trusted proxies (owner decision 3)

- Host option `Proxy:TrustedNetworks`: a list of CIDR ranges, empty by default, bound from environment variables (`Proxy__TrustedNetworks__0`, ...). Each `launchSettings.json` profile that reads it leaves it empty; the settings table in local development lists it. Start validation refuses an entry that is not a CIDR range.
- Empty: the forwarded headers middleware is not added, and `X-Forwarded-For` is ignored, including from loopback.
- Not empty: `UseForwardedHeaders` with `ForwardedHeaders.XForwardedFor`, `ForwardLimit = 1`, the default known proxies and networks (loopback) cleared first, then only the configured ranges added (`KnownIPNetworks`, or `KnownNetworks` if the newer property does not exist in the target framework; the builder checks at compile time). Only the right-most hop is taken.
- A range of `0.0.0.0/0` or `::/0` logs a Warning at start: it trusts every sender.
- Runs first in the pipeline, before the rate limiter.
- E01-F05 gets a note: set the ranges for `api` (prefer the Container Apps infrastructure range; `0.0.0.0/0` only as a fallback), confirm the hop count and that the container is reachable only through the ingress, and verify on `dev` that the limiter sees the client IP and that a client-sent `X-Forwarded-For` does not change the partition.

### Logging

- Start: Information with the pairing ID. Poll: nothing per request on success. Report: Information with the device ID. Global ceiling reached: Warning.
- Application logs exclude the user code, public key, client IP, device name, OS version, and client version. The owner accepted that PostgreSQL error detail may contain a pairing code after a unique-index collision.
- Rate limit rejections: the framework's own logs only.

### Requirements for other stories (written into their backlog notes)

- S02 (AppSec H1, H3, M1):
  - Only `VerifiedParent` Owners and Admins confirm codes.
  - Failed confirmations are limited per parent (10 per 10 minutes, from the backlog), per client network, and globally. The global limit is high: it stops mass guessing, not single users, because a low one would let an attacker use up the quota and block honest parents; a Warning log when it is reached.
  - A concurrency conflict on the pairing (`xmin`) answers the same `PairingUnavailableError` as expired and used codes.
  - Call order: commit `Claim`, call `Create` with a `CreateBudget` cancellation token, then create the Device and `Complete` in one Devices transaction. On errors or an uncertain commit, compensate only through the shared compensator. Return the same `PairingUnavailableError` for a failed or repeated confirmation.
  - The device name rules of `Device.Create` (no control or bidi characters) apply to the panel input.
- S03 (owner decision 1, AppSec M3):
  - Automatic code renewal stops 24 hours after the first start; pairing resumes only after an administrator starts it again on the PC. Test for the stop.
  - The code is shown only to agents in administrator sessions, never to a child's session.
  - On `503` from start the PC backs off.
  - Renew only after `expired` or `404` for its pairing ID. Do not decide expiry using PC time or reject `pending` because the original expiry has passed.
- E04-F04 (AppSec L5): a device whose PC never read its poll result keeps an active identity without a key holder; unpairing covers it.
- E07: showing "paired with family X" on the PC after pairing would let a parent notice a foreign confirmation (idea, AppSec M3).

### Tests (written first)

Unit (`GameOver.Devices.UnitTests`, new project if none exists):

- `UserCode`: generated codes have length 8 and use only the alphabet; `Parse` accepts lower case, `-`, and spaces and refuses other characters and lengths; display form `XXXX-XXXX`.
- Pairing transitions: pending and expired boundaries, claim, provisioning deadline, completion, abandonment and revocation, including invalid transitions and mutually exclusive terminal states.
- `Device.Create`, `ReportClient`, `Pairing.Start`: valid input; empty, whitespace, and too long fields; client texts with characters outside the allowlist (Cyrillic, U+202E, a control character); device names with control and bidi characters.
- Handlers with substitutes: start normalizes the key through Identity and stores the normalized PEM; an invalid key gives `ValidationError` and no row; a code collision retries; the ceiling gives `PairingCapacityError`; poll maps a missing identity to expired.
- The client network partition key: IPv4, IPv4-mapped, two IPv6 addresses of one /64 give the same key, another /64 a different key.

Integration (`GameOver.Host.IntegrationTests`, `Devices/` folder; PostgreSQL in Testcontainers; local test issuer; fake machine identity provider):

- Start: `201` with an ID, an 8-character code in display form, expiry 10 minutes after the fixed time, interval 5; a private key, a non-RSA key, a 1024-bit key, too long fields, and client texts outside the allowlist give `400` and no row; a body over 8 KB gives `413`; at the ceiling `503` with `Retry-After` (test host sets a small `MaxPending`); `MaxPending` of 0 fails start validation.
- Start limit: the 21st request from one IP within the window gets `429` with `Retry-After`; another IP still gets `201`; two IPv6 addresses of one /64 share the limit.
- Trusted proxies: with an empty list, a request with `X-Forwarded-For` counts against its own address, also from loopback; with a list, a request from a trusted address takes the right-most value of `X-Forwarded-For` (several values in one header, and several headers); a request from an untrusted address (loopback when the list lacks it) keeps its own address; `0.0.0.0/0` logs a Warning at start; an invalid range fails start validation.
- Poll: pending; expired after the clock passes expiry; paired after the test helper confirms (response holds the identity fields, and no field contains the public key, a private key, or a token); paired with a deactivated identity reads as expired; unknown ID gives `404`; the 31st poll of one pairing within a minute gets `429` while another pairing from the same IP still gets `200`.
- Concurrent completion and abandonment through two contexts: one transition wins. A second pairing with the same device ID is refused by the index.
- `GET /api/v1/devices/me`: a device gets its own record; device A and device B of the same family each see only themselves; `CrossFamily` checks; a parent token gets `401`; no token gets `401`.
- `PUT /api/v1/devices/me/client`: updates the values read back through `/me`; invalid values give `400`; device B's report does not change device A; a parent token gets `401`; the 7th report of one device within a minute gets `429`, while another device still gets `204`.
- Cleanup: retention boundaries, idempotency, busy locks, per-entry failures, and retry of failed provider cleanup.
- A gated late Create cannot pass the tombstone after a failed pairing has been revoked and deleted. Verify both ordering of Create and Revoke, plus a crash after Create and before compensation.
- Compensator: an exception after Complete commits never revokes; before commit it abandons and revokes once. Cover transaction-commit gates, abandonment timeout, and concurrent poll attempts.
- Poll: provisioning survives the original expiry, returns the claim deadline, performs no write before it, and issues exactly one abandonment write across parallel polls.
- Device authorization: an active identity without the corresponding Device is unauthorized on every DeviceToken endpoint; a matching completed registration is authorized.
- Provider adapter: deactivate by ID despite an empty read, failure leaves provider cleanup incomplete, and `400` followed by a stale read does not mark cleanup complete.
- Logs (`LogCapture`): start, report, and ceiling logs contain no user code, public key, IP, device name, OS version, or client version.
- Production registration: the user code generator resolves to the `RandomNumberGenerator` implementation.
- Endpoint authorization test: passes with the two anonymous endpoints on the allowlist.
- Migrations: the existing migration tests cover the new migration.

The test helper creates a claimed and completed pairing with a Device row and identity.

### Documentation

- Backlog: S01 status and notes (decisions above, the scope split, the rate limit numbers, the AppSec review); the requirements above in the notes of S02, S03, E04-F04, and E07-F07; a note on E01-F05 for trusted proxies.
- `security-and-privacy.md`:
  - section 4, pairing codes: alphabet, limits per network and per pairing, the global ceiling, the pairing ID is not a secret, retention, the guessing estimate below with its assumptions, the S02 and S03 requirements it relies on, the invariant that the code is never shown in a child's session, and the invariant against public key uniqueness without proof of possession;
  - section 4, the preview before confirming is a weak signal: the PC controls OS and client version, so only the start time is reliable;
  - section 5: rate limiting is in-memory per instance, the client network rule for IPv6, and the trusted proxy setting, with the residual risk until E01-F05 verifies it;
  - section 7: the `devices` and `pairings` tables (no IP stored; the device name may contain a child's name and is never logged).
- `docs/operations/local-development.md`: the new settings (`Proxy:TrustedNetworks`, `Devices:Pairing:MaxPending`).
- Note on E01-F05: set `Devices__Pairing__MaxPending` for the API and the jobs (default 2000).
- `overview.md` section 7, `Device` row: replace `credential id` (the provider subject stays in Identity per ADR-0024) and note that `last seen` comes with E04-F03.
- OpenAPI document regenerated; `bruno/Devices/` with start, poll, get current device, report client.
- E2E: `docs/operations/test-scenarios/e2e/server/device-pairing.md` with start and poll scenarios (runnable now against the local API); the device endpoint scenarios become runnable with S02. Update the runnability notes in `device-identities.md`.
- Owner instruction for this revision: do not modify repository rules or ADRs.

## Residual risks

- Code guessing (AppSec H1): one confirmation attempt hits with probability N / 20^8, where N is the number of active codes in the whole system. The reviewer's example (100 attacker accounts at 1,440 attempts a day each, N = 1,000) gives about 0.56 % a day; the numbers are assumptions. A hit puts a foreign PC into the attacker's family. Mitigated by S02's limits per parent, per network, and globally, `VerifiedParent` only, and S03's 24-hour renewal stop, which keeps N small. Not removed: the code length is fixed by the backlog.
- Many pending codes from an attacker raise the chance that a parent's typo confirms the attacker's PC; the global ceiling bounds them.
- The global ceiling can be used to block pairing for everyone: about 500 /64 prefixes or IPv4 addresses within 10 minutes reach it. Accepted; the Warning log makes it visible.
- Until E01-F05 sets and verifies the trusted networks, the per-IP limits in Azure may see the ingress address, so all clients would share one partition (hypothesis; not verified on Container Apps). With trusted networks too wide, a client that reaches the container around the ingress could spoof its IP.
- Limits are per instance; several replicas multiply them.
- Rate limiter partitions are in memory: a spray of random pairing IDs from many networks keeps one small partition per ID for about 70 seconds. Bounded per network by the chained limit, not globally.
- The preview before confirming shows values the PC chose; only the start time is trustworthy.
- A provider may finish a request after the client has timed out. An observed p99 does not prove a bound on provider processing. Tombstones and the Device registration gate prevent a late provider user from authorizing as a paired device; provider-side orphans remain an operational cleanup concern for E04-F04.

## Security review

Builder check and the owner-requested AppSec review of 2026-12-15, with the answers and the owner's decisions:

| Finding | Answer |
|---|---|
| Builder 1: partition growth | Network limiter first in the chain; eviction confirmed in the framework source; residual risk |
| Builder 2: `overview.md` `Device` row | Updated in this story |
| H1 code guessing | Residual risk rewritten with the estimate; S02: limits per parent, network, and global (high), `VerifiedParent`; S03: renewal stops after 24 hours (decision 1) |
| H2 IPv6 and no ceiling | Partition by /64, IPv4-mapped normalized; ceiling of 2,000 pending pairings with `503` and a Warning; unconfirmed rows deleted 1 hour after expiry (decision 2) |
| H3 single use only in memory | `xmin` concurrency token, filtered unique index on `device_id`, race test; S02 maps the conflict to the same error and uses the shared compensator for a claimed code |
| M1 preview controlled by the PC | Allowlist for client texts in domain and edge; device name without control or bidi characters; preview recorded as a weak signal |
| M2 trusting every proxy | `Proxy:TrustedNetworks` list instead of a switch; defaults cleared first; Warning for `0.0.0.0/0` and `::/0`; tests for right-most hop, several headers, untrusted loopback (decision 3) |
| M3 code shown to a child | Invariant in security and privacy; S03 requirement; family message on the PC as an E07 idea |
| M4 no proof of possession | Not built (decision 4): knowing a public key gives nothing without the private key. Invariant: never make public keys unique without proof of possession |
| M5 anonymous endpoint limits | 8 KB body limit, `QueueLimit = 0`, per-device limit on the report; limiter after the family scope middleware |
| L1 paired status readable by the ID | Kept: one-time delivery would break a poll retry after a network failure; the data is public |
| L2 predictable generator | Production registration test |
| L3 v7 random bits | Wording: at least 62 random bits |
| L4 logging wording | OS and client version are not logged |
| L5 identity without a key holder | Note for E04-F04 |
| Late Create after failed claim | Permanent tombstone blocks subsequent Creates; the DeviceToken gate also requires a matching Device row |
| Complete commit outcome unknown | Compensation rereads committed state and never revokes a completed pairing |
| Cleanup contending with request | Identity cleanup uses try-lock for database revocation and performs provider HTTP outside the lock |
| Deactivate returns `400` while lookup is stale | Provider cleanup remains incomplete until deactivation can be confirmed |

Owner decisions of 2026-12-15: (1) S03 renewal stops after 24 hours until an administrator restarts pairing; (2) a global ceiling of pending pairings with `503` and quick deletion of unconfirmed rows; the ceiling starts at 2,000 (bounds storage at about 60 MB) and is configurable through `Devices:Pairing:MaxPending`; (3) `Proxy:TrustedNetworks`; (4) no proof of possession, recorded with the invariant.

## Delivery

Owner decision of 2026-12-15: two pull requests built in parallel in two worktrees, after a shared base.

- Base (first commits of PR 1): `ClientText`, the rate limiter skeleton (`ClientNetwork`, rejection with `Retry-After`, `UseRateLimiter`), and `Proxy:TrustedNetworks`.
- PR 1 `feat/e04-f01-s01-device-registry`: base plus `Device`, `devices` table, `GET /api/v1/devices/me`, `PUT /api/v1/devices/me/client`, `DeviceReport` limit.
- PR 2 `feat/e04-f01-s01-pairing-requests`, branched from the base commit: `IDevicePublicKeys`, `UserCode`, `Pairing`, `pairings` table with `xmin`, start with the ceiling, poll, pairing limits, cleanup job. Merged after PR 1 (rebase: regenerate its migration and the OpenAPI document). Sets the story to `Done`.

Owner decision of 2026-12-15 on the single-use guard: `xmin`, not a concurrency token on `ConfirmedAt`. Both refuse the second confirmation; `xmin` also covers any later field of the row. Recorded as a rule in `.agents/rules/backend.md`.

## Left to the builder

- Internal type names, folder layout inside the slices, and whether `PairingStatusModel` is a `closed` hierarchy or an enum plus optional identity.
- Whether `ReportClient` returns a union or a nullable error, within the style rules.
- How the request size limit is attached to the endpoint, as long as the test passes.

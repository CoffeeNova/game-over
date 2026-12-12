# Device machine identities: design

Story: [E02-F05-S03](../../backlog/epics/E02-identity.md#e02-f05-s03-device-machine-identities). Architecture: [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md) (devices are machine identities), [ADR-0013](../../architecture/decisions/0013-expected-errors-as-unions.md), [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md), [security-and-privacy](../../architecture/security-and-privacy.md) sections 4 and 7.

Written retroactively on 2026-12-12, after the implementation (commits `4c484a6`, `3fec020` on `feat/E02-F05-S03-device-machine-identities`). It records the design as built and the owner decisions taken during the story; the brainstorming and planning skills were not run before coding.

## Intent

Each paired PC becomes a machine identity at the identity provider, bound to the RSA public key the PC generated. The PC later gets short-lived access tokens with the JWT profile grant ([RFC 7523](https://www.rfc-editor.org/rfc/rfc7523)) and never holds a parent token or a secret created on the server. This story gives the Identity module the operations that pairing (E04-F01-S01, S02) and unpairing (E04-F04) call, and keeps every provider detail inside one adapter so a provider switch changes configuration and that adapter only.

## Goals

- Identity `Contracts` offer creating a device identity (our device ID, family ID, RSA public key), reading the PC's sign-in data, and deactivating the identity.
- Identity stores device ID, family ID, public key, provider issuer, subject, key ID, status, and timestamps. It never receives or stores a private key.
- A port in `Identity.Application` with a Zitadel adapter: create the machine user, set the family as metadata, register the public key, deactivate.
- Creating is idempotent per device ID: a retry after any partial failure leaves exactly one machine user with one key.
- Only an RSA public key of at least 2048 bits in a standard encoding is accepted.
- The PC's sign-in data (subject, key ID, token endpoint, assertion audience, scopes) comes from configuration and the adapter, nothing hard-coded in the client.

## Non-goals

- Pairing codes, pairing endpoints, and the Devices registry (E04-F01-S01, S02); the call order and compensation between Devices and Identity (E04-F01-S02).
- Validating device tokens in the API (E02-F05-S04).
- Key rotation on the PC.
- A new API endpoint; the OpenAPI document and Bruno do not change.

## Anti-goals

- A private key, or any secret for the PC, created or seen by the server.
- The device name or any personal data at the provider (security section 4: machine identities carry only device ID and family ID).
- Zitadel API paths, metadata keys, or scope names outside the adapter.
- A second machine user for one device after retries or concurrent calls.
- Key material, family ID, subject, or tokens in logs.

## Constraints

- ADR-0024: one provider for parents and devices, ports in `Identity.Application`, one adapter in `Identity.Infrastructure`, integration tests never start the provider.
- ADR-0014: a module `Contracts` project references only `BuildingBlocks.Contracts` and `Shared.Contracts`; other modules call Identity only through `Contracts`; a `Contracts` call commits on its own.
- ADR-0013: expected failures are `union` values implementing `IError`.
- Backend rules: advisory lock and writes share one transaction; `TimeProvider`; no personal data in logs; migrations additive.
- Zitadel v4.22 user service v2: `CreateUser` requires an organization ID and accepts a caller-chosen user ID and metadata ([proto](https://github.com/zitadel/zitadel/blob/v4.22.0/proto/zitadel/user/v2/user_service.proto)); `AddKey` requires an expiration date and accepts our public key as bytes ([AddKey](https://zitadel.com/docs/reference/api/user/zitadel.user.v2.UserService.AddKey)). The API's service account has `ORG_USER_MANAGER`, which grants `org.read`, `user.read`, `user.write` ([defaults](https://github.com/zitadel/zitadel/blob/v4.22.0/cmd/defaults.yaml)).
- Spike findings (ADR-0024): a new key is usable after about 0.27 s; deactivating the user stops new tokens at once; `family_id` metadata appears base64-encoded in the access token with the metadata scope.

## Approaches

### Where shared errors live (owner decision of 2026-12-12)

`IDeviceIdentities` is the first `Contracts` interface that returns expected errors, but `IError` and the shared errors lived in `BuildingBlocks.Domain`, which a `Contracts` project may not reference.

1. Move `IError` and the shared errors to `BuildingBlocks.Contracts`; `BuildingBlocks.Domain` references `BuildingBlocks.Contracts`. One error vocabulary, the transaction behavior's `IError` check keeps working. Needs an ADR-0013/0014 update and a reference-rule change. **Chosen.**
2. Error records per `Contracts` project without `IError`. No architecture change, but two vocabularies, and a command returning such an error would be committed by the transaction behavior.

### How the e2e criterion is met (owner decision of 2026-12-12)

No endpoint creates a device identity before E04.

1. Scenarios written now in terms of the pairing endpoints, plus a manual run of the real adapter against the dev compose through a throwaway harness in `.scratch/`. **Chosen.**
2. Scenarios only, run after E04-F01-S02.
3. A committed opt-in test project against the dev compose (a new test category and convention).

### How creation stays idempotent (architect's call)

1. Persist progress in our table (pending row committed before provider calls, then updated per step). Needs several transactions and a pending state that every reader must handle.
2. Treat the provider as the record of a half-finished create: serialize per device with an advisory lock, run provider steps that are each safe to repeat, store the row only at the end. **Chosen.** Fewer states; a crash before the store leaves no row, and the retry converges at the provider.

### How the adapter finds a machine user again (architect's call)

1. Search users by user name. Zitadel's search reads projections that can lag ([projections](https://zitadel.com/docs/concepts/eventstore/implementation)), so a retry could miss a fresh user and create a second one.
2. Use our device ID as the Zitadel user ID (and user name). A retry that misses the user in a lookup gets `409` on create, because the command side is consistent, and continues with the known ID. **Chosen.**

## Design

### Contracts (`GameOver.Identity.Contracts.Devices`)

```csharp
public interface IDeviceIdentities
{
    Task<CreateDeviceIdentityResult> Create(CreateDeviceIdentityRequest request, CancellationToken cancellationToken);
    Task<FindDeviceIdentityResult> Find(Guid deviceId, CancellationToken cancellationToken);
    Task<DeactivateDeviceIdentityResult> Deactivate(Guid deviceId, CancellationToken cancellationToken);
}
public sealed record CreateDeviceIdentityRequest(Guid DeviceId, Guid FamilyId, string PublicKey);
public sealed record DeviceIdentityModel(Guid DeviceId, string Subject, string KeyId, Uri TokenEndpoint, string AssertionAudience, IReadOnlyList<string> Scopes);
public sealed record DeviceIdentityDeactivated(Guid DeviceId);
public union CreateDeviceIdentityResult(DeviceIdentityModel, ValidationError, ConflictError);
public union FindDeviceIdentityResult(DeviceIdentityModel, NotFoundError);
public union DeactivateDeviceIdentityResult(DeviceIdentityDeactivated, NotFoundError);
```

- `Create`: `ValidationError` for a bad key; `ConflictError` when the device ID already has another family or key, is deactivated, or its machine user is inactive. A repeat with the same input returns the stored identity with no provider writes, so the key of a paired PC is never rotated.
- `Find` returns only active identities. It exists so Devices can answer the pairing poll without storing a provider subject (ADR-0024: no table outside Identity stores one); this goes beyond the story's literal criteria (architect's call).
- `Deactivate` is idempotent. Without a row it looks up the machine user by device ID and deactivates it, which covers a create that failed after the provider call; `NotFoundError` only when neither exists.
- `ToString` of the request and model prints the device ID only.

### Domain (`GameOver.Identity.Domain.Devices`)

- `DevicePublicKey.Parse(string?) -> union DevicePublicKeyResult(DevicePublicKey, ValidationError)`: exactly one PEM block labelled `PUBLIC KEY` (SubjectPublicKeyInfo), only whitespace around it, input at most 2048 characters, DER fully consumed, RSA of 2048 to 4096 bits. Normalized to the exported SPKI PEM. One fixed error message. The 4096-bit cap and the length cap guard against huge keys (architect's call).
- `DeviceIdentity : AggregateRoot` with `Id` = device ID, `FamilyId`, `PublicKey`, `Issuer`, `Subject`, `KeyId`, `Status` (`Active`, `Deactivated`), `CreatedAt`, `DeactivatedAt`; `Create(...)`, `Matches(familyId, key)`, `Deactivate(now)` (no-op when already deactivated). `MachineAccount(Issuer, Subject, KeyId)` carries the provider result.

### Application (`GameOver.Identity.Application`)

- Port `IdentityProvider/IMachineIdentities`: `FindMachineUser(deviceId) -> MachineUser(Subject, IsActive)?`, `CreateMachineUser(deviceId, familyId) -> subject`, `SetFamily(subject, familyId)`, `ReplaceKey(subject, DevicePublicKey) -> keyId` (leaves this key as the only one), `Deactivate(subject)` (safe to repeat), `GetSignIn() -> MachineSignIn(TokenEndpoint, AssertionAudience, Scopes)`.
- Port `Devices/IDeviceIdentityLock.Acquire(deviceId)`.
- `CreateDeviceIdentityHandler`: parse key; lock; existing row → return it or conflict; else find machine user (inactive → conflict), create it or set the family on the found one, replace the key, read sign-in data, add the row, log `Creating device identity {DeviceId}.`.
- `DeactivateDeviceIdentityHandler`: lock; row active → provider deactivate, then row; row deactivated → success without calls; no row → provider lookup as above.
- `FindDeviceIdentityHandler`: active row plus sign-in data, else `NotFoundError`.
- `DeviceIdentities` implements the Contracts interface by sending these Mediator messages; the transaction behavior commits commands.

### Infrastructure (`GameOver.Identity.Infrastructure`)

- Table `identity.device_identities`: `device_id` (PK), `family_id`, `public_key` (varchar 2048), `issuer` (512), `subject` (255), `key_id` (255), `status` (text, 20), `created_at`, `deactivated_at`; unique `(issuer, subject)`. Migration `AddDeviceIdentities`, additive.
- `AdvisoryDeviceIdentityLock`: `pg_advisory_xact_lock(hashtextextended('device-identity:{deviceId:D}', 0))` in the module transaction, as `AdvisoryParentLock` does.
- Zitadel adapter (`IdentityProvider.Zitadel`): `ZitadelMachineIdentities` (port logic) over `ZitadelMachineUsers` (HTTP through the `identity-provider-management` API client with the management token).
  - Organization: `GET /management/v1/orgs/me`, cached for the process.
  - Find: `GET /v2/users/{deviceId}`; `404` → none; state `USER_STATE_ACTIVE` → active.
  - Create: `POST /v2/users/new` with `organizationId`, `userId` and `username` = device ID (`D` format), `machine { name: "Game Over device", accessTokenType: ACCESS_TOKEN_TYPE_JWT }`, `metadata [{ key: family_id, value: base64(family ID text) }]`; `409` → set the metadata (`POST /v2/users/{id}/metadata`) and use the ID.
  - Key: `POST /v2/users/keys/search` filtered by user ID, `DELETE` each key (`404` accepted), then `POST /v2/users/{id}/keys` with `publicKey` = base64 of the PEM and `expirationDate` 2099-12-31 (Zitadel requires one; rotation is later).
  - Deactivate: `POST /v2/users/{id}/deactivate`; `404` → done; `400` → `GET` the user and accept only `USER_STATE_INACTIVE`, else throw.
  - Sign-in: token endpoint and issuer from the discovery document (`IProviderMetadata`), scopes `openid`, `urn:zitadel:iam:org:project:id:{Audience}:aud`, `urn:zitadel:iam:user:metadata`.
- No new setting: Authority, Audience, and the service account key exist since E02-F05-S06.

### Tests

- Unit (`GameOver.Identity.UnitTests/Devices`): key parsing (allowed sizes, CRLF and whitespace normalization, too small, too large, EC, private key, PKCS#1, two blocks, trailing text, trailing DER bytes, garbage, over-length); create handler with a stateful fake provider that fails once before a chosen step (one machine user and one key after each retry), idempotent repeat without provider writes, conflicts, validation before lock, lock before read, log content; deactivate and find handlers.
- Integration (`GameOver.Host.IntegrationTests/Identity/Devices`, PostgreSQL): Contracts round trip with a fake port, exact stored columns, two racing creates make one machine user, retry after provider failure, invalid key stores nothing, deactivate hides the identity; adapter request shapes against a fake Zitadel HTTP handler, including `409`, `400` and `404` paths, sign-in data, and log assertions.
- Architecture: reference rule cases for `BuildingBlocks.Domain` → `BuildingBlocks.Contracts` and module `Domain` → `BuildingBlocks.Contracts` (allowed) and `BuildingBlocks.Contracts` → `BuildingBlocks.Domain` (refused). The existing Zitadel confinement rule covers the adapter.
- E2E: `SRV-DID-01` to `SRV-DID-03` in `docs/operations/test-scenarios/e2e/server/device-identities.md`; manual adapter run against the dev compose recorded in the story notes.

### Documentation

ADR-0013, ADR-0014 (update note and enforcement line), `csharp-style.md` for the error move; ADR-0024 implementation note; security-and-privacy sections 4 and 7; story status and notes; this spec and its plan.

## Left to the builder

- Internal type and file names within the rules.
- Which JSON model records the adapter needs.
- How the test fakes simulate failures and concurrency.

## Residual risk (hypothesis)

If Zitadel's key search lags right after a failed attempt, `ReplaceKey` could miss a key added moments before and leave a second key holding the same public key. It would not let anyone else sign in. A test that forces a lag against Zitadel would confirm or refute it.

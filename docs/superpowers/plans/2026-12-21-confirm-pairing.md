# Confirm pairing Implementation Plan

Story: E04-F01-S02
Communication: branch `comm/e04-f01-s02`, file `communication.md`, script `.agents/scripts/story-comm.sh`

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Parents preview and confirm a pairing code; the API creates the PC's machine identity and its `Device` with a claim, bounded retries by the same parent, and compensation.

**Architecture:** The pairing row holds the confirmation state (claim, attempts, completion, abandonment). Order: commit the claim, commit the attempt, create the identity (Identity module), then create the `Device` and complete the pairing in one commit. The cleanup job abandons lapsed claims and deactivates their identities until that succeeds.

**Tech Stack:** .NET 11, C# 15, ASP.NET Core minimal APIs, EF Core + Npgsql, Mediator, ASP.NET Core rate limiting, NUnit, Shouldly, NSubstitute, Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-21-confirm-pairing-design.md` (read it first; this plan argues from it).

## Global Constraints

- All `dotnet` commands run from `src/`. Read `.agents/rules/backend.md`, `csharp.md`, `csharp-style.md`, `tests.md` before writing code.
- Expected failures are `union` values (ADR-0013); never `catch (Exception)`.
- Limits (beta values): one preview or confirm request in flight per parent; failed attempts 10 per 10 minutes per parent and 1000 per 10 minutes globally; no per-network limit on these endpoints; `QueueLimit = 0`; `429` with `Retry-After` (fixed `1` second for the concurrency refusal).
- No response before completion carries the device ID (spec decision 8).
- `CompletionWindow` = 10 minutes after the claim; `MaxCompletionAttempts` = 3.
- The identical code error: `400` validation problem, one error on field `userCode`, text exactly `The code is invalid, expired, or already used.`
- Completion failure: `503` problem with extension `remainingAttempts` (int), no `Retry-After`.
- Never log the user code, device name, public key, OS version, or client version. Log IDs only.
- No provider call (`IDeviceIdentities`) before the domain decision says the code belongs to this caller.
- Migrations are expand-only (nullable columns or defaults).
- Do not commit (owner policy); the owner or the review loop handles commits.
- Every task ends with `dotnet csharpier format <changed paths>`; the final task runs the full gates.

## Review Focus

1. Double submit by one parent (two concurrent confirms of the same code): exactly one device, the other gets the code error, no second identity. Test in Task 8.
2. A failed final commit (device insert) followed by abandonment in the same request: the abandon commit must not re-insert the rolled-back device (change tracker cleared). Test in Task 4.
3. Code typed in lower case or with spaces or `-` in preview and confirm works like the display form (`UserCode.Parse`). Test in Task 8.
4. Confirm after the PC's code expired but within the claim window (claimed at minute 9, retry at minute 15): the retry succeeds, the poll stays `pending` until completion. Tests in Tasks 3 and 5.
5. The cleanup job meets an identity that the provider reports as not found (create never reached it): the row is released and later deleted, not retried forever. Test in Task 9 (`Run_ReleasesIdentity_WhenIdentityIsNotFound`).

---

### Task 1: Identity returns provider failures as an expected error

**Files:**
- Create: `server/modules/identity/GameOver.Identity.Contracts/Devices/IdentityProviderUnavailableError.cs`
- Create: `server/modules/identity/GameOver.Identity.Application/IdentityProvider/MachineIdentityProviderException.cs`
- Modify: `server/modules/identity/GameOver.Identity.Contracts/Devices/DeviceIdentityModels.cs` (unions)
- Modify: `server/modules/identity/GameOver.Identity.Contracts/Devices/IDeviceIdentities.cs` (comment on the new error)
- Modify: `server/modules/identity/GameOver.Identity.Infrastructure/IdentityProvider/Zitadel/ZitadelMachineIdentities.cs`
- Modify: `server/modules/identity/GameOver.Identity.Application/Devices/CreateDeviceIdentity/CreateDeviceIdentityHandler.cs`, `.../DeactivateDeviceIdentity/DeactivateDeviceIdentityHandler.cs`
- Modify: every existing switch over `CreateDeviceIdentityResult` or `DeactivateDeviceIdentityResult` (compiler finds them)
- Test: `tests/unit/GameOver.Identity.UnitTests/Devices/CreateDeviceIdentityHandlerTests.cs`, `DeactivateDeviceIdentityHandlerTests.cs`, `FakeMachineIdentities.cs`; `tests/integration/GameOver.Host.IntegrationTests/Identity/Devices/ZitadelMachineIdentitiesTests.cs`, `FakeMachineIdentityProvider.cs`

**Interfaces:**
- Produces: `public sealed record IdentityProviderUnavailableError : IError` (namespace `GameOver.Identity.Contracts.Devices`); `union CreateDeviceIdentityResult(DeviceIdentityModel, ValidationError, ConflictError, IdentityProviderUnavailableError)`; `union DeactivateDeviceIdentityResult(DeviceIdentityDeactivated, NotFoundError, IdentityProviderUnavailableError)`. `FindDeviceIdentityResult` is unchanged.
- Produces: `public sealed class MachineIdentityProviderException : Exception` (Identity.Application, ctors `(string message)` and `(string message, Exception innerException)`), thrown by every `IMachineIdentities` method of the Zitadel adapter when the call fails, and by `Deactivate` instead of today's `InvalidOperationException` when Zitadel refuses to deactivate an active machine user (security review M4).
- Produces: `CreateDeviceIdentityRequest(Guid DeviceId, Guid FamilyId, string PublicKey, DateTimeOffset NotAfter)` and the matching `CreateDeviceIdentityCommand` field. The handler checks `now >= NotAfter` right after acquiring the per-device lock and returns `ConflictError` without any provider call (security review M6). Update every caller (`ConfirmedPairings`, `RegisteredDevices`, `TokenTestHost`, Identity tests) to pass a deadline in the future.

- [ ] **Step 1: Write failing unit tests**
  - `Handle_ReturnsIdentityProviderUnavailable_WhenProviderFails` in `CreateDeviceIdentityHandlerTests`: `FakeMachineIdentities` throws `MachineIdentityProviderException` before `ReplaceKey`; assert `result.Value.ShouldBeOfType<IdentityProviderUnavailableError>()` and no identity stored.
  - Same name in `DeactivateDeviceIdentityHandlerTests` for a failing `Deactivate`; the stored identity stays active.
  - `Handle_ReturnsConflict_WhenDeadlinePassed` in `CreateDeviceIdentityHandlerTests`: `NotAfter` equal to the fake clock's now; `ConflictError`, and `FakeMachineIdentities` received no call.
  - Change existing tests that expected the exception to propagate from these handlers to expect the new error.
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Identity.UnitTests/GameOver.Identity.UnitTests.csproj`. Expected: the new tests fail (compile error on the missing type first).
- [ ] **Step 3: Implement.** In `ZitadelMachineIdentities`, catch only `ExternalApiException` (what `ApiClient` throws for transport, timeout, and status failures, see `ApiClient.cs` line 67) and rethrow `MachineIdentityProviderException` with it as inner exception; the message is the inner exception's message (safe to log by its own contract). In both handlers, wrap the provider calls in `try { ... } catch (MachineIdentityProviderException exception)`, log Warning `"Identity provider call failed for device {DeviceId}."` with the exception, and return `new IdentityProviderUnavailableError()`. Returning an error skips the commit (`TransactionBehavior`); the transaction and its advisory lock are rolled back only when the DI scope is disposed (`UnitOfWork`), which is why the cleanup job uses one scope per row (Task 9). Update `FakeMachineIdentityProvider.FailNextReplaceKey` and `FakeMachineIdentities` to throw `MachineIdentityProviderException`.
- [ ] **Step 4: Adapter unit tests** `ZitadelMachineIdentitiesTests.Deactivate_ThrowsMachineIdentityProviderException_WhenProviderRefusesActiveUser` (`DeactivateUser` returns false, `GetUser` returns an active user) and `ZitadelMachineIdentitiesTests.CreateMachineUser_ThrowsMachineIdentityProviderException_WhenClientThrowsExternalApiException` in `tests/unit/GameOver.Identity.UnitTests/Devices/` (new file): NSubstitute `IZitadelClient` throws `ExternalApiException`; assert the thrown type and that the inner exception is the original. Add a project reference to `GameOver.Identity.Infrastructure` and `<InternalsVisibleTo Include="GameOver.Identity.UnitTests" />` if missing. Existing host tests in `ZitadelMachineIdentitiesTests` (integration) that expect `ExternalApiException` change to the new type.
- [ ] **Step 5: Run** the Identity unit tests and `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~Identity.Devices"`. Expected: PASS.

### Task 2: Caller family membership check

**Files:**
- Modify: `server/building-blocks/GameOver.BuildingBlocks.Application/Callers/CallerContextExtensions.cs`
- Test: `tests/unit/GameOver.BuildingBlocks.UnitTests/Callers/CallerContextExtensionsTests.cs` (create if missing)

**Interfaces:**
- Produces: `public bool IsMemberOf(Guid familyId)` in the existing `extension(ICallerContext caller)` block: true only for a `ParentCaller` whose `FamilyIds` contains the ID. No such check exists in `src/` today (searched `FamilyIds.Contains`, `IsMember`, `MemberOf`); this is its one implementation.

- [ ] **Step 1: Tests** `IsMemberOf_ReturnsTrue_WhenParentBelongsToFamily`, `IsMemberOf_ReturnsFalse_WhenParentBelongsToOtherFamily`, `IsMemberOf_ReturnsFalse_WhenCallerIsDevice` (device caller with the same family ID in `FamilyIds`), `IsMemberOf_ReturnsFalse_WhenCallerIsAnonymous`.
- [ ] **Step 2: Run** the BuildingBlocks unit tests; expected FAIL.
- [ ] **Step 3: Implement** the property or method in the extension block.
- [ ] **Step 4: Run**; expected PASS.

### Task 3: Pairing confirmation state in the domain

**Files:**
- Modify: `server/modules/devices/GameOver.Devices.Domain/Pairing/PairingRequest.cs`, `PairingState.cs`
- Create: `server/modules/devices/GameOver.Devices.Domain/Pairing/PairingAccess.cs`
- Modify: `server/modules/devices/GameOver.Devices.Domain/Devices/Device.cs`, `DeviceName.cs`
- Test: `tests/unit/GameOver.Devices.UnitTests/Pairing/PairingRequestTests.cs`, `PairingAccessTests.cs` (new), `tests/unit/GameOver.Devices.UnitTests/Devices/DeviceTests.cs`
- Modify callers of the removed `Confirm`: `tests/integration/GameOver.Host.IntegrationTests/Devices/ConfirmedPairings.cs`, `tests/unit/GameOver.Devices.UnitTests/Pairing/GetPairingStatusHandlerTests.cs`, `PairingPersistenceTests.cs`

**Interfaces (all in `GameOver.Devices.Domain.Pairing` unless noted):**
- `PairingRequest` constants: `public static readonly TimeSpan CompletionWindow = TimeSpan.FromMinutes(10);`, `public const int MaxCompletionAttempts = 3;`
- New properties (private setters): `Guid? FamilyId`, `string? DeviceName`, `Guid? ClaimedBy`, `int CompletionAttempts`, `DateTimeOffset? CompletedAt`, `DateTimeOffset? AbandonedAt`, `DateTimeOffset? IdentityReleasedAt`. `ConfirmedAt` stays and is the claim time.
- `enum PairingState { Pending, Expired, Claimed, ClaimLapsed, Completed, Abandoned }` (replaces `Confirmed`), rules in the spec table "States of a pairing".
- `PairingClaimResult Claim(Guid deviceId, Guid familyId, string deviceName, Guid parentId, DateTimeOffset now)`, `union PairingClaimResult(PairingRequest, PairingUnavailableError)`; replaces `Confirm`. The name is stored trimmed; the handler validates it first with `DeviceName.IsValid`.
- `PairingAccess AccessFor(Guid parentId, Guid familyId, DateTimeOffset now)` with `public closed record PairingAccess;` and cases `Claimable`, `Resumable`, `CompletedByCaller`, `LapsedByCaller`, `Unavailable` (each a `sealed record : PairingAccess`, no fields).
- `PairingStepResult RecordAttempt(DateTimeOffset now)` (only `Claimed` and `CompletionAttempts < MaxCompletionAttempts`), `PairingStepResult Complete(DateTimeOffset now)` (only `Claimed`; clears `DeviceName`), `PairingStepResult Abandon(DateTimeOffset now)` (only `Claimed` or `ClaimLapsed`; clears `DeviceName`), `PairingStepResult ReleaseIdentity(DateTimeOffset now)` (only `Abandoned` with `IdentityReleasedAt` null); `union PairingStepResult(PairingRequest, PairingUnavailableError)`. Attempts never change `StateAt` (security review H3): `Claimed` depends only on the window.
- `AccessFor` returns `Resumable` for the caller's own claim only while `CompletionAttempts < MaxCompletionAttempts`; the caller's own `Claimed` row with no attempts left returns `LapsedByCaller`.
- `int RemainingAttempts => MaxCompletionAttempts - CompletionAttempts` (never below 0).
- `Device.Create(Guid deviceId, Guid familyId, string name, DevicePlatform platform, string osVersion, string clientVersion)` replaces the current factory; `Id = deviceId`. Update `RegisteredDevices.Create` and other callers to pass `Guid.CreateVersion7()`.
- `DeviceName.IsValid` (security review L4): iterate `name.EnumerateRunes()` and refuse a rune whose `Rune.GetUnicodeCategory` is `Control`, `Format`, `LineSeparator`, or `ParagraphSeparator`, and refuse a string with an unpaired surrogate (`EnumerateRunes` yields `Rune.ReplacementChar` for it: compare against `char.IsSurrogate` on the input, or validate with `Rune.DecodeFromUtf16`). Keep the length and trim rules. Update the domain error text if it lists the refused characters.

- [ ] **Step 1: Tests in `PairingRequestTests`** (fixed `now`, start at `now`):
  - `StateAt_ReturnsClaimed_WhenClaimedWithinWindow`; `StateAt_ReturnsClaimLapsed_WhenWindowPassed` (at `ConfirmedAt + 10 min`); `StateAt_ReturnsClaimed_WhenThirdAttemptRecorded` (3 × `RecordAttempt` within the window); `RecordAttempt_ReturnsUnavailable_WhenAttemptsUsedUp` (4th call); `Complete_Succeeds_WhenThirdAttemptRecorded`; `Complete_ClearsDeviceName_WhenClaimed`; `Abandon_ClearsDeviceName_WhenClaimed`; `StateAt_ReturnsCompleted_WhenCompleted`; `StateAt_ReturnsAbandoned_WhenAbandoned`; `StateAt_ReturnsClaimed_WhenCodeExpiredButWindowOpen` (claim at minute 9, check at minute 15).
  - `Claim_ReturnsUnavailable_WhenAlreadyClaimed`, `Claim_ReturnsUnavailable_WhenExpired`.
  - `RecordAttempt_ReturnsUnavailable_WhenClaimLapsed`; `Complete_ReturnsUnavailable_WhenAbandoned`; `Abandon_ReturnsUnavailable_WhenCompleted`; `ReleaseIdentity_ReturnsUnavailable_WhenNotAbandoned`; `ReleaseIdentity_ReturnsUnavailable_WhenAlreadyReleased`.
- [ ] **Step 2: Tests in `PairingAccessTests`**: `AccessFor_ReturnsClaimable_WhenPending`; `AccessFor_ReturnsResumable_WhenClaimedBySameParentAndFamily`; `AccessFor_ReturnsUnavailable_WhenClaimedByOtherParent`; `AccessFor_ReturnsUnavailable_WhenClaimedForOtherFamily`; `AccessFor_ReturnsCompletedByCaller_WhenCompletedBySameParentAndFamily`; `AccessFor_ReturnsUnavailable_WhenCompletedByOtherParent`; `AccessFor_ReturnsLapsedByCaller_WhenOwnClaimLapsed`; `AccessFor_ReturnsLapsedByCaller_WhenOwnClaimHasNoAttemptsLeft`; `AccessFor_ReturnsUnavailable_WhenOtherParentsClaimLapsed`; `AccessFor_ReturnsUnavailable_WhenExpired`; `AccessFor_ReturnsUnavailable_WhenAbandoned`.
- [ ] **Step 3: Tests in `DeviceTests`**: `Create_UsesGivenId_WhenRequestIsValid`; `[TestCase]`s of `Create_ReturnsValidationError_WhenNameHasInvisibleCharacter` for `"PC​"`, `"PC⁠"`, `"PC﻿"`, `"PC "`, `"PC "`, `"PC\U000E0041"` (tag character, a surrogate pair), and `"PC\uD800"` (lone surrogate); `Create_Succeeds_WhenNameHasEmojiOrCyrillic` (`"Комп Пети 🎮"`).
- [ ] **Step 4: Run** `dotnet test --project tests/unit/GameOver.Devices.UnitTests/GameOver.Devices.UnitTests.csproj`; expected FAIL.
- [ ] **Step 5: Implement** the members above; `StateAt` checks `CompletedAt`, then `AbandonedAt`, then the claim, then expiry.
- [ ] **Step 6: Run** the Devices unit tests; expected PASS. Build `server.slnf` to catch the renamed callers.

### Task 4: Pairing data, migration, and the commit port

**Files:**
- Modify: `server/modules/devices/GameOver.Devices.Infrastructure/Data/PairingRequestConfiguration.cs`
- Create: migration `AddPairingConfirmation` (`dotnet ef migrations add AddPairingConfirmation --project server/modules/devices/GameOver.Devices.Infrastructure --startup-project server/host/GameOver.Host`, adjust to the command in `docs/operations/local-development.md` if it differs)
- Create: `server/modules/devices/GameOver.Devices.Application/Pairing/IPairingCommits.cs`
- Create: `server/modules/devices/GameOver.Devices.Infrastructure/Pairing/PairingCommits.cs`
- Modify: `server/modules/devices/GameOver.Devices.Infrastructure/Bootstrap/DevicesInfrastructureBootstrap.cs`
- Test: `tests/integration/GameOver.Host.IntegrationTests/Devices/PairingPersistenceTests.cs`

**Interfaces:**
- Columns: `family_id uuid NULL`, `device_name varchar(60) NULL` (`Device.NameMaxLength`), `claimed_by uuid NULL`, `completion_attempts integer NOT NULL DEFAULT 0`, `completed_at`, `abandoned_at`, `identity_released_at` (`timestamptz NULL`). Index on `confirmed_at` filtered `completed_at IS NULL AND identity_released_at IS NULL` for the job.
- Produces: `public interface IPairingCommits { Task<PairingCommitResult> Commit(CancellationToken cancellationToken); }`, `public sealed record PairingCommitted;`, `public sealed record PairingConflictError : IError;`, `public union PairingCommitResult(PairingCommitted, PairingConflictError);` (Application, `Pairing/`). The implementation calls `DevicesDbContext.SaveChangesAsync` through the module unit of work, maps `DbUpdateConcurrencyException` and the unique violation of the `device_id` index (`PostgresException` with `SqlState == PostgresErrorCodes.UniqueViolation` and that constraint name) to `PairingConflictError`, and on any failure (mapped or thrown) calls `ChangeTracker.Clear()` before returning or rethrowing, so a later commit in the same request cannot re-send rolled-back rows.

- [ ] **Step 1: Tests**
  - `Commit_PersistsConfirmationFields_WhenClaimCompleted`: claim, attempt, complete, commit; read back all new columns with SQL.
  - `Commit_ReturnsConflict_WhenAnotherContextClaimedFirst`: two scopes load the same pending pairing, both claim, both commit; one `PairingCommitted`, one `PairingConflictError`.
  - `Commit_KeepsAttempt_WhenLaterDeviceCommitFails` (spec criterion 6): commit `RecordAttempt`; then add a `Device` that violates a constraint (for example a duplicate ID of an existing device) plus `Complete`, commit throws or conflicts; in the same scope `Abandon` and commit succeeds; stored `completion_attempts` is 1, `abandoned_at` set, no device row with the new ID.
- [ ] **Step 2: Run** `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~PairingPersistenceTests"`; expected FAIL.
- [ ] **Step 3: Implement** configuration, migration, `PairingCommits` (scoped, registered as `IPairingCommits`).
- [ ] **Step 4: Run** the same filter plus `--filter "FullyQualifiedName~Migrations"`; expected PASS.

### Task 5: Poll answers by confirmation state

**Files:**
- Modify: `server/modules/devices/GameOver.Devices.Application/Pairing/GetPairingStatus/GetPairingStatusHandler.cs`
- Test: `tests/unit/GameOver.Devices.UnitTests/Pairing/GetPairingStatusHandlerTests.cs`, `tests/integration/GameOver.Host.IntegrationTests/Devices/PairingStatusTests.cs`, `ConfirmedPairings.cs`

**Interfaces:**
- Consumes: `PairingState` from Task 3. `PendingPairingStatus(DateTimeOffset ExpiresAt, TimeSpan Interval)` unchanged.

- [ ] **Step 1: Unit tests**: `Handle_ReturnsPendingWithWindowEnd_WhenClaimed` (`ExpiresAt == ConfirmedAt + 10 min`); `Handle_ReturnsExpired_WhenClaimLapsed`; `Handle_ReturnsExpired_WhenAbandoned`; `Handle_ReturnsPaired_WhenCompletedAndIdentityActive`; `Handle_ReturnsExpired_WhenCompletedIdentityIsNotFound` (rename of the existing test); `Handle_CallsNoIdentity_WhenClaimed` (`identities.DidNotReceiveWithAnyArgs().Find`).
- [ ] **Step 2: Run**; expected FAIL.
- [ ] **Step 3: Implement** the mapping from the spec table "Poll change". Update `ConfirmedPairings` so `Confirm` claims, records an attempt, creates the identity, and completes (no device row, as before), and `ConfirmWithoutIdentity` completes without identity; add `Claim(host, pairingId)` returning the device ID for claimed-only rows.
- [ ] **Step 4: Integration test** `GetStatus_ReturnsPending_WhenPairingIsClaimed` in `PairingStatusTests`.
- [ ] **Step 5: Run** unit tests and `--filter "FullyQualifiedName~PairingStatusTests"`; expected PASS.

### Task 6: Preview query

**Files:**
- Create: `server/modules/devices/GameOver.Devices.Application/Pairing/PairingCodeError.cs`
- Create: `server/modules/devices/GameOver.Devices.Application/Pairing/PreviewPairing/PreviewPairingQuery.cs`, `PreviewPairingHandler.cs`, `PreviewPairingResult.cs`
- Create: `server/modules/devices/GameOver.Devices.Application/Pairing/Models/PairingPreviewModel.cs`
- Test: `tests/unit/GameOver.Devices.UnitTests/Pairing/PreviewPairingHandlerTests.cs`

**Interfaces:**
- Produces: `public sealed record PairingCodeError : IError;` (shared by preview and confirm); `public sealed record PreviewPairingQuery(Guid FamilyId, string UserCode) : IQuery<PreviewPairingResult>` with `ToString()` returning `$"{nameof(PreviewPairingQuery)} {FamilyId}"` (no code; security review L3, like `StartPairingCommand`); `public sealed record PairingPreviewModel(string OsVersion, string ClientVersion, DateTimeOffset StartedAt);`; `public union PreviewPairingResult(PairingPreviewModel, PairingCodeError, NotFoundError);`
- Consumes: `ICallerContext.IsMemberOf` (Task 2), `PairingRequest.AccessFor` (Task 3), `UserCode.Parse`, specification `PairingsWithUserCode`.

- [ ] **Step 1: Tests**: `Handle_ReturnsNotFound_WhenCallerIsNotFamilyMember` (no repository call); `Handle_ReturnsPreview_WhenPending` (values equal the stored start values); `Handle_ReturnsPreview_WhenResumable`; `Handle_ReturnsCodeError_WhenCodeIsMalformed`; `Handle_ReturnsCodeError_WhenCodeIsUnknown`; `Handle_ReturnsCodeError_WhenAccessIsUnavailable`; `Handle_ReturnsCodeError_WhenCompletedByCaller`; `Handle_ReturnsCodeError_WhenLapsedByCaller`.
- [ ] **Step 2: Run**; expected FAIL.
- [ ] **Step 3: Implement** with `IReadRepository<PairingRequest>`; no writes, no `IDeviceIdentities`.
- [ ] **Step 4: Run**; expected PASS.

### Task 7: Confirm command

**Files:**
- Create: `server/modules/devices/GameOver.Devices.Application/Pairing/ConfirmPairing/ConfirmPairingCommand.cs`, `ConfirmPairingHandler.cs`, `ConfirmPairingResult.cs`, `PairingCompletionFailedError.cs`; helper classes inside the slice as the method size rule requires (for example a `PairingCompletion` service registered in the Application bootstrap behind an interface)
- Test: `tests/unit/GameOver.Devices.UnitTests/Pairing/ConfirmPairingHandlerTests.cs`

**Interfaces:**
- Produces: `public sealed record ConfirmPairingCommand(Guid FamilyId, string UserCode, string DeviceName) : ICommand<ConfirmPairingResult>` with `ToString()` returning `$"{nameof(ConfirmPairingCommand)} {FamilyId}"` (no code, no name); `public sealed record PairingCompletionFailedError(int RemainingAttempts) : IError;`; `public union ConfirmPairingResult(DeviceModel, PairingCodeError, PairingCompletionFailedError, ValidationError, NotFoundError);`
- Consumes: `IsMemberOf`, `AccessFor`, `Claim`, `RecordAttempt`, `Complete`, `Abandon`, `Device.Create(deviceId, ...)`, `IPairingCommits.Commit`, `IDeviceIdentities.Create/Find/Deactivate`, `IRepository<PairingRequest>`, `IRepository<Device>`, `IReadRepository<Device>` with `DeviceById`, `ICallerContext.RequiredParentId`, `TimeProvider`.
- The handler commits through `IPairingCommits` at each step of the spec ("Confirm flow", steps 1 to 11). `TransactionBehavior` still runs after it and finds nothing left to save on success; on error results it skips, which is why the handler commits itself.
- After any `PairingConflictError` or provider failure the handler reloads the pairing with `GetById` (the commit port cleared the change tracker) and decides on the reloaded row; it never calls a domain method on the earlier instance again (security review M2).
- `Deactivate` is called only after an `Abandon` commit returned `PairingCommitted` (security review M1).
- `IDeviceIdentities.Create` gets `NotAfter = pairing.ConfirmedAt + PairingRequest.CompletionWindow` (Task 1).

- [ ] **Step 1: Tests** (substitutes for repositories, `IPairingCommits` returning `PairingCommitted` unless stated, `IDeviceIdentities`; fixed clock):
  - `Handle_ReturnsNotFound_WhenCallerIsNotFamilyMember` (no repository, no identity calls).
  - `Handle_ReturnsValidationError_WhenNameHasBidiCharacter` (name `"PC‮"`), no repository call.
  - `Handle_ReturnsCodeError_WhenCodeIsUnknown`, `..._WhenCodeIsMalformed`, `..._WhenAccessIsUnavailable`: each asserts `identities.ReceivedCalls()` is empty (spec criterion 8).
  - `Handle_ReturnsCodeError_WhenClaimCommitConflicts`.
  - `Handle_CreatesDeviceWithClaimedId_WhenPending`: result `DeviceModel` with the device ID passed to `IDeviceIdentities.Create`; pairing `CompletedAt` set; `Commit` received 3 times (claim, attempt, completion).
  - `Handle_ReturnsCompletionFailed_WhenProviderUnavailable`: `Create` returns `IdentityProviderUnavailableError`; result `PairingCompletionFailedError(2)`; `CompletionAttempts == 1`; no device added.
  - `Handle_ReturnsCompletionFailed_WhenIdentityConflicts` (`ConflictError`), same shape.
  - `Handle_CompletesWithSameDeviceId_WhenSameParentRetries`: second call after a failure succeeds and passes the first device ID; the name of the retry request is ignored (stored name used).
  - `Handle_AbandonsAndDeactivates_WhenThirdAttemptFails`: result `PairingCompletionFailedError(0)`; `AbandonedAt` set; `Deactivate(deviceId)` received.
  - `Handle_ReturnsCodeError_WhenOwnClaimWindowPassed`: claim at `now`, retry at `now + 10 min`; `Abandon` committed, `Deactivate` received, `Create` not received (spec criterion 5).
  - `Handle_ReturnsCodeError_WhenAttemptCommitConflicts`.
  - `Handle_ReturnsCompletionFailed_WhenCompletionCommitConflicts` (job abandoned it in between).
  - `Handle_ReturnsDevice_WhenCompletedBySameParentAndIdentityActive`; `Handle_ReturnsCodeError_WhenCompletedBySameParentAndIdentityNotFound`; neither calls `Create`.
  - `Handle_CompletesDevice_WhenThirdAttemptSucceeds`: two earlier failures, third `Create` succeeds; result `DeviceModel`, `CompletedAt` set (security review H3).
  - `Handle_ReturnsCodeError_WhenOwnClaimHasNoAttemptsLeft`: row `Claimed` with 3 attempts (last one crashed); `Abandon` committed, `Deactivate` received, `Create` not received.
  - `Handle_DoesNotDeactivate_WhenAbandonCommitConflicts`: lapsed own claim, `Abandon` commit returns `PairingConflictError`; `Deactivate` not received; result `PairingCodeError` (security review M1).
  - `Handle_DoesNotDeactivate_WhenAbandonAfterThirdFailureConflicts`: same for step 11; result `PairingCompletionFailedError(0)`.
  - `Handle_ReturnsDevice_WhenReloadedRowWasCompletedConcurrently`: completion commit conflicts, `GetById` then returns a row completed by the same parent, identity active; result `DeviceModel`.
  - `Handle_PassesDeadline_WhenCreatingIdentity`: `Create` received with `NotAfter == ConfirmedAt + 10 min`.
  - `Handle_ReturnsCompletionFailed_WhenDeactivateAfterThirdFailureIsUnavailable`: `Deactivate` returns `IdentityProviderUnavailableError`, result still `PairingCompletionFailedError(0)`.
- [ ] **Step 2: Run**; expected FAIL.
- [ ] **Step 3: Implement** following the spec steps; log lines from the spec "Logging" section with `{PairingId}`, `{DeviceId}`, `{FamilyId}`, `{ParentId}`, `{RemainingAttempts}` only.
- [ ] **Step 4: Run**; expected PASS.

### Task 8: Endpoints, attempt limits, contracts

**Files:**
- Create: `shared/contracts/GameOver.Shared.Contracts/Devices/PairingPreviewRequest.cs`, `PairingPreviewResponse.cs`, `ConfirmPairingRequest.cs`
- Modify: `server/modules/devices/GameOver.Devices.Api/Pairing/PairingEndpoints.cs`, `PairingResponseMapper.cs`
- Create: `server/modules/devices/GameOver.Devices.Api/RateLimiting/PairingAttemptLimits.cs` (+ interface `IPairingAttemptLimits` in the same folder)
- Modify: `server/modules/devices/GameOver.Devices.Api/RateLimiting/DeviceRateLimits.cs` (registration), `server/modules/devices/GameOver.Devices.Application/DeviceAccessPolicies.cs`
- Modify: `server/host/openapi/gameover-api-v1.json` (regenerated by the host build)
- Create: `bruno/Devices/Preview pairing.bru`, `bruno/Devices/Confirm pairing.bru` (follow the existing files in `bruno/Devices/`)
- Modify: `tests/integration/GameOver.Host.IntegrationTests/Identity/Devices/FakeMachineIdentityProvider.cs` (failure mode)
- Test: `tests/integration/GameOver.Host.IntegrationTests/Devices/ConfirmPairingTests.cs`, `PreviewPairingTests.cs`, `PairingAttemptLimitTests.cs`; `tests/unit/GameOver.Devices.UnitTests/RateLimiting/PairingAttemptLimitsTests.cs` (add a project reference to `GameOver.Devices.Api` and `<InternalsVisibleTo Include="GameOver.Devices.UnitTests" />` in the Api project)

**Interfaces:**
- `public sealed record PairingPreviewRequest([property: Required] Guid FamilyId, [property: Required, StringLength(16)] string UserCode);` `public sealed record ConfirmPairingRequest([property: Required] Guid FamilyId, [property: Required, StringLength(16)] string UserCode, [property: Required, StringLength(60)] string Name);` `public sealed record PairingPreviewResponse(string OsVersion, string ClientVersion, DateTimeOffset StartedAt);` (follow the attribute style of `StartPairingRequest`). Both request records override `ToString()` without the code and the name, like `StartPairingRequest` (security review L3).
- Both endpoints carry `.WithMetadata(new RequestSizeLimitAttribute(StartBodyLimit))` and `.Produces(StatusCodes.Status413PayloadTooLarge)`, reusing the existing 8192 constant (security review L5).
- `DeviceAccessPolicies.VerifiedParent = ParentPolicies.VerifiedParent` (re-export, backend rule).
- Routes: `POST /api/v1/devices/pairings/preview` (`200`, `400`, `401`, `403`, `404`, `429`) and `POST /api/v1/devices/pairings` (`201` `DeviceResponse` without `Location`, `400`, `401`, `403`, `404`, `429`, `503`), both `RequireAuthorization(DeviceAccessPolicies.VerifiedParent)` and the attempt filter.
- `internal interface IPairingAttemptLimits { RateLimitLease Enter(Guid parentId); RateLimitLease Admit(Guid parentId); void RecordFailure(Guid parentId); }`. `PairingAttemptLimits` (singleton) holds a `PartitionedRateLimiter<Guid>` of `ConcurrencyLimiter`s (1 permit per parent, `QueueLimit = 0`) and two fixed window limiters of 10 minutes (10 failures per parent, 1000 global, `QueueLimit = 0`); constructor parameters for the two failure limits so the unit test can lower them (production registration passes the constants). `Enter` acquires the parent's concurrency permit; `Admit` acquires 0 permits from the parent and global failure limiters and returns the first refused lease (or a successful one); `RecordFailure` acquires 1 permit from each failure limiter and logs Warning `"Pairing attempt global limit of {Limit} failed attempts reached."` when the global limiter has no permits left after it. No per-network limiter (spec decision 5).
- Endpoint filter, in this order (spec "Rate limits"): `Enter` (refused: `Retry-After: 1` and `429`); `Admit` (refused: `RateLimitRejection.SetRetryAfter` and `429`); the endpoint; the endpoint calls `RecordFailure` when the result is `PairingCodeError` (only that case); the concurrency lease is disposed in a `finally` after the endpoint returned or threw. Preview and confirm use the same instance, so they share the partitions.
- Error mapping: `PairingCodeError` → `TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["userCode"] = ["The code is invalid, expired, or already used."] })`; `ValidationError` → existing `ValidationProblems.From` (field `name`); `NotFoundError` → `404`; `PairingCompletionFailedError e` → `TypedResults.Problem(statusCode: 503, extensions: new Dictionary<string, object?> { ["remainingAttempts"] = e.RemainingAttempts })`.
- `FakeMachineIdentityProvider`: `public int FailNextCreates { get; set; }`: while above zero, `CreateMachineUser` decrements it and throws `MachineIdentityProviderException`. `public Func<Guid, Task>? BeforeCreate { get; set; }`: awaited at the start of `CreateMachineUser` with the device ID, so a test can change the pairing row during the provider call. `public int FailNextDeactivates { get; set; }` (used by Task 9).

- [ ] **Step 1: Unit tests** `PairingAttemptLimitsTests`: `Admit_Refuses_WhenParentUsedItsFailures` (limits 2/9: two `RecordFailure` for parent A, `Admit` for A refused with `RetryAfter` metadata, for parent B admitted); `Admit_Refuses_WhenGlobalUsedItsFailures` (9 failures across five parents, a sixth parent refused); `RecordFailure_LogsWarning_WhenGlobalLimitReached` (fake logger; message contains `9`, no other values); `Admit_DoesNotConsumePermits_WhenAdmitted` (many admits, then the full number of failures still fits); `Enter_Refuses_WhenParentHasRequestInFlight` (second `Enter` for A refused while the first lease is held, admitted after disposing it; parent B admitted meanwhile). Filter test (unit, with a `DefaultHttpContext` and a throwing `EndpointFilterDelegate`): `Filter_ReleasesConcurrencyLease_WhenEndpointThrows` (next `Enter` for the parent succeeds).
- [ ] **Step 2: Integration tests** (`PairingTestHost` plus `FamilyApi.CreateFamily`, `CrossFamily`, `LogCapture`; each test uses fresh families and pairings):
  - `ConfirmPairingTests`: `PostPairings_ReturnsCreatedDevice_WhenCodeIsValid` (body has `id`, `name`, `platform`, `osVersion`, `clientVersion`, `createdAt`; then the poll returns `paired`, and `RegisteredDevices`-style token for that device ID reads `GET /devices/me`); `PostPairings_AcceptsLowerCaseCodeWithSpaces_WhenCodeIsValid`; `PostPairings_ReturnsCodeError_WhenCodeIsUnknown` (status `400`, `errors.userCode[0]` equals the exact text); `PostPairings_ReturnsValidationProblem_WhenNameIsEmpty` (`errors` has `name`); `PostPairings_ReturnsServiceUnavailable_WhenProviderFails` (`FailNextCreates = 1`, `503`, `remainingAttempts` 2, and the response body does not contain the device ID: read it from `devices.pairings.device_id` by SQL and assert the body text does not include it, in either GUID format), then `PostPairings_ReturnsCreatedDevice_WhenSameParentRetries` in the same test flow; `PostPairings_ReturnsCodeError_WhenOtherParentOfSameFamilyRetries`; `PostPairings_ReturnsExpiredPoll_WhenAttemptsAreUsedUp` (`FailNextCreates = 3`, three `503`, last with `remainingAttempts` 0, poll `expired`, provider user deactivated); `PostPairings_ReturnsSameDevice_WhenSameParentRepeatsAfterSuccess`; `PostPairings_ReturnsNotFound_WhenParentWasRemovedFromFamily` (after success, `FamilyMemberDatabase.Remove`, repeat gives `404`); `PostPairings_CreatesOneDevice_WhenSameParentSubmitsTwiceConcurrently` (two parallel requests: exactly one `201`, the other `429` or a sequential result; assert the invariant: one device row and provider `CreateCalls` for that device is 1; security review L1); `PostPairings_AbandonsClaim_WhenCompletionConflictsWithoutAttemptsLeft` (`FailNextCreates = 2`, two `503`; third attempt with `BeforeCreate` bumping the row through SQL `UPDATE devices.pairings SET completion_attempts = completion_attempts WHERE id = @id` so the completion commit conflicts; answer `503` with `remainingAttempts` 0, stored `abandoned_at` set, no device row; spec criterion 1c); `PostPairings_ReturnsIdenticalBodies_WhenCodeIsUnusable` (unknown, expired, claimed by another parent, other family's claim, abandoned, lapsed: response bodies byte-equal after removing `traceId`); `PostPairings_ReturnsNotFound_WhenFamilyBelongsToOtherParent` through `CrossFamily`; `PostPairings_ReturnsForbidden_WhenParentIsUnverified`; `PostPairings_ReturnsUnauthorized_WhenTokenIsMissing`; `PostPairings_RefusesDeviceToken_WhenCalledByDevice`; `PostPairings_LogsNoPersonalData_WhenConfirming` (log texts contain neither the code, the name, the public key, `PairingTestHost.SampleOs`, nor `SampleVersion`, across success, failure, and abandonment).
  - `PreviewPairingTests`: `PostPreview_ReturnsStartValues_WhenCodeIsPending` (values equal `SampleOs`, `SampleVersion`, the fake clock's start time; pairing still `pending` afterwards); `PostPreview_AcceptsLowerCaseCodeWithSpaces_WhenCodeIsPending`; `PostPreview_ReturnsCodeError_WhenCodeIsUnknown`; `PostPreview_ReturnsNotFound_WhenFamilyBelongsToOtherParent` (`CrossFamily`); `PostPreview_ReturnsForbidden_WhenParentIsUnverified`; `PostPreview_ReturnsUnauthorized_WhenTokenIsMissing`; `PostPreview_RefusesDeviceToken_WhenCalledByDevice`; `PostPreview_LogsNoPersonalData_WhenPreviewing`; `PostPreview_ReturnsPayloadTooLarge_WhenBodyExceedsLimit` (body over 8 KB, `413`).
  - `PairingAttemptLimitTests`: `PostPairings_ReturnsTooManyRequests_WhenParentFailedTenTimes` (10 failures across preview and confirm, 11th `429` via `PairingTestHost.AssertRateLimit`, another parent from another network still gets `400`); `PostPairings_ReturnsOneNonRefusedAnswer_WhenParentSendsInParallel` (rounds of 5 parallel unknown-code requests from one parent: each round has exactly one non-`429` answer; the concurrency refusals have `Retry-After: 1`; after 10 failures in total the next request gets `429` with the failure window's `Retry-After`); `PostPairings_ServesParents_WhenTheyShareOneAddress` (three parents from one address each fail 10 times; a fourth parent from that address still gets `400`, proving no network partition); `PostPairings_DoesNotCount_WhenNameIsInvalidOrConfirmSucceeds`; `PostPairings_DoesNotReadCode_WhenRefused` (a refused request with a valid code leaves the pairing `pending`).
  - `CurrentDeviceTests` (existing file): `GetMe_ReturnsNotFound_WhenDeviceRowIsMissing` and `PutClient_ReturnsNotFound_WhenDeviceRowIsMissing`, with a token from `TokenTestHost.CreateDevice` for an identity that has no `Device` row (spec decision 8); skip either if an equivalent test already exists.
  - Endpoint authorization test passes with both endpoints (no allowlist change).
- [ ] **Step 3: Run** unit and `--filter "FullyQualifiedName~Devices"`; expected FAIL.
- [ ] **Step 4: Implement** contracts, endpoints, limits, fake failure mode, Bruno files; build the host to regenerate the OpenAPI document.
- [ ] **Step 5: Run** the same; expected PASS. Confirm the regenerated `gameover-api-v1.json` diff contains only the two new paths and schemas.

### Task 9: Cleanup job compensates abandoned claims

**Files:**
- Create: `server/modules/devices/GameOver.Devices.Application/Pairing/CompensatePairings/IPairingCompensation.cs`, `PairingCompensation.cs`, specifications `LapsedClaimsAt.cs`, `AbandonedPairingsToRelease.cs`
- Modify: `server/modules/devices/GameOver.Devices.Application/Bootstrap/DevicesApplicationBootstrap.cs`
- Modify: `server/modules/devices/GameOver.Devices.Infrastructure/Pairing/ExpiredPairingsCleanupJob.cs`
- Test: `tests/unit/GameOver.Devices.UnitTests/Pairing/PairingCompensationTests.cs`, `tests/integration/GameOver.Host.IntegrationTests/Devices/ExpiredPairingsCleanupJobTests.cs`

**Interfaces:**
- ADR-0014 Enforcement: `Infrastructure` never references another module's `Contracts`, so the calls to `IDeviceIdentities` live in Application. Produces: `public interface IPairingCompensation { Task Run(CancellationToken cancellationToken); }` with `internal sealed class PairingCompensation` (Application, registered scoped). It consumes `IServiceScopeFactory`, `IReadRepository<PairingRequest>` (to list IDs), `TimeProvider`, and the two specifications (`LapsedClaimsAt(DateTimeOffset now)`: claimed, not completed, not abandoned, and `ConfirmedAt + CompletionWindow <= now`; `AbandonedPairingsToRelease(DateTimeOffset cutoff)`: abandoned, `IdentityReleasedAt` null, `AbandonedAt <= cutoff`), each returning IDs only. Every row is handled in a fresh `AsyncServiceScope` that resolves `IRepository<PairingRequest>`, `IPairingCommits`, and `IDeviceIdentities` (security review M3): a conflict, a failed commit, or an Identity transaction left open by an error result is disposed with that row's scope and cannot affect the next row. `IServiceScopeFactory` is in `Microsoft.Extensions.DependencyInjection.Abstractions`, allowed in Application.
- `PairingCompensation.Run`, in order: abandon lapsed claims (`PairingConflictError` skips the row with an Information log); release identities of rows abandoned at least `CompletionWindow` ago (`DeviceIdentityDeactivated` or `NotFoundError` → `ReleaseIdentity` and commit; `IdentityProviderUnavailableError` → Warning `"Releasing the identity of pairing {PairingId} device {DeviceId} failed."`, row kept, continue with the next row). Only the union result is handled: Identity maps provider exceptions and the deactivate refusal to the error (Task 1), and any other exception stops the compensation; the next hourly run repeats the release (owner point 7.2).
- `ExpiredPairingsCleanupJob.Run` first awaits `IPairingCompensation.Run`, then always runs the deletes, also when the compensation threw: wrap the compensation call in `try`/`finally` with the deletes in `finally`, so the exception still reaches the cleanup command and is logged there (security review M4; no exception is swallowed). Deletes: unclaimed rows 1 hour after `ExpiresAt` (condition now `ConfirmedAt == null`), completed rows 24 hours after `CompletedAt`, released rows 1 hour after `IdentityReleasedAt`. Replace the class comment; no advisory lock (the pairing row's `xmin` serializes the job and requests, and Identity's per-device lock serializes `Create` and `Deactivate`).

- [ ] **Step 1a: Unit tests** `PairingCompensationTests` (substitutes): `Run_AbandonsClaim_WhenWindowPassed`; `Run_SkipsRow_WhenAbandonCommitConflicts`; `Run_ReleasesIdentity_WhenDeactivated`; `Run_ReleasesIdentity_WhenIdentityIsNotFound`; `Run_KeepsRowAndContinues_WhenProviderUnavailable` (two rows, first fails, second released); `Run_ContinuesWithNextRow_WhenAbandonCommitConflicts` (two lapsed rows, first commit conflicts, second abandoned); `Run_UsesOneScopePerRow_WhenProcessingRows` (scope factory substitute: `CreateScope` received once per row).

- [ ] **Step 1b: Integration tests** for what needs PostgreSQL and the running job (specifications, deletes, the owner's retry case); seed rows through `StoredPairings` and domain methods with the fixed clock; fake provider for identities:
  - `Run_AbandonsClaim_WhenWindowPassed`; `Run_KeepsClaim_WhenWindowOpen`.
  - `Run_ReleasesIdentity_WhenAbandonedLongerThanWindow` (provider user deactivated, `identity_released_at` set); `Run_KeepsIdentity_WhenAbandonedWithinWindow`.
  - `Run_KeepsRowAndRetries_WhenDeactivateFails`: provider fails `Deactivate` once (`FailNextDeactivates = 1`, Task 8); first run leaves the row with `identity_released_at` null; second run releases it (owner point 7.2).
  - `Run_ReleasesOtherRowsAndDeletes_WhenOneDeactivateFails`: two abandoned rows plus one unclaimed row expired 2 hours ago; the first `Deactivate` fails; the second row is released and the unclaimed row is deleted in the same run (security review M3, M4).
  - `Run_LogsNoPersonalData_WhenCompensating` (`LogCapture`: no code, name, key, OS or client version).
  - `Run_KeepsAbandonedPairing_WhenIdentityNotReleased`: claimed row, code expired 2 hours ago, abandoned, provider `Deactivate` failing: the unclaimed-row delete rule does not remove it.
  - `Run_DeletesCompletedPairing_WhenCompletedMoreThanOneDayAgo` (replaces the `ConfirmedAt` variant); `Run_DeletesReleasedPairing_WhenReleasedMoreThanOneHourAgo`.
  - Existing tests for unconfirmed rows and batching stay green.
- [ ] **Step 2: Run** the Devices unit tests and `--filter "FullyQualifiedName~ExpiredPairingsCleanupJobTests"`; expected FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run**; expected PASS.

### Task 10: Documentation and final gates

**Files:**
- Modify: `docs/backlog/epics/E04-devices.md` (S02 status `Done` and notes: decisions of the spec and the security review answers, the removed open points; S03 note on `pending` outliving `expiresAt`; E04-F04 notes on "not unpaired" and on requiring the `Devices` row in device authentication with one ADR update, spec decision 8), `docs/backlog/epics/E14-beta.md` (E14-F03 note: review confirmation limits 10 per parent, 1000 global, one request in flight per parent, start, poll, `MaxPending`), `docs/backlog/epics/E09-web-panel.md` (E09-F06-S01 notes from the spec "Documentation"; E09 note on the per-network limit), `docs/backlog/epics/E01-platform.md` (E01-F05 note: bring back a per-network limit for preview and confirm once the panel host forwards the client address through a trusted proxy)
- Modify: `.agents/rules/backend.md` (add after the "Devices authenticate as devices" bullet: "Every device-authenticated operation (REST endpoint, SignalR hub method, or any read that would rely on `FamilyIds` alone) loads the caller's `Device` row and answers `404` or refuses without it; device authentication itself does not check the row until E04-F04. Each device endpoint has a test with a device token whose `Device` row is missing, next to its `CrossFamily` tests.")
- Modify: `docs/architecture/security-and-privacy.md` (section 4 replace the "Confirmation is future work" bullet with the flow, beta limits, identical error, residual risks from the spec; section 7 pairing row stores the device name only while a claim is open; section 4 the corrected residual risk on identities without a device (security review M5) and the IPv6 /48 note in section 5)
- Modify: `docs/architecture/overview.md` section 8.1 step 3 (preview before naming)
- Modify: `docs/operations/test-scenarios/e2e/server/device-pairing.md` (preview, confirm, retry, attempt limit scenarios in the README format), `device-identities.md`, `devices.md` (runnability notes), `docs/operations/api-requests.md` (the sentence that only the test issuer produces device tokens)
- Modify: `.agents/rules/tests.md` (`FakeMachineIdentityProvider.FailNextCreates`, `FailNextDeactivates`, `BeforeCreate`; changed `ConfirmedPairings`; `PairingAttemptLimits` test constructor)

- [ ] **Step 1: Write the docs** listed above. No link to `docs/superpowers/` anywhere.
- [ ] **Step 2: Format** `dotnet csharpier format .`; then `dotnet csharpier check .`. Expected: no changes reported by the check.
- [ ] **Step 3: Tests** `dotnet test --solution server.slnf`. Expected: all pass.
- [ ] **Step 4: Architecture tests** `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: pass.
- [ ] **Step 5: Inspection gate** `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings or errors.
- [ ] **Step 6: Manual check** with Bruno against the local API (start, preview, confirm, poll `paired`) per `docs/operations/api-requests.md`; record the result in the S02 notes like S01's manual check.

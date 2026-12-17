# Pairing Claim and Revocation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Keep provisioning, compensation, and provider cleanup safe when confirmation races with polling, failures, or cleanup.

**Architecture:** Devices owns the pairing state and uses `xmin` to choose between completion and abandonment. Identity owns permanent tombstones, short per-device advisory locks, and asynchronous provider cleanup. Device authentication requires matching active Identity and Devices records.

**Tech Stack:** .NET, Mediator, EF Core, PostgreSQL, Zitadel, NUnit, FakeTimeProvider.

**Spec:** `docs/superpowers/specs/2026-12-15-device-registry-pairing-codes-design.md`

## Global Constraints

- Do not modify rules, ADRs, or architecture tests. Use module Contracts and Application adapters across module boundaries.
- Do not add dependencies or paid resources. Work only in the isolated worktree and test environment.
- Confirmed and failed states are mutually exclusive. Revoke only after failure is committed.
- Devices `revoked_at` records the committed Identity tombstone; a separate Identity marker records completed provider cleanup.
- Use `CreateBudget` 30 seconds, `ProvisioningLifetime` 60 seconds, `InFlightBound` 60 seconds, abandonment `lock_timeout` 5 seconds, and management HTTP total/attempt timeouts 5/2 seconds. These follow the measurements and margins in the spec; observed percentiles are not hard upper bounds.
- Use the already-authorized in-place `AddPairings` migration change. Preserve the PostgreSQL duplicate-key logging caveat.
- Run all `dotnet` commands from `src`. Format, verify, and update OpenAPI and documentation before marking S01 Done.

## Review Focus

- A delayed Create after a deleted failed pairing must be refused by the permanent tombstone.
- A lost Complete response must never revoke a completed device.
- Provider errors and stale reads must not falsely complete provider cleanup.
- A held request lock must not make the cleanup job wait for Identity.
- An identity without a matching Device must not authorize any DeviceToken endpoint.

## Task 0: Measure the existing provider path

**Files:** temporary helpers and results under the current session folder only.

- [x] Run the complete `IDeviceIdentities.Create` path against the isolated Zitadel compose and an isolated migrated PostgreSQL database. Record sample count, warm-up, p50, p95, p99, maximum, failures, and machine conditions without printing credentials or keys.
- [x] Exercise deactivate by ID against that provider, including a nonexistent ID and repeated deactivation. Record the observed statuses; cover `400` with stale lookup using the fake provider in Task 5.
- [x] Derive `CreateBudget`, `ProvisioningLifetime`, `InFlightBound`, the abandonment lock timeout, and management HTTP timeouts from the measurements and explicit margins. Record the method and limitations in the spec; put the lasting record in architecture documentation in Task 7. Clean up only the exact resources created for this measurement.

## Task 1: Pairing transitions and persistence

**Files:** `src/server/modules/devices/GameOver.Devices.Domain/Pairing/Pairing.cs`, `PairingState.cs`, `src/server/modules/devices/GameOver.Devices.Infrastructure/Data/PairingConfiguration.cs`, `Data/Migrations/20261217114401_AddPairings.cs`, its designer and model snapshot, and the existing Devices pairing tests.

- [ ] Write domain tests for `Claim`, `Complete`, `Abandon`, and `MarkRevoked`, including expiry boundaries, duplicate transitions, UTC timestamps, and mutually exclusive completed and failed states. Run them and observe the expected failures.
- [ ] Replace confirmation-at-claim with the four transitions and persist `claimed_at`, `completed_at`, `failed_at`, and `revoked_at`. Keep `device_id` unique and `xmin` as the concurrency token. Update the pending-capacity specification.
- [ ] Write and run two-context tests showing concurrent Complete and Abandon have exactly one winner, as well as the existing duplicate-device and migration tests. Update the unused-migration snapshot in place.

## Task 2: Abandonment and compensation

**Files:** Devices Application and Infrastructure pairing slices; `src/tests/integration/GameOver.Host.IntegrationTests/Devices/`.

- [ ] Write tests with transaction-commit gates for Complete succeeding before an exception, failing before commit, an `xmin` conflict, and an abandonment lock timeout. The fake revoker must verify the committed pairing is failed before accepting a revoke.
- [ ] Add a fresh-scope abandonment attempt that translates only expected concurrency and lock-timeout outcomes. Add one shared pairing compensator: completed returns without revoke; failed revokes; provisioning abandons then revokes; a conflict rereads once; timeout returns unavailable without revocation.
- [ ] Expose separate request and cleanup modes so the latter uses Identity's nonblocking revocation. Test that retrying compensation is idempotent and a timed-out attempt never calls revoke.

## Task 3: Poll

**Files:** `GetPairingStatusHandler.cs`, pairing status models, `PairingEndpoints.cs`, and existing Devices unit and integration poll tests.

- [ ] Write tests that provisioning stays pending after the original expiry with `expiresAt` equal to the claim deadline, and that non-overdue polls perform no write.
- [ ] Return an internal overdue indicator from the query. The endpoint invokes the abandonment/compensation attempt and repeats the query exactly once; an abandonment timeout returns `503`.
- [ ] Use 20 concurrent requests and a command probe to demonstrate exactly one abandonment write and no later confirmed result after expiry. Retain the existing anonymous rate-limit and missing-identity tests.

## Task 4: Devices cleanup

**Files:** `ExpiredPairingsCleanupJob.cs`, Devices Application cleanup orchestration, and `ExpiredPairingsCleanupJobTests.cs`.

- [ ] Write tests for inclusive retention boundaries, overdue abandonment, busy revocation, unrevoked failed requests retained after 24 hours with a warning, bounded batches, idempotency, and a failed item not preventing other items.
- [ ] Implement cleanup through the shared compensator and Application adapter. Delete unclaimed entries after one hour, completed entries after 24 hours, and failed entries one hour after the tombstone is recorded.
- [ ] Log and continue on individually identified expected failures and report an unsuccessful run after processing; preserve cancellation and propagate unexpected failures.

## Task 5: Identity tombstone and provider cleanup

**Files:** Identity Contracts, Application Devices and IdentityProvider slices, Infrastructure Identity data/migrations, advisory lock, Zitadel adapter and cleanup job; corresponding Identity unit and integration suites.

- [ ] Write tests for a delayed Create after tombstone, blocking Revoke versus Create, and TryRevoke returning busy without waiting while a second connection holds the same advisory lock. Hold provider cleanup at a gate and show a concurrent Create does not wait for that HTTP phase. Observe failures.
- [ ] Add permanent tombstones, `Revoke`, `TryRevoke`, and the Identity-local try-lock. Under the lock atomically record the tombstone and deactivate any local identity; check the tombstone before any provider call in Create.
- [ ] Write provider-cleanup tests for direct deactivate by device ID, failed requests, `400` with a stale lookup, retry, and cleanup completion only after `InFlightBound`. Implement the provider adapter and separate Identity cleanup marker without holding the request lock during HTTP.
- [ ] Apply measured explicit management timeouts. Test that a failed cleanup item is reported and does not prevent other items. Ensure a failed Identity job does not permanently starve Devices cleanup.

## Task 6: Device registration gate

**Files:** Identity Contracts and DeviceToken handling; Devices Application and Infrastructure registration adapters; `CurrentDeviceTests.cs` and Identity DeviceToken tests.

- [ ] Write tests for every DeviceToken endpoint: an active identity without a Device gets `401`, the wrong family gets `401`, and a matching registration is authorized. Observe the missing gate fail.
- [ ] Add `IDeviceRegistrations` in Identity.Contracts. Implement the cross-module adapter in Devices.Application and its primary-key lookup port in Devices.Infrastructure using `FamilyScope.AcrossFamilies` with a reason; do not cache negative results.
- [ ] Require both active identity and registration in DeviceToken processing. Update the existing missing-device endpoint expectations from `404` to `401`; run authorization and cross-family tests.

## Task 7: End-to-end regressions and documentation

**Files:** Devices integration helpers and tests, `docs/architecture/overview.md`, `docs/architecture/security-and-privacy.md`, backlog stories, `bruno/`, OpenAPI and E2E scenarios.

- [ ] Update `ConfirmedPairings` to claim, create identity, and complete with the Device. Exercise the delayed-Create race after a 25-hour cleanup and the crash between Create and compensation using controlled gates and FakeTimeProvider.
- [ ] Document S02's claim, budget, atomic completion and compensator requirements; S03 and E07's server-authoritative expiry; E04-F04's orphan process; and the measured timeout assumptions and residual provider risk.
- [ ] Regenerate OpenAPI and update Bruno and E2E scenarios for changed responses. Do not edit rule files or ADRs.

## Task 8: Owner's definition of done

- [ ] From `src`, format changed C# files, then run `dotnet csharpier check .`, `dotnet build server.slnf`, `dotnet build linux.slnf`, `dotnet test --solution server.slnf`, `dotnet test --solution linux.slnf`, `dotnet test --project tests\fitness\GameOver.ArchitectureTests\GameOver.ArchitectureTests.csproj`, and `dotnet test --project tests\fitness\GameOver.QualityTests\GameOver.QualityTests.csproj`.
- [ ] Read the complete results, address regressions without weakening tests or rules, and only then set S01 to Done. Report actual results, unresolved risks, the base commit and current branch to the owner in Russian.

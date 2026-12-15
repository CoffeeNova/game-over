# Pairing requests (PR 2) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Anonymous pairing requests for E04-F01-S01: start with the PC's public key, poll for the device's identity, single-use confirmation in domain and database, rate limits, global ceiling, cleanup.

**Architecture:** `UserCode` and the `Pairing` aggregate (not family-owned) in `GameOver.Devices.Domain`; start and poll slices in `Devices.Application`; `devices.pairings` with an `xmin` concurrency token; anonymous endpoints in `Devices.Api` with the rate limiter base from PR 1's base commit; Identity gains `IDevicePublicKeys`.

**Tech Stack:** .NET 11, C# 15, ASP.NET Core minimal APIs, `Microsoft.AspNetCore.RateLimiting`, EF Core + Npgsql, Mediator, Mapperly, NUnit, Shouldly, NSubstitute, Testcontainers, `Microsoft.Extensions.TimeProvider.Testing`.

**Spec:** `docs/superpowers/specs/2026-12-15-device-registry-pairing-codes-design.md` (sections Domain `Pairing`, Identity contract change, Application, Data, API rows for `pairing-requests`, Rate limits, Requirements for other stories, Delivery).

**Branch and worktree:** `feat/e04-f01-s01-pairing-requests`, created with `git switch -c feat/e04-f01-s01-pairing-requests --no-track <base commit>` from the base commit of PR 1 (subject `feat: Add client text rules, rate limiter base, and trusted proxies` on `feat/e04-f01-s01-device-registry`), in its own worktree. Commits are allowed in the worktree; never push. Merged after PR 1: then rebase on `origin/main`, delete and re-create this branch's migration, and rebuild the OpenAPI document.

## Global Constraints

- All `dotnet` commands run from `src/` of the worktree. Follow `.editorconfig`, `.agents/rules/csharp.md`, `csharp-style.md`, `backend.md`, `tests.md`.
- No new NuGet package. Commit messages: Conventional Commits, imperative subject, optional past-tense bullets, no test counts.
- Expected errors are `union` values; endpoint `switch` has a `null` arm, never `_`.
- Never log the user code, public key, client IP, OS version, or client version. Log the pairing ID and device ID only.
- User code alphabet `BCDFGHJKLMNPQRSTVWXZ`, length 8, display `XXXX-XXXX`. Lifetime 10 minutes. Poll interval 5 seconds.
- Client texts through `ClientText` (base) in the domain and through its constants in DataAnnotations.
- Rate limits: `PairingStart` 20 per 10 minutes per client network; `PairingPoll` chained: 600 per minute per client network first, then 30 per minute per pairing ID. Fixed window, `QueueLimit = 0`, `429` with `Retry-After`. Partition key `ClientNetwork.Of` (base).
- `Devices:Pairing:MaxPending` default 2000, at least 1, `ValidateOnStart`; at the ceiling start returns `503` with `Retry-After: 60` and logs a Warning.
- Start body limit 8 KB (`413`).
- Cleanup: unconfirmed pairings 1 hour after `expires_at`; confirmed pairings 24 hours after `confirmed_at`.
- Do not touch `GameOver.ArchitectureTests`. Keep the `Ping` sample.

## Review Focus

- A poll of a pairing confirmed without an identity (S02 compensation gave up) reads `expired`, not `500`. Test in Task P5.
- Two starts that draw the same user code: the second retries with a new code instead of `500`. Test in Task P4.
- A poll ID that is a valid GUID of a device, not a pairing, gives `404`. Test in Task P5.
- A start body that is valid JSON but `null` for every field gives `400`, not `500`. Test in Task P4.
- A poll from many networks with random IDs is refused by the network limit before a pairing partition is created (chain order). Test in Task P6 (601st request from one network gets `429` even with new IDs).

---

### Task P1: Identity public key check contract

**Files:**
- Create: `src/server/modules/identity/GameOver.Identity.Contracts/Devices/IDevicePublicKeys.cs`, `src/server/modules/identity/GameOver.Identity.Application/Devices/DevicePublicKeys.cs`
- Modify: `src/server/modules/identity/GameOver.Identity.Application/Bootstrap/IdentityApplicationBootstrap.cs`
- Test: `src/tests/unit/GameOver.Identity.UnitTests/Devices/DevicePublicKeysTests.cs`

**Interfaces:**
- Produces (namespace `GameOver.Identity.Contracts.Devices`): `public interface IDevicePublicKeys { DevicePublicKeyCheckResult Normalize(string publicKey); }`, `public sealed record NormalizedDevicePublicKey(string Pem)` (its `ToString` does not print the PEM), `public union DevicePublicKeyCheckResult(NormalizedDevicePublicKey, ValidationError);`.

- [ ] **Step 1: Write failing tests** with `TestKeys`: `Normalize_ReturnsPem_WhenKeyIsRsa2048` (equals `DevicePublicKey.Parse(input)` PEM); `Normalize_ReturnsValidationError_WhenKeyIsPrivate`/`IsRsa1024`/`IsEcdsa`/`TextIsEmpty`.
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Identity.UnitTests/GameOver.Identity.UnitTests.csproj --filter DevicePublicKeysTests`. Expected: build fails.
- [ ] **Step 3: Implement** `internal sealed class DevicePublicKeys : IDevicePublicKeys` over `DevicePublicKey.Parse`; `AddSingleton<IDevicePublicKeys, DevicePublicKeys>()`.
- [ ] **Step 4: Run** the same command. Expected: PASS.

### Task P2: Pairing domain

**Files:**
- Create in `src/server/modules/devices/GameOver.Devices.Domain/Pairing/`: `Pairing.cs`, `PairingState.cs`, `PairingUnavailableError.cs`, `UserCode.cs`
- Test in `src/tests/unit/GameOver.Devices.UnitTests/Pairing/`: `PairingTests.cs`, `UserCodeTests.cs`

**Interfaces:**
- Consumes: `ClientText` (base).
- Produces: `public sealed class Pairing : AggregateRoot` with `string UserCode`, `string PublicKey`, `string OsVersion`, `string ClientVersion`, `DateTimeOffset StartedAt`, `DateTimeOffset ExpiresAt`, `Guid? DeviceId`, `DateTimeOffset? ConfirmedAt`; `public static readonly TimeSpan Lifetime` (10 min), `PollInterval` (5 s); `public static PairingStartResult Start(UserCode code, string normalizedPublicKey, string osVersion, string clientVersion, DateTimeOffset now)`; `public PairingState StateAt(DateTimeOffset now)`; `public PairingConfirmResult Confirm(Guid deviceId, DateTimeOffset now)`; unions `PairingStartResult(Pairing, ValidationError)`, `PairingConfirmResult(Pairing, PairingUnavailableError)`; `public enum PairingState { Pending, Expired, Confirmed }`; `public sealed record PairingUnavailableError : IError;`. `public readonly record struct UserCode` with `public const string Alphabet = "BCDFGHJKLMNPQRSTVWXZ"`, `public const int Length = 8`, `string Value`, `string Display`, `static UserCode From(ReadOnlySpan<char> characters)` (throws for characters outside the alphabet: programmer error), `static UserCodeParseResult Parse(string? text)`, `union UserCodeParseResult(UserCode, ValidationError)`.

- [ ] **Step 1: Write failing tests.** `UserCodeTests`: `Parse_ReturnsCode_WhenInputHasLowerCaseDashAndSpaces` (`"bcdf-ghjk"`, `" BCDF GHJK "` give `Value == "BCDFGHJK"`, `Display == "BCDF-GHJK"`); `Parse_ReturnsValidationError_WhenInputHasVowel` (`"BCDF-GHJA"`); `..._WhenLengthIsNot8`; `..._WhenInputIsEmpty`. `PairingTests`: `Start_SetsExpiry_WhenInputIsValid` (`now + 10 min`); `Start_ReturnsValidationError_WhenClientTextIsInvalid`; `StateAt_ReturnsPending_WhenBeforeExpiry`; `StateAt_ReturnsExpired_WhenAtExpiry`; `Confirm_ReturnsPairing_WhenPending` (sets `DeviceId`, `ConfirmedAt`, state `Confirmed`); `Confirm_ReturnsPairingUnavailable_WhenAlreadyConfirmed`; `Confirm_ReturnsPairingUnavailable_WhenExpired`.
- [ ] **Step 2: Run** `--filter "PairingTests|UserCodeTests"`. Expected: build fails.
- [ ] **Step 3: Implement** the types.
- [ ] **Step 4: Run** the same filter. Expected: PASS.

### Task P3: Pairings table and single use in the database

**Files:**
- Create: `src/server/modules/devices/GameOver.Devices.Infrastructure/Data/PairingConfiguration.cs`; migration `AddPairings` (`dotnet ef migrations add AddPairings --project server/modules/devices/GameOver.Devices.Infrastructure --startup-project server/host/GameOver.Host --context DevicesDbContext --output-dir Data/Migrations`)
- Modify: `Data/DevicesDbContext.cs`, `Bootstrap/DevicesInfrastructureBootstrap.cs` (`IRepository<Pairing>`, `IReadRepository<Pairing>`), `.agents/rules/backend.md` (one bullet: an aggregate without the `FamilyId` token whose writes can race maps PostgreSQL `xmin` as its concurrency token; the handler maps the conflict to an expected error)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Devices/PairingPersistenceTests.cs`

**Interfaces:**
- Produces: `devices.pairings` (`id`, `user_code` char(8) unique, `public_key` varchar(2048), `os_version` varchar(100), `client_version` varchar(50), `started_at`, `expires_at` indexed, `device_id` nullable unique where not null, `confirmed_at` nullable); `xmin` row version (`builder.Property<uint>("Version").IsRowVersion()`, or the Npgsql-documented form for the pinned version); no `xmin` column in the migration.

- [ ] **Step 1: Write failing tests** (scopes as other persistence tests): `SaveChanges_RefusesSecondConfirm_WhenTwoContextsConfirmSamePairing` (second save throws `DbUpdateConcurrencyException`); `SaveChanges_RefusesPairing_WhenDeviceIdIsTaken`; `SaveChanges_RefusesPairing_WhenUserCodeIsTaken`.
- [ ] **Step 2: Run** `--filter PairingPersistence`. Expected: FAIL.
- [ ] **Step 3: Implement** configuration and migration; review the migration.
- [ ] **Step 4: Run** the same filter and `--filter Migrations`. Expected: PASS.

### Task P4: Start pairing

**Files:**
- Create in `GameOver.Devices.Application/Pairing/`: `StartPairing/StartPairingCommand.cs`, `StartPairingHandler.cs`, `StartPairingResult.cs` (with `PairingCapacityError`), `Models/PairingStartedModel.cs`, `PendingPairingsAt.cs`, `IUserCodeGenerator.cs`, `PairingOptions.cs`, `IPairingCodeConflicts.cs` (port that recognizes a unique violation on `user_code`; builder may choose another shape)
- Create in `GameOver.Devices.Infrastructure/Pairing/`: `RandomUserCodeGenerator.cs`, the conflict port implementation
- Create: `GameOver.Devices.Api/Pairing/PairingEndpoints.cs`; `src/shared/contracts/GameOver.Shared.Contracts/Devices/StartPairingRequest.cs`, `PairingRequestResponse.cs`
- Modify: Devices bootstraps (`AddValidation()` if not present yet, `AddOptions<PairingOptions>().BindConfiguration(PairingOptions.SectionName).ValidateDataAnnotations().ValidateOnStart()`, generator, conflict port, `MapPairingEndpoints()`), `DeviceRateLimits.cs` (`PairingStart` policy), `src/server/host/GameOver.Host/Properties/launchSettings.json` (`Devices__Pairing__MaxPending=2000` in all three profiles), `src/tests/integration/GameOver.Host.IntegrationTests/Authorization/EndpointAuthorization.cs` (allowlist both pairing routes; the poll route is added in P5)
- Create: `src/tests/integration/GameOver.Host.IntegrationTests/Devices/PairingTestHost.cs` (anonymous host with `FakeTimeProvider`, the `X-Test-Remote-Ip` startup filter from `RateLimitTestHost`, configurable `MaxPending`; derive from `TokenTestHost` so P5 gets the fake machine identity provider)
- Test: `src/tests/unit/GameOver.Devices.UnitTests/Pairing/StartPairingHandlerTests.cs`, `src/tests/integration/GameOver.Host.IntegrationTests/Devices/StartPairingTests.cs`

**Interfaces:**
- Consumes: `IDevicePublicKeys` (P1), `Pairing`, `UserCode` (P2), repositories (P3), `ClientText`, `DeviceRateLimits`, `ClientNetwork` (base).
- Produces: `public sealed record StartPairingCommand(string PublicKey, string OsVersion, string ClientVersion) : ICommand<StartPairingResult>;` `public union StartPairingResult(PairingStartedModel, ValidationError, PairingCapacityError);` `public sealed record PairingStartedModel(Guid PairingId, string UserCode, DateTimeOffset ExpiresAt, TimeSpan Interval);` `public interface IUserCodeGenerator { UserCode Next(); }` `public sealed class PairingOptions { public const string SectionName = "Devices:Pairing"; [Range(1, int.MaxValue)] public int MaxPending { get; init; } = 2000; }`. Route `POST /api/v1/devices/pairing-requests` → `201 PairingRequestResponse(Guid PairingId, string UserCode, DateTimeOffset ExpiresAt, int Interval)` with location of the poll route.

- [ ] **Step 1: Write failing unit tests**: `Handle_StoresNormalizedPem_WhenKeyIsValid`; `Handle_ReturnsValidationError_WhenKeyIsInvalid` (nothing added); `Handle_RetriesWithNewCode_WhenCodeIsTaken`; `Handle_Throws_WhenCodeIsTakenFourTimes`; `Handle_ReturnsCapacityError_WhenPendingReachesMaximum` (nothing added, Warning logged).
- [ ] **Step 2: Write failing integration tests**: `PostPairingRequests_ReturnsCreated_WhenRequestIsValid` (`userCode` matches `^[BCDFGHJKLMNPQRSTVWXZ]{4}-[BCDFGHJKLMNPQRSTVWXZ]{4}$`, `expiresAt == fixed now + 10 min`, `interval == 5`); `..._ReturnsBadRequest_WhenKeyIsPrivate`/`IsRsa1024`/`IsNotRsa`/`OsVersionHasCyrillic`/`ClientVersionIsTooLong`/`AllFieldsAreNull` (no row in each case); `..._ReturnsPayloadTooLarge_WhenBodyExceeds8Kb`; `..._ReturnsServiceUnavailable_WhenPendingReachesMaximum` (`MaxPending = 2`, `Retry-After` present); `Host_FailsStart_WhenMaxPendingIsZero`; `Host_ResolvesRandomUserCodeGenerator_WhenProductionServicesAreRegistered`; `PostPairingRequests_ReturnsTooManyRequests_WhenNetworkExceedsLimit` (21st from one IP with `Retry-After`; another IP still `201`); `..._SharesLimit_WhenIpv6AddressesShareSlash64`; `PostPairingRequests_LogsNoSecrets_WhenRequestIsValid` (`LogCapture`: no user code, PEM body, OS, client version, IP).
- [ ] **Step 3: Run** both projects with `--filter "StartPairing|Host_FailsStart_WhenMaxPending|Host_ResolvesRandomUserCode"`. Expected: FAIL.
- [ ] **Step 4: Implement** handler (ceiling count, key normalization, client text, code, add; retry on code conflict up to 3 times), endpoint (`AllowAnonymous`, request size metadata 8192, `RequireRateLimiting(DeviceRateLimits.PairingStart)`), options, registrations.
- [ ] **Step 5: Run** the same filters plus `--filter EndpointAuthorization`. Expected: PASS.

### Task P5: Poll pairing status

**Files:**
- Create in `GameOver.Devices.Application/Pairing/`: `GetPairingStatus/GetPairingStatusQuery.cs`, handler, result; `Models/PairingStatusModel.cs`; `PairingById.cs`; `PairingMapper.cs` (Mapperly where it fits)
- Create: `src/shared/contracts/GameOver.Shared.Contracts/Devices/PairingStatusResponse.cs` (`Status` `pending|expired|paired`, `ExpiresAt?`, `Interval?`, `Identity?` with `DeviceId`, `Subject`, `KeyId`, `TokenEndpoint`, `AssertionAudience`, `Scopes`)
- Modify: `PairingEndpoints.cs`, `DeviceRateLimits.cs` (`PairingPoll` chained policy), `EndpointAuthorization.cs` allowlist
- Create: `src/tests/integration/GameOver.Host.IntegrationTests/Devices/ConfirmedPairings.cs` (helper: confirm a started pairing like S02 will, with `Pairing.Confirm(newDeviceId)` saved through the Devices data layer and `IDeviceIdentities.Create(deviceId, familyId, pairing key)`; optional flag to skip the identity for the compensation case; no `Device` row needed)
- Test: `src/tests/unit/GameOver.Devices.UnitTests/Pairing/GetPairingStatusHandlerTests.cs`, `src/tests/integration/GameOver.Host.IntegrationTests/Devices/PairingStatusTests.cs`

**Interfaces:**
- Consumes: `IDeviceIdentities.Find` (existing), P4 host and endpoint.
- Produces: `public sealed record GetPairingStatusQuery(Guid PairingId) : IQuery<GetPairingStatusResult>;` `public union GetPairingStatusResult(PairingStatusModel, NotFoundError);` `GET /api/v1/devices/pairing-requests/{pairingId:guid}` → `200 PairingStatusResponse`, `404`, `429`.

- [ ] **Step 1: Write failing tests**: `GetPairingRequest_ReturnsPending_WhenNotConfirmed` (`expiresAt`, `interval`, no `identity`); `..._ReturnsExpired_WhenClockPassesExpiry` (advance 10 min); `..._ReturnsPaired_WhenConfirmed` (identity equals `IDeviceIdentities.Find`; raw body contains neither `BEGIN PUBLIC KEY` nor `PRIVATE`); `..._ReturnsExpired_WhenIdentityIsDeactivated`; `..._ReturnsExpired_WhenConfirmedWithoutIdentity`; `..._ReturnsNotFound_WhenIdIsUnknown`; `..._ReturnsNotFound_WhenIdBelongsToDevice`; `..._ReturnsTooManyRequests_WhenPairingExceedsLimit` (31st poll; another pairing from the same IP `200`); `..._ReturnsTooManyRequests_WhenNetworkExceedsLimit` (601st within a minute across new IDs). Unit: handler maps `Find` `NotFoundError` to expired.
- [ ] **Step 2: Run** `--filter PairingStatus`. Expected: FAIL.
- [ ] **Step 3: Implement** query, handler, endpoint (`AllowAnonymous`, `RequireRateLimiting(DeviceRateLimits.PairingPoll)`), chained limiter (network first).
- [ ] **Step 4: Run** the same filter plus `--filter EndpointAuthorization`. Expected: PASS.

### Task P6: Cleanup job

**Files:**
- Create: `src/server/modules/devices/GameOver.Devices.Infrastructure/Pairing/ExpiredPairingsCleanupJob.cs`
- Modify: `DevicesInfrastructureBootstrap.cs` (`AddScoped<ICleanupJob, ExpiredPairingsCleanupJob>()`), `src/tests/integration/GameOver.Host.IntegrationTests/Jobs/CleanupCommandTests.cs` (`Program_ExitsZero_WhenNoJobIsRegistered` no longer matches: rename and adjust it to the new truth, for example the command runs the Devices job and exits zero)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Devices/ExpiredPairingsCleanupJobTests.cs`

**Interfaces:**
- Produces: job `Name = "devices-pairings"`, constants `UnconfirmedRetention = 1 h`, `ConfirmedRetention = 24 h`, uses `TimeProvider`.

- [ ] **Step 1: Write failing tests**: `Run_DeletesUnconfirmedPairing_WhenExpiredMoreThanOneHourAgo`; `Run_KeepsUnconfirmedPairing_WhenExpiredLessThanOneHourAgo`; `Run_KeepsPendingPairing_WhenNotExpired`; `Run_DeletesConfirmedPairing_WhenConfirmedMoreThan24HoursAgo`; `Run_KeepsConfirmedPairing_WhenConfirmedLessThan24HoursAgo`.
- [ ] **Step 2: Run** `--filter "ExpiredPairingsCleanupJob|CleanupCommand"`. Expected: FAIL.
- [ ] **Step 3: Implement** with two `ExecuteDelete` calls.
- [ ] **Step 4: Run** the same filter. Expected: PASS.

### Task P7: Contract, collection, and documentation

**Files:**
- Modify: `src/server/host/openapi/gameover-api-v1.json` (regenerated; only the two pairing operations and their schemas)
- Create: `bruno/Devices/start-pairing.yml`, `get-pairing-status.yml` (and `folder.yml` if PR 1 is not merged yet; on rebase keep one)
- Create: `docs/operations/test-scenarios/e2e/server/device-pairing.md` (catalog format; start, poll pending, poll expired, start limit runnable now; paired poll and device endpoint scenarios runnable with S02)
- Modify: `docs/operations/test-scenarios/e2e/server/device-identities.md` (runnability note); `docs/architecture/security-and-privacy.md` (section 4 pairing codes per spec "Documentation", including the guessing estimate, the S02 and S03 requirements, the child-session invariant, the public key uniqueness invariant, the weak preview; section 7 `devices.pairings`, no IP stored); `docs/operations/local-development.md` (`Devices__Pairing__MaxPending`); `docs/backlog/epics/E01-platform.md` (E01-F05 note: set `Devices__Pairing__MaxPending` for the API and the jobs); `docs/backlog/epics/E04-devices.md` (S01 status `Done` after Task P8 passes, notes with decisions and the review; requirements in notes of S02, S03, E04-F04 per spec "Requirements for other stories"); `docs/backlog/epics/E07-windows-agent.md` (E07-F07 idea: show the family after pairing); `.agents/rules/tests.md` (`Devices/PairingTestHost`, `Devices/ConfirmedPairings`)
- No file outside `docs/superpowers/` links to the spec or the plans. No em-dashes, no hard wraps.

- [ ] **Step 1:** Build the host and check the OpenAPI diff is additive.
- [ ] **Step 2:** Write the Bruno requests; run start and poll against a local API (`docs/operations/api-requests.md`) and record the result in the story notes.
- [ ] **Step 3:** Update the docs above.

### Task P8: Definition of done

- [ ] **Step 1:** `dotnet csharpier format <changed paths>`, then `dotnet csharpier check .`. Expected: clean.
- [ ] **Step 2:** `dotnet build server.slnf` and `dotnet build linux.slnf`. Expected: 0 warnings, 0 errors.
- [ ] **Step 3:** `dotnet test --solution linux.slnf`. Expected: all pass.
- [ ] **Step 4:** `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: pass.
- [ ] **Step 5:** `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings or errors.
- [ ] **Step 6:** Commit; report results as they are.

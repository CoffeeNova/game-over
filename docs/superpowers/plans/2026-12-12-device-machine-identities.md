# Device Machine Identities Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

Written retroactively on 2026-12-12 from the implementation on `feat/E02-F05-S03-device-machine-identities` (commits `4c484a6`, `3fec020`); all steps are done. It records the task order, interfaces, and tests as built.

**Goal:** Identity `Contracts` create, find, and deactivate a PC's machine identity at the identity provider, bound to the PC's RSA public key, idempotently per device ID.

**Architecture:** `IDeviceIdentities` in `Identity.Contracts` sends Mediator commands and a query in `Identity.Application`. Handlers validate the key, take an advisory lock per device, drive the provider port `IMachineIdentities` through steps that are safe to repeat, and store a `DeviceIdentity` row last. The Zitadel adapter uses our device ID as the Zitadel user ID, so a retry cannot create a second user. Shared errors move to `BuildingBlocks.Contracts` so a `Contracts` interface can return them.

**Tech Stack:** .NET 11, C# 15 unions, EF Core + Npgsql, Mediator, `IApiClient` (ADR-0025), `Microsoft.IdentityModel.Protocols.OpenIdConnect` (discovery), NUnit, Shouldly, NSubstitute, Testcontainers, ArchUnitNET.

**Spec:** `docs/superpowers/specs/2026-12-12-device-machine-identities-design.md`

## Global Constraints

- Rules: `.agents/rules/backend.md`, `csharp.md`, `csharp-style.md`; `src/.editorconfig` (4 spaces `.cs`, 2 spaces `.csproj`/`.json`).
- All `dotnet` commands from `src/` of the worktree `E:\Repository\game-over-worktrees\E02-F05-S03`. Integration tests need a Docker engine.
- No new packages. No new settings. No endpoint, so no OpenAPI or Bruno change.
- Error namespace (exact): `GameOver.BuildingBlocks.Contracts.Errors`.
- Advisory lock key (exact): `device-identity:{deviceId:D}` hashed with `hashtextextended(key, 0)`.
- Key rules (exact): one PEM block labelled `PUBLIC KEY`, input at most 2048 characters, RSA 2048 to 4096 bits, normalized to exported SPKI PEM.
- Table (exact): `identity.device_identities` with `device_id` PK, `family_id`, `public_key` varchar(2048), `issuer` varchar(512), `subject` varchar(255), `key_id` varchar(255), `status` varchar(20) (`Active`, `Deactivated`), `created_at`, `deactivated_at`; unique `(issuer, subject)`. Migration name `AddDeviceIdentities`.
- Zitadel values (exact): machine name `Game Over device`, `ACCESS_TOKEN_TYPE_JWT`, metadata key `family_id` (value: ASCII of the family ID in `D` format), key expiry `2099-12-31T00:00:00Z`, scopes `openid`, `urn:zitadel:iam:org:project:id:{Audience}:aud`, `urn:zitadel:iam:user:metadata`.
- Logs carry the device ID only; no public key, family ID, subject, or token. Log templates (exact): `Creating device identity {DeviceId}.`, `Deactivating device identity {DeviceId}.`, `Deactivated unstored machine identity of device {DeviceId}.`
- Expected errors as `union`; `null => throw new UnreachableException()`, never `_ =>`.
- Do not weaken architecture tests, the inspection gate, or `.editorconfig` severities.

## Review Focus

- Two concurrent `Create` calls for one device: one machine user. Test in Task 4 (`Create_CreatesOneMachineUser_WhenTwoCallsRace`).
- A repeat `Create` after success must not rotate the key under the paired PC. Test in Task 3 (`Handle_ReturnsStoredIdentityWithoutProviderWrites_WhenRequestIsRepeated`).
- Provider fails after the machine user exists but before the row is stored: the retry completes the same user. Tests in Task 3 (per failing step) and Task 4.
- `Deactivate` when Zitadel already deactivated the user (crash between provider and row): succeeds. Test in Task 5 (`Deactivate_Succeeds_WhenUserIsInactiveOrMissing`) and the manual run in Task 6.
- A key that parses but has trailing DER bytes or extra text around the PEM block: refused. Tests in Task 2.

---

### Task 1: Move shared errors to BuildingBlocks.Contracts

**Files:**
- Move: `src/server/building-blocks/GameOver.BuildingBlocks.Domain/Errors/*.cs` → `src/server/building-blocks/GameOver.BuildingBlocks.Contracts/Errors/` (namespace `GameOver.BuildingBlocks.Contracts.Errors`)
- Modify: `GameOver.BuildingBlocks.Domain.csproj` (reference `GameOver.BuildingBlocks.Contracts`)
- Modify: every `using GameOver.BuildingBlocks.Domain.Errors;` (`rg -l` finds them)
- Modify: `src/tests/fitness/GameOver.ArchitectureTests/Graph/ReferenceRules.cs` (`BuildingBlockMayReference`: `"Domain" => to.Kind is BuildingBlockKind { Layer: "Contracts" }`; module layer `"Domain"` maps to `["Domain", "Contracts"]`)
- Test: `src/tests/fitness/GameOver.ArchitectureTests/Graph/ReferenceRulesTests.cs`
- Docs: ADR-0013 (error location), ADR-0014 (tables, rule line, enforcement line, update note), `.agents/rules/csharp-style.md`

**Interfaces:**
- Produces: `IError`, `NotFoundError`, `ValidationError(IReadOnlyList<string> Errors)`, `ConflictError`, `ForbiddenError` in `GameOver.BuildingBlocks.Contracts.Errors`.

- [ ] **Step 1: Add test cases** `DisallowedReferences_ReturnsNone_WhenAllowedReferenceIsPlanted("GameOver.Devices.Domain", "GameOver.BuildingBlocks.Contracts")` and `DisallowedReferences_ReportsViolation_WhenReferenceIsPlanted("GameOver.BuildingBlocks.Contracts", "GameOver.BuildingBlocks.Domain")`.
- [ ] **Step 2: Run** `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: the allowed case FAILS, and the real graph fails once the csproj reference is added.
- [ ] **Step 3: Move** the files, change the namespace and usings, add the reference, and update `ReferenceRules`.
- [ ] **Step 4: Run** `dotnet build server.slnf` and the architecture tests. Expected: build clean, all PASS.
- [ ] **Step 5: Update** ADR-0013, ADR-0014, and `csharp-style.md`.

### Task 2: Contracts and domain types

**Files:**
- Create: `src/server/modules/identity/GameOver.Identity.Contracts/Devices/IDeviceIdentities.cs`, `.../Devices/DeviceIdentityModels.cs`
- Create: `src/server/modules/identity/GameOver.Identity.Domain/Devices/DevicePublicKey.cs`, `.../Devices/DeviceIdentity.cs`
- Test: `src/tests/unit/GameOver.Identity.UnitTests/Devices/DevicePublicKeyTests.cs`, `.../Devices/TestKeys.cs`

**Interfaces:**
- Consumes: errors from Task 1.
- Produces: the Contracts types exactly as in the spec (Design, Contracts); `DevicePublicKey` with `const MinBits = 2048`, `MaxBits = 4096`, `MaxPemLength = 2048`, `string Pem`, `int Bits`, `static DevicePublicKeyResult Parse(string? text)`, `union DevicePublicKeyResult(DevicePublicKey, ValidationError)`; `DeviceIdentity : AggregateRoot` with `Guid FamilyId`, `string PublicKey`, `Issuer`, `Subject`, `KeyId`, `DeviceIdentityStatus Status`, `DateTimeOffset CreatedAt`, `DateTimeOffset? DeactivatedAt`, `bool IsActive`, `static Create(Guid deviceId, Guid familyId, DevicePublicKey publicKey, MachineAccount account, DateTimeOffset now)`, `bool Matches(Guid familyId, DevicePublicKey publicKey)`, `void Deactivate(DateTimeOffset now)`; `enum DeviceIdentityStatus { Active, Deactivated }`; `record MachineAccount(string Issuer, string Subject, string KeyId)`.

- [ ] **Step 1: Write failing tests** in `DevicePublicKeyTests`: `Parse_ReturnsKey_WhenRsaPublicKeyHasAllowedSize` (`[TestCase(2048)] [TestCase(3072)] [TestCase(4096)]`, `Bits` equals the size, `Pem` equals the input); `Parse_NormalizesPem_WhenKeyHasSurroundingWhitespaceAndCrLf`; `ValidationError` for `Parse_ReturnsValidationError_WhenKeyIsTooSmall` (1024, 1984; Windows CNG cannot create 2040), `..._WhenKeyIsTooLarge` (8192), `..._WhenKeyIsEllipticCurve`, `..._WhenTextIsPrivateKey` (PKCS#8), `..._WhenKeyIsPkcs1`, `..._WhenTextHasTwoBlocks`, `..._WhenTextFollowsBlock`, `..._WhenDerHasTrailingBytes`, `..._WhenTextIsNotAKey` (`null`, empty, blanks, `not a key`, a `PUBLIC KEY` block with `AAAA`), `..._WhenTextIsLongerThanLimit`.
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Identity.UnitTests/GameOver.Identity.UnitTests.csproj`. Expected: FAIL (types missing).
- [ ] **Step 3: Implement** the types. Parsing: `PemEncoding.TryFind`, only whitespace before and after the block, label `PUBLIC KEY`, `RSA.ImportSubjectPublicKeyInfo` with all bytes read, size in range; a `CryptographicException` becomes the validation error. `ToString` of request, model, key, and aggregate omits the key.
- [ ] **Step 4: Run** the unit tests. Expected: PASS.

### Task 3: Application slices and the provider port

**Files:**
- Create: `GameOver.Identity.Application/IdentityProvider/IMachineIdentities.cs`, `Devices/IDeviceIdentityLock.cs`, `Devices/DeviceIdentityMapping.cs`, `Devices/DeviceIdentities.cs`, `Devices/CreateDeviceIdentity/{CreateDeviceIdentityCommand,CreateDeviceIdentityHandler}.cs`, `Devices/DeactivateDeviceIdentity/{DeactivateDeviceIdentityCommand,DeactivateDeviceIdentityHandler}.cs`, `Devices/FindDeviceIdentity/{FindDeviceIdentityQuery,FindDeviceIdentityHandler}.cs`
- Modify: `Bootstrap/IdentityApplicationBootstrap.cs` (`services.AddScoped<IDeviceIdentities, DeviceIdentities>()`)
- Test: `src/tests/unit/GameOver.Identity.UnitTests/Devices/{CreateDeviceIdentityHandlerTests,DeactivateDeviceIdentityHandlerTests,FindDeviceIdentityHandlerTests,FakeMachineIdentities,InMemoryDeviceIdentities}.cs`

**Interfaces:**
- Consumes: Task 2 types; `IRepository<DeviceIdentity>`, `IReadRepository<DeviceIdentity>`, `IOptions<IdentityProviderOptions>` (`Issuer`), `TimeProvider`.
- Produces: `IMachineIdentities` (spec, Application); `sealed record MachineUser(string Subject, bool IsActive)`; `sealed record MachineSignIn(Uri TokenEndpoint, string AssertionAudience, IReadOnlyList<string> Scopes)`; `IDeviceIdentityLock.Acquire(Guid deviceId, CancellationToken)`; `CreateDeviceIdentityCommand(Guid DeviceId, Guid FamilyId, string PublicKey) : ICommand<CreateDeviceIdentityResult>`; `DeactivateDeviceIdentityCommand(Guid DeviceId) : ICommand<DeactivateDeviceIdentityResult>`; `FindDeviceIdentityQuery(Guid DeviceId) : IQuery<FindDeviceIdentityResult>`; handlers `public sealed`.

- [ ] **Step 1: Write test doubles.** `FakeMachineIdentities`: in-memory users keyed by subject, `FailBefore` (public enum `FakeStep { Find, Create, SetFamily, ReplaceKey, Deactivate, SignIn }`) throws `HttpRequestException` once, counters `Calls` and `CreateCalls`. `InMemoryDeviceIdentities`: an `IRepository` substitute whose `Add` stays pending until `Commit()` (the test commits only a successful result).
- [ ] **Step 2: Write failing tests.** Create: `Handle_CreatesMachineUserAndStoresIdentity_WhenNoIdentityExists`; `Handle_LeavesOneMachineUserWithOneKey_WhenRetriedAfterProviderFailure` (`[TestCase]` per `Find`, `Create`, `ReplaceKey`, `SignIn`: `CreateCalls` 1, one key equal to the stored `KeyId`); `Handle_CompletesExistingMachineUser_WhenRetryFailsAgainAtSetFamily`; `Handle_ReturnsStoredIdentityWithoutProviderWrites_WhenRequestIsRepeated` (only one more provider call, for sign-in); `ConflictError` for another family, another key, deactivated row, inactive unstored machine user; `Handle_ReturnsValidationErrorWithoutLockOrProviderCalls_WhenKeyIsInvalid`; `Handle_LocksDeviceBeforeReading_WhenCommandIsHandled` (`Received.InOrder`); `Handle_LogsDeviceIdOnly_WhenCreated`; `ToString_OmitsPublicKey_WhenCommandAndRequestArePrinted`. Deactivate: active (provider and row deactivated, `DeactivatedAt` now, log), provider failure keeps the row active, already deactivated (no provider calls), unstored machine user deactivated, `NotFoundError` when neither exists, lock before read. Find: active returns sign-in data; deactivated and unknown return `NotFoundError`.
- [ ] **Step 3: Run** the unit tests. Expected: FAIL (types missing).
- [ ] **Step 4: Implement** per the spec (Design, Application). The create handler switches on `DevicePublicKey.Parse` and keeps each method under about 15 lines (`CreateOrFind`, `Existing`, `Create`, `EnsureMachineUser`). The model is built by hand in `DeviceIdentityMapping.ToModel(DeviceIdentity, MachineSignIn)` because it has two sources.
- [ ] **Step 5: Run** the unit tests. Expected: PASS.

### Task 4: Persistence, lock, and Contracts integration

**Files:**
- Create: `GameOver.Identity.Infrastructure/Persistence/Configurations/DeviceIdentityConfiguration.cs`, `Devices/AdvisoryDeviceIdentityLock.cs`, migration `Persistence/Migrations/<timestamp>_AddDeviceIdentities.cs` (+ Designer, snapshot)
- Modify: `Persistence/IdentityDbContext.cs` (apply the configuration), `Bootstrap/IdentityInfrastructureBootstrap.cs` (repositories for `DeviceIdentity`, the lock)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Devices/{DeviceIdentitiesTests,FakeMachineIdentityProvider}.cs`; modify `Identity/IdentitySchemaTests.cs`

**Interfaces:**
- Consumes: Task 3 handlers and ports.
- Produces: the table from Global Constraints; `IDeviceIdentities` resolvable from the host container.

- [ ] **Step 1: Write failing tests** with `MigratedDatabase` and the fake port (registered with `services.Replace(ServiceDescriptor.Singleton<IMachineIdentities>(fake))`; the fake waits 200 ms in `CreateMachineUser`, so an unserialized race would create two users): `Create_StoresIdentityAndReturnsSignInData_WhenRequestIsValid` (row = family, normalized key, `https://issuer.test`, subject, key ID, `Active`, no deactivation time; the fake received the family and the key), `Create_StoresOnlyIdentityColumns_WhenRequestIsValid` (columns exactly `created_at,deactivated_at,device_id,family_id,issuer,key_id,public_key,status,subject`), `Create_CreatesOneMachineUser_WhenTwoCallsRace`, `Create_CompletesIdentity_WhenRetriedAfterProviderFailure` (no row after the failure), `Create_ReturnsValidationErrorAndStoresNothing_WhenKeyIsTooSmall`, `Deactivate_DeactivatesIdentityAndHidesIt_WhenIdentityIsActive`, `Find_ReturnsIdentity_WhenIdentityIsActive`, `Find_ReturnsNotFound_WhenDeviceIsUnknown`. In `IdentitySchemaTests`, rename to `Migrate_CreatesParentAndDeviceIdentityTables_WhenIdentityModuleMigrates` and expect `__EFMigrationsHistory,device_identities,parents`.
- [ ] **Step 2: Run** `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~Identity.Devices|FullyQualifiedName~IdentitySchema"`. Expected: FAIL.
- [ ] **Step 3: Implement** the configuration (`Id` column `device_id`, `Status` as string), the lock (same shape as `AdvisoryParentLock`), and the registrations. Generate the migration with the command in `docs/operations/local-development.md` (Add a migration), with `Database__ConnectionString` and the start-validated settings set; check that it only creates the table and the index.
- [ ] **Step 4: Run** the same filter. Expected: PASS.

### Task 5: Zitadel adapter

**Files:**
- Create: `GameOver.Identity.Infrastructure/IdentityProvider/Zitadel/{ZitadelMachineIdentities,ZitadelMachineUsers,IZitadelMachineUsers,ZitadelPaths}.cs`, `Zitadel/Models/{UserModels,KeyModels,OrganizationModels}.cs`
- Modify: `Zitadel/ZitadelJsonContext.cs` (register the new models), `Zitadel/ZitadelClient.cs` (use `ZitadelPaths.Segment`), `Bootstrap/IdentityInfrastructureBootstrap.cs` (`IZitadelMachineUsers`, `IMachineIdentities` as singletons)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/Devices/{ZitadelMachineIdentitiesTests,ZitadelFake}.cs`

**Interfaces:**
- Consumes: `IMachineIdentities` (Task 3), `[FromKeyedServices(IdentityProviderHttpClient.Management)] IApiClient`, `IZitadelManagementTokens`, `IProviderMetadata`, `IOptions<IdentityProviderOptions>`.
- Produces: `internal interface IZitadelMachineUsers { Task<string> GetOrganizationId(ct); Task<UserItem?> GetUser(string userId, ct); Task<bool> Create(CreateUserRequest, ct) /* false on 409 */; Task SetMetadata(string userId, SetMetadataRequest, ct); Task<IReadOnlyList<string>> ListKeyIds(string userId, ct); Task RemoveKey(string userId, string keyId, ct); Task<string> AddKey(string userId, AddKeyRequest, ct); Task<bool> Deactivate(string userId, ct) /* false on 400, true on 404 */; }`.

- [ ] **Step 1: Write the fake.** `ZitadelFake : HttpMessageHandler` serves discovery (`issuer`, `jwks_uri`, `token_endpoint` under `https://issuer.test`), `/keys`, `/oauth/v2/token`, `/management/v1/orgs/me` (`org-1`), `POST /v2/users/new` (`409` for an existing ID), `GET /v2/users/{id}` (`404` when missing), metadata, key search, add, and delete, and deactivate (`400` when inactive or when `RefuseDeactivation` is set, `404` when missing). It records method, path, authorization, and body.
- [ ] **Step 2: Write failing tests** with the factory set up like `ZitadelAccountsTests` (service account key setting, `UseIdentityProviderHandler`, fake logging): `CreateMachineUser_CreatesUserWithDeviceIdAndFamilyMetadata_WhenUserIsNew` (body values from Global Constraints; every request except the token request carries the management bearer); `CreateMachineUser_SetsFamilyMetadata_WhenUserAlreadyExists`; `CreateMachineUser_ReadsOrganizationOnce_WhenCalledTwice`; `FindMachineUser_ReturnsUserState_WhenLookedUpByDeviceId` (missing, active, inactive); `ReplaceKey_RemovesOldKeysAndAddsPublicKey_WhenUserHasKeys` (deletes in order, user filter, `publicKey` decodes to the PEM, expiry more than 50 years ahead, no key in logs); `Deactivate_DeactivatesUser_WhenUserIsActive`; `Deactivate_Succeeds_WhenUserIsInactiveOrMissing`; `Deactivate_Throws_WhenProviderRefusesActiveUser` (message without the subject); `GetSignIn_ReturnsDiscoveryTokenEndpointAndProjectScopes_WhenProviderIsConfigured`; `Operations_LogNoFamilyOrToken_WhenMachineUserIsCreated`.
- [ ] **Step 3: Run** the filter `FullyQualifiedName~ZitadelMachineIdentities`. Expected: FAIL.
- [ ] **Step 4: Implement** per the spec (Design, Infrastructure). `GetUser` turns an `ExternalApiException` with status `404` into `null` (the typed send cannot accept a status). `UserItem.State` is compared with `USER_STATE_ACTIVE` and `USER_STATE_INACTIVE`.
- [ ] **Step 5: Run** the filter, then `FullyQualifiedName~ZitadelAccounts` (the shared path helper). Expected: PASS.

### Task 6: Scenarios, docs, and the manual run against Zitadel

**Files:**
- Create: `docs/operations/test-scenarios/e2e/server/device-identities.md` (`SRV-DID-01` own key gets a token with `sub`, project `aud`, `family_id`, no refresh token; `SRV-DID-02` another key refused; `SRV-DID-03` deactivated identity refused; status `Manual`, runnable once E04-F01-S01/S02 exist)
- Modify: ADR-0024 (implementation note), `docs/architecture/security-and-privacy.md` sections 4 and 7, `docs/backlog/epics/E02-identity.md` (status `In progress`, notes with the owner decisions, the contract for E04, the manual run results)
- Scratch (git-ignored): `.scratch/e02-f05-s03/` harness

- [ ] **Step 1: Write** the scenarios and docs.
- [ ] **Step 2: Start the dev compose** per `docs/operations/local-development.md` (Identity provider, Set up): `init`, `up -d --wait --build`, `apply`. The old spike stack on port 8080 is stopped first (owner approval of 2026-12-12).
- [ ] **Step 3: Run the harness** as a temporary `[Explicit]` test in the integration project (the host's `Program` is internal), reading the API settings from User Secrets `gameover-host`, against a migrated test database. Check: create returns sign-in data, and a repeat returns the same key ID; the JWT profile grant (RS256, `kid` = key ID, `iss` = `sub` = subject, `aud` = assertion audience) answers `200` with the expected claims; another key gets `400 invalid_grant`; another family gets `ConflictError`; after deactivation the grant gets `400`; an unstored machine user is deactivated; a retry after a lost row reuses the user; deactivating an already-inactive user succeeds.
- [ ] **Step 4: Move** the harness to `.scratch/`, `down` the dev compose (keep data), restart the spike stack, and record the results in the story notes.

### Task 7: Definition of done

- [ ] **Step 1:** `dotnet csharpier format .`, then `dotnet csharpier check .`. Expected: clean.
- [ ] **Step 2:** `dotnet build GameOver.slnx`. Expected: 0 warnings, 0 errors (the known StaticFiles runtime message during OpenAPI generation is accepted), and `server/host/openapi/gameover-api-v1.json` unchanged.
- [ ] **Step 3:** `dotnet test --solution server.slnf` and `dotnet test --solution windows.slnf`. Expected: all PASS.
- [ ] **Step 4:** `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no findings. Fix findings in code; never suppress them.

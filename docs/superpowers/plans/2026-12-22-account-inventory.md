# Account Inventory and Mapping Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

Story: E04-F02-S01

Communication: OpenCode session `ses_d62042a38ffd3W8ipUzJCVyOsM` on this PC, no channel branch (owner decision). Ask with the Code Mode tool `tools.opencode.session.prompt({ sessionID, text })`. Your first message must contain your own return address (the `sessionID` global in Code Mode, or `OPENCODE_SESSION_ID` in the shell). This replaces every `story-comm.sh` step of the `implement-story` skill; a missing `comm/e04-f02-s01` branch is not a reason to stop.

**Goal:** A PC reports its Windows accounts, parents see them and map them to children, and mappings and old accounts are cleaned up.

**Architecture:** `DeviceAccount` is its own aggregate and table in the Devices module. Four thin endpoints call Mediator slices; the list comparison is pure domain code. Devices asks Families through a new `Contracts` interface whether a child exists, and reacts to `ChildProfileRemoved`. A second Devices cleanup job deletes accounts removed 90 days ago.

**Tech Stack:** .NET 11, C# 15, ASP.NET Core minimal APIs, EF Core with Npgsql, Mediator, Mapperly, Ardalis.Specification, NUnit, Shouldly, NSubstitute, Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-22-account-inventory-design.md`

**Worktree and branch:** `E:\Repository\game-over-worktrees\E04-F02-S01`, `feat/e04-f02-s01-account-inventory`

## Global Constraints

- Read `.agents/rules/backend.md`, `tests.md`, `csharp.md`, and `csharp-style.md` first. Run `dotnet` from `src/`.
- 1 to 50 accounts per list; at most 200 stored accounts per device, removed ones included; names at most 256 characters; SID column 64; 6 requests per minute per device; body limit 128 KB (131072 bytes); retention 90 days; delete batches of 1000.
- Names and SIDs never appear in logs, error texts, or `ToString`. The parent API never returns a SID.
- A foreign device, a foreign child, and an unknown child give the same `404`.
- No locks, no new dependency, no outbox, no reconciliation job.
- Nothing outside `docs/superpowers/` may mention the spec or this plan.
- No em-dashes; Markdown paragraphs are never hard-wrapped.

## Review Focus

- A `null` item inside `accounts`: `400`, not `500` (Task 3).
- An item without `isAdmin`: `400`, because a silent `false` would hide an administrator (Task 3).
- Names with Cyrillic letters or an emoji outside the basic plane stay intact (Task 1).
- Two accounts of one child: unmapping one leaves the other mapped (Task 5).
- A device at the cap of 200 stored accounts: the report still succeeds, and mapped accounts outlive unmapped removed ones (Task 1).
- Two overlapping reports with the same new SID: one gets `500`, no duplicate row appears, and no SID or name is logged (Task 3).

---

### Task 1: Domain

**Files:**
- Create in `src/server/modules/devices/GameOver.Devices.Domain/Accounts/`: `AccountSid.cs`, `AccountName.cs`, `AccountReport.cs`, `DeviceAccount.cs`, `AccountInventory.cs`
- Create: `src/server/modules/devices/GameOver.Devices.Domain/Text/InvisibleCharacters.cs`
- Modify: `src/server/modules/devices/GameOver.Devices.Domain/Devices/DeviceName.cs` (use `InvisibleCharacters`, drop its private `IsInvisible`)
- Test in `src/tests/unit/GameOver.Devices.UnitTests/Accounts/`: `AccountSidTests.cs`, `AccountNameTests.cs`, `AccountInventoryTests.cs`, `DeviceAccountTests.cs`

**Interfaces (produces):**

```csharp
internal static class InvisibleCharacters { public static bool Contains(Rune rune); } // Control, Format, LineSeparator, ParagraphSeparator

public static class AccountSid { public const int MaxLength = 64; public static bool IsValid(string? value); }

public static class AccountName { public const int MaxLength = 256; public static string? Clean(string? name); }

public sealed record AccountReport(string Sid, string? DisplayName, bool IsAdmin); // ToString returns only the type name

public sealed class DeviceAccount : AggregateRoot, IFamilyOwned
{
    public static readonly TimeSpan RemovedRetention = TimeSpan.FromDays(90);
    // Guid FamilyId, Guid DeviceId, string Sid, string? DisplayName, bool IsAdmin, Guid? ChildId, DateTimeOffset? RemovedAt
    public static DeviceAccount Create(Guid familyId, Guid deviceId, AccountReport report); // cleans the name
    public void Update(AccountReport report);        // cleans the name, clears RemovedAt, keeps ChildId
    public void MarkRemoved(DateTimeOffset now);     // keeps an earlier RemovedAt and ChildId
    public void MapTo(Guid childId);
    public void Unmap();
}

public static class AccountInventory
{
    public const int MaxAccounts = 50;
    public const int MaxStored = 200; // per device, removed ones included
    public static AccountInventoryResult Apply(
        Device device, IReadOnlyList<DeviceAccount> stored, IReadOnlyList<AccountReport> reported, DateTimeOffset now);
}
// RemovedCount: newly marked only. Evicted: stored accounts to delete now because of MaxStored
public sealed record AccountInventoryApplied(IReadOnlyList<DeviceAccount> Added, int RemovedCount, IReadOnlyList<DeviceAccount> Evicted);
public union AccountInventoryResult(AccountInventoryApplied, ValidationError);
```

- [ ] **Step 0: Verify the Entra SID form** when an Entra-joined PC is at hand: `whoami /user` must print `S-1-12-1-` plus four numbers. If it differs, ask the designer before Step 1. Without such a PC, continue; E04-F02-S02 keeps the check.
- [ ] **Step 1: Write the failing tests**
  - `IsValid_ReturnsTrue_WhenSidIsUserAccount`: `S-1-5-21-1004336348-1177238915-682003330-1001`, `S-1-12-1-1-2-3-4294967295`.
  - `IsValid_ReturnsFalse_WhenSidIsNotUserAccount`: `null`, `""`, `S-1-5-18`, `S-1-5-32-544`, `S-1-5-80-1-2-3-4`, `S-1-5-21-1-2-3`, `S-1-5-21-1-2-3-4-5`, `S-1-5-21-01-2-3-1001`, `S-1-5-21-1-2-3-4294967296`, `S-1-5-21-1-2-3-1001\n`, `s-1-5-21-1-2-3-1001`, a SID with Arabic-Indic digits.
  - `Clean_ReturnsReadableName_WhenNameVaries`: `" Masha "` gives `"Masha"`; `"Ma\u202Esha"`, `"Ma\u200Bsha"`, `"Ma\0sha"`, `"Ma\u2028sha"`, `"Ma\ud800sha"` give `"Masha"`; `"Маша 🦊"` is unchanged; `null`, `""`, `"\u200B "` give `null`.
  - `Clean_CutsWithoutSplittingCharacter_WhenNameIsTooLong`: 255 `a` plus `🦊` gives 255 `a`; 257 `a` gives 256 `a`. Trim again after the cut, so 255 `a`, a space, and `b` gives 255 `a`.
  - `Apply_AddsUnmappedAccount_WhenSidIsUnknown` (family and device IDs from the device, `ChildId` and `RemovedAt` null); `Apply_UpdatesAndKeepsMapping_WhenSidIsKnown`; `Apply_MarksRemovedAndKeepsMapping_WhenSidIsMissing`; `Apply_KeepsFirstRemovalTime_WhenSidIsStillMissing` (`RemovedCount` is 0); `Apply_RestoresMappedAccount_WhenRemovedSidReturns`.
  - `Apply_ReturnsValidationErrorAndChangesNothing_WhenListIsInvalid`: 0 accounts, 51 accounts, a duplicate SID, one invalid SID among valid ones. Stored accounts are unchanged and no error text contains the SID or the name.
  - `Apply_EvictsNothing_WhenStoredAccountsReachCap` (exactly 200 after the report); `Apply_EvictsLongestRemovedUnmapped_WhenCapIsExceeded` (a mapped account removed even earlier stays); `Apply_EvictsLongestRemovedMapped_WhenNoUnmappedIsLeft`; `Apply_KeepsReturningAccount_WhenCapIsExceeded` (the longest removed account is in the list again).
  - `ToString_ContainsNoPersonalData_WhenReportIsPrinted`.
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Devices.UnitTests/GameOver.Devices.UnitTests.csproj`. Expected: build fails because the types are missing.
- [ ] **Step 3: Implement.** SID: a generated regex with `[0-9]` (not `\d`) and `\z`, two alternatives for the prefix, exactly four numbers without leading zeros, then `uint.TryParse` per number. Validate the whole list before touching any account. Choose the evicted accounts last, after adding, restoring, and marking: only removed ones, ordered by unmapped first, then `RemovedAt`, then `Id`, as many as exceed `MaxStored`.
- [ ] **Step 4: Run** the same command. Expected: all pass, including the existing `DeviceName` tests.

### Task 2: Persistence

**Files:**
- Create: `src/server/modules/devices/GameOver.Devices.Infrastructure/Data/DeviceAccountConfiguration.cs`, migration `AddDeviceAccounts`
- Modify: `DevicesDbContext.cs`, `Bootstrap/DevicesInfrastructureBootstrap.cs` (`IRepository<DeviceAccount>`, `IReadRepository<DeviceAccount>`)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Devices/StoredAccounts.cs`, `DeviceAccountPersistenceTests.cs`

**Interfaces (produces):** test helper `internal static class StoredAccounts` with `Create(Device device, string sid, string? name = "Masha", bool isAdmin = false)`, `Save(IServiceProvider services, params DeviceAccount[] accounts)` (one scope per family, parent caller), and `List(IServiceProvider services, Guid familyId, Guid deviceId)` (every row of the device, removed ones too).

- [ ] **Step 1: Write the failing tests**: `SaveChanges_StoresAccount_WhenWrittenThroughOwnFamilyScope`; `List_ReturnsNothing_WhenReadThroughOtherFamilyScope`; `SaveChanges_Throws_WhenSidExistsOnDevice` (`DbUpdateException`, and the captured logs do not contain the SID or the name); `SaveChanges_StoresBoth_WhenSidExistsOnOtherDevice`.
- [ ] **Step 2: Run** `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~DeviceAccountPersistence"` (adjust the filter syntax to the runner if it is refused). Expected: FAIL.
- [ ] **Step 3: Implement** the configuration as in the spec's Data table: table `device_accounts`, `ValueGeneratedNever` key, `DomainEvents` ignored, lengths from the domain constants, unique index on device and SID, indexes on `ChildId` and `RemovedAt`, foreign key to `Device` with cascade delete and no navigation.
- [ ] **Step 4: Generate the migration** with `dotnet ef migrations add AddDeviceAccounts --project server/modules/devices/GameOver.Devices.Infrastructure --startup-project server/host/GameOver.Host --context DevicesDbContext --output-dir Data/Migrations` (settings in `docs/operations/local-development.md`). Review it: one new table and its indexes, nothing else changed.
- [ ] **Step 5: Run** the filtered tests plus the `Migrations` tests of the same project. Expected: pass.

### Task 3: The PC reports its accounts

**Files:**
- Create in `src/shared/contracts/GameOver.Shared.Contracts/Devices/`: `ReportAccountsRequest.cs` (both records), `AccountFields.cs` (`MaxAccounts = 50`)
- Create in `src/server/modules/devices/GameOver.Devices.Application/Accounts/`: `AccountsOfDevice.cs`, `ReportAccounts/ReportAccountsCommand.cs`, `ReportAccounts/ReportAccountsHandler.cs`
- Create: `src/server/modules/devices/GameOver.Devices.Api/Accounts/AccountEndpoints.cs`
- Modify: `DevicesModuleBootstrap.cs` (map the endpoints), `RateLimiting/DeviceRateLimits.cs`, `src/server/host/openapi/gameover-api-v1.json` (regenerated by the host build)
- Create: `bruno/Devices/report-accounts.yml`
- Test: `src/tests/unit/GameOver.Devices.UnitTests/Accounts/ReportAccountsHandlerTests.cs`, `ReportAccountsRequestParityTests.cs`; `src/tests/integration/GameOver.Host.IntegrationTests/Devices/AccountApi.cs`, `ReportAccountsTests.cs`

**Interfaces (produces):**

```csharp
public sealed record ReportAccountsRequest(
    [property: Required, MinLength(1), MaxLength(AccountFields.MaxAccounts)] IReadOnlyList<ReportedAccount> Accounts);
public sealed record ReportedAccount(
    [property: Required] string Sid, string? DisplayName, [property: JsonRequired] bool IsAdmin);

public sealed record ReportAccountsCommand(IReadOnlyList<AccountReport> Accounts) : ICommand<ReportAccountsResult>;
public sealed record AccountsReported(int Reported, int Added, int Removed, int Evicted);
public union ReportAccountsResult(AccountsReported, ValidationError, NotFoundError);

internal sealed class AccountsOfDevice : Specification<DeviceAccount> // (Guid deviceId), removed ones included

// DeviceRateLimits: public const string AccountsReport = "AccountsReport"; own policy, 6 per minute per device
// AccountApi (tests): Report(host, token, params object[] accounts), Account(sid, name, isAdmin)
```

All request records and the command override `ToString` to the type name.

- [ ] **Step 1: Write the failing unit tests**: `Handle_ReturnsNotFound_WhenDeviceRowIsMissing` (nothing added); `Handle_AddsNewAccounts_WhenListIsValid` (repository `Add` per new account, counts correct); `Handle_DeletesEvictedAccounts_WhenCapIsExceeded` (repository `Remove` per evicted account); `Handle_ReturnsValidationError_WhenListIsInvalid` (no `Add`); `GetCustomAttribute_MatchesDomainLimit_WhenRequestIsRead` (`AccountInventory.MaxAccounts`).
- [ ] **Step 2: Write the failing integration tests** in `ReportAccountsTests`:
  - `PutAccounts_StoresAndReplacesList_WhenRequestIsValid`: `204`, then a second list updates one account, adds one, and marks one removed (`StoredAccounts.List`).
  - `PutAccounts_ReturnsBadRequest_WhenListIsInvalid`: empty list, `null` item, item without `isAdmin`, duplicate SID; stored accounts unchanged and the body contains no SID.
  - `PutAccounts_ReturnsNotFound_WhenDeviceRowIsMissing` through `CrossFamily.AssertNotFoundForOtherFamilyDevice`, whose device has no `Device` row; `PutAccounts_ReturnsUnauthorized_WhenCallerIsParent`; `PutAccounts_ReturnsUnauthorized_WhenNoToken`.
  - `PutAccounts_ReturnsPayloadTooLarge_WhenBodyExceedsLimit`: use `PairingTestHost`, because only Kestrel enforces the limit; a body above 131072 bytes gives `413`.
  - `PutAccounts_AcceptsLongestList_WhenNamesAreEscaped`: 50 accounts with 256 Cyrillic characters each, sent as `\uXXXX` escapes, give `204` on the same Kestrel host.
  - `PutAccounts_ReturnsTooManyRequests_WhenDeviceExceedsLimit`: the 7th request gives `429` with `Retry-After`; another device gets `204`, and the first device can still call `PUT /devices/me/client`.
  - `PutAccounts_DoesNotChangeOtherDevice_WhenSameFamily`: both devices report the same SID.
  - `PutAccounts_LogsNoPersonalData_WhenListIsAcceptedOrRefused`: logs contain the device ID, but no SID and no name.
  - `PutAccounts_LogsNoPersonalData_WhenUniqueIndexRefusesRow`: on a host of its own, a test `IRepository<DeviceAccount>` hides the stored accounts and passes `Add` through, as if a parallel report had just saved them. The request gives `500` through the global exception handler, one row exists, and logs and body contain no SID and no name.
- [ ] **Step 3: Run** both test projects, filtered to the new classes. Expected: FAIL.
- [ ] **Step 4: Implement.** The endpoint `PUT /devices/me/accounts` uses `DeviceAccessPolicies.DeviceToken`, `DeviceRateLimits.AccountsReport`, and `RequestSizeLimitAttribute(131072)`, and declares `204`, `400`, `401`, `404`, `413`, `429`. It answers `400` for a `null` item before building the command. The handler loads the `Device` row with `RequiredDeviceId`, takes the time from `TimeProvider`, calls `Remove` for every evicted account, and logs the device ID and the four counts.
- [ ] **Step 5: Build the host**, commit the regenerated OpenAPI document with the change, and add the Bruno request in the format of `report-client.yml`.
- [ ] **Step 6: Run** the tests of Step 3 and `OpenApiTests`. Expected: pass.

### Task 4: Parents read devices and accounts

**Files:**
- Create: `src/shared/contracts/GameOver.Shared.Contracts/Devices/DeviceAccountResponse.cs`
- Create in `GameOver.Devices.Application/`: `Devices/ListFamilyDevices/` (query, handler, specification `DevicesOfFamily`), `Accounts/GetDeviceAccounts/` (query, handler, specification `PresentAccountsOfDevice`), `Accounts/Models/DeviceAccountModel.cs`
- Create: `GameOver.Devices.Api/Accounts/AccountResponseMapper.cs`
- Modify: `DeviceAccessPolicies.cs` (`ParentAccount = ParentPolicies.ParentAccount`), `Devices/DeviceEndpoints.cs`, `Accounts/AccountEndpoints.cs`, OpenAPI document
- Create: `bruno/Devices/list-family-devices.yml`, `bruno/Devices/list-device-accounts.yml` (parent token as in `confirm-pairing.yml`)
- Test: `ListFamilyDevicesTests.cs`, `GetDeviceAccountsTests.cs` in the host integration tests; handler unit tests for the `404` branches

**Interfaces (produces):**

```csharp
public sealed record DeviceAccountResponse(Guid Id, string? DisplayName, bool IsAdmin, Guid? ChildId);
public sealed record DeviceAccountModel(Guid Id, string? DisplayName, bool IsAdmin, Guid? ChildId); // ToString: type name and ID

public sealed record ListFamilyDevicesQuery(Guid FamilyId) : IQuery<ListFamilyDevicesResult>;
public sealed record FamilyDevicesModel(IReadOnlyList<DeviceModel> Devices);
public union ListFamilyDevicesResult(FamilyDevicesModel, NotFoundError);

public sealed record GetDeviceAccountsQuery(Guid DeviceId) : IQuery<GetDeviceAccountsResult>;
public sealed record DeviceAccountsModel(IReadOnlyList<DeviceAccountModel> Accounts);
public union GetDeviceAccountsResult(DeviceAccountsModel, NotFoundError);
```

- [ ] **Step 1: Write the failing tests**
  - Unit: `Handle_ReturnsNotFound_WhenParentIsNotMember` (devices, no query sent) and `Handle_ReturnsNotFound_WhenDeviceIsNotVisible` (accounts).
  - `GetFamilyDevices_ReturnsDevicesOldestFirst_WhenParentIsMember`; `GetFamilyDevices_ReturnsEmptyList_WhenFamilyHasNoDevices`; `GetFamilyDevices_ReturnsOnlyNamedFamily_WhenParentHasTwoFamilies`; `GetFamilyDevices_ReturnsNotFound_WhenParentIsOfOtherFamily` (`CrossFamily`).
  - `GetDeviceAccounts_ReturnsPresentAccounts_WhenSomeAreRemoved`: sorted by name with a `null` name last, `childId` present, and the raw body contains neither the text `sid` nor any SID; `GetDeviceAccounts_ReturnsNotFound_WhenParentIsOfOtherFamily` (`CrossFamily`).
  - For both endpoints: a device token and a missing token give `401`; a parent token without a parent account (issued by `TestIssuer`, no `POST /parents`) gives `403`.
- [ ] **Step 2: Run** them. Expected: FAIL.
- [ ] **Step 3: Implement** `GET /families/{familyId:guid}/devices` (membership through `ICallerContext.IsMemberOf`, then filter by exactly that family, order by `CreatedAt`, then `Id`) and `GET /devices/{deviceId:guid}/accounts` (load the device first; order by `DisplayName`, then `Id`). Both use `DeviceAccessPolicies.ParentAccount` and declare `401`, `403`, `404`.
- [ ] **Step 4: Build the host**, include the OpenAPI document, add both Bruno requests, and run the tests plus `EndpointAuthorizationTests` and `OpenApiTests`. Expected: pass.

### Task 5: Parents map accounts

**Files:**
- Create: `src/server/modules/families/GameOver.Families.Contracts/Children/IChildProfiles.cs`; `GameOver.Families.Application/Children/ChildProfiles.cs` (internal)
- Modify: `FamiliesApplicationBootstrap.cs`, `GameOver.Devices.Application.csproj` (reference `GameOver.Families.Contracts`), `Accounts/AccountEndpoints.cs`, OpenAPI document
- Create: `src/shared/contracts/GameOver.Shared.Contracts/Devices/MapAccountRequest.cs`; `GameOver.Devices.Application/Accounts/MapAccount/` (command, handler); `bruno/Devices/map-account.yml`
- Test: `src/tests/unit/GameOver.Devices.UnitTests/Accounts/MapAccountHandlerTests.cs`; `MapAccountTests.cs` in the host integration tests

**Interfaces (produces):**

```csharp
public interface IChildProfiles { Task<bool> Exists(Guid familyId, Guid childId, CancellationToken cancellationToken); }

public sealed record MapAccountRequest([property: JsonRequired] Guid? ChildId);

public sealed record MapAccountCommand(Guid DeviceId, Guid AccountId, Guid? ChildId) : ICommand<MapAccountResult>;
public sealed record AccountMapped;
public union MapAccountResult(AccountMapped, NotFoundError);
```

- [ ] **Step 1: Write the failing unit tests**: `Handle_MapsAccount_WhenChildExistsInAccountFamily` (`Exists` receives the account's `FamilyId`); `Handle_ReplacesMapping_WhenAccountIsMappedToOtherChild`; `Handle_UnmapsAccount_WhenChildIdIsNull` (`Exists` not called); `Handle_KeepsMapping_WhenRequestIsRepeated`; `Handle_ReturnsNotFound_WhenAccountCannotBeMapped` for an unknown account, a removed account, an account of another device, and a child that does not exist (mapping unchanged).
- [ ] **Step 2: Write the failing integration tests**
  - `PutAccountMapping_MapsAndUnmaps_WhenChildIsOfSameFamily`: two accounts of one child, unmap one, the other stays mapped (read back through `GET`).
  - `PutAccountMapping_ReturnsNotFound_WhenChildIsOfOtherFamily`: once with a stranger's child, and once with a parent who is a member of both families.
  - `PutAccountMapping_ReturnsSameBody_WhenTargetIsForeignOrUnknown`: foreign device, foreign child, and unknown child give equal bodies except for `traceId`.
  - `PutAccountMapping_ReturnsBadRequest_WhenChildIdIsMissing`: `{}` gives `400` and the mapping stays.
  - `PutAccountMapping_ReturnsNotFound_WhenParentIsOfOtherFamily` (`CrossFamily`); a device token and a missing token give `401`; a parent token without a parent account gives `403`.
  - `PutAccountMapping_LogsOnlyIds_WhenAccountIsMapped`.
- [ ] **Step 3: Run** them. Expected: FAIL.
- [ ] **Step 4: Implement** `PUT /devices/{deviceId:guid}/accounts/{accountId:guid}` with `DeviceAccessPolicies.ParentAccount`, answering `204`. `ChildProfiles` loads the child with `IReadRepository<ChildProfile>.GetById` and checks the family with the existing `ChildProfile.BelongsTo`. The handler logs account, device, and child IDs.
- [ ] **Step 5: Build the host**, include the OpenAPI document, add the Bruno request, and run the tests plus the architecture tests, `EndpointAuthorizationTests`, and `OpenApiTests`. Expected: pass.

### Task 6: Unmap when a child is removed

**Files:**
- Create in `GameOver.Devices.Application/Accounts/UnmapRemovedChild/`: `UnmapRemovedChildHandler.cs`, `AccountsOfChild.cs` (specification by family and child, removed accounts included)
- Modify: `DevicesApplicationBootstrap.cs` (`AddIntegrationEventHandler<ChildProfileRemoved, UnmapRemovedChildHandler>()`)
- Test: `UnmapRemovedChildHandlerTests.cs` (unit), `ChildRemovalTests.cs` in the host integration tests under `Devices/`

- [ ] **Step 1: Write the failing tests**
  - Unit: `Handle_UnmapsAndSaves_WhenChildHasAccounts`; `Handle_DoesNotSave_WhenChildHasNoAccounts`.
  - Integration: `DeleteChild_UnmapsOnlyItsAccounts_WhenFamilyHasOtherMappings`: through `DELETE /families/{familyId}/children/{childId}`; accounts of the child on two devices, one of them removed, become unmapped; the account of another child stays mapped; logs contain no SID and no name.
- [ ] **Step 2: Run** them. Expected: FAIL.
- [ ] **Step 3: Implement** `internal sealed class UnmapRemovedChildHandler : IIntegrationEventHandler<ChildProfileRemoved>` with `IRepository<DeviceAccount>` and `[FromKeyedServices(DevicesModule.Key)] IUnitOfWork`. Log the child ID and the count.
- [ ] **Step 4: Run** them and the existing `ChildEndpointsTests`. Expected: pass.

### Task 7: Delete accounts removed 90 days ago

**Files:**
- Create: `src/server/modules/devices/GameOver.Devices.Infrastructure/Accounts/RemovedAccountsCleanupJob.cs`
- Modify: `DevicesInfrastructureBootstrap.cs`; `docs/architecture/decisions/0014-clean-architecture-modules.md` (Family isolation); `.agents/rules/backend.md` (family scope rule); `docs/operations/local-development.md` (cleanup jobs)
- Test: `RemovedAccountsCleanupJobTests.cs` in the host integration tests; `Jobs/CleanupCommandTests.cs` also expects `Running cleanup devices-accounts`

- [ ] **Step 1: Write the failing tests** with a fake clock, as in `ExpiredPairingsCleanupJobTests`: `Run_DeletesAccount_WhenRemovedExactly90DaysAgo` (accounts of two families in one run); `Run_KeepsAccount_WhenRemovedLessThan90DaysAgo` (90 days minus 1 second); `Run_KeepsAccount_WhenPresent`; `Run_DeletesEveryAccount_WhenBacklogExceedsOneBatch` (1001 rows); `Run_IsIdempotent_WhenRunTwice`.
- [ ] **Step 2: Run** them. Expected: FAIL.
- [ ] **Step 3: Implement** `ICleanupJob` with `Name` `devices-accounts` and the cutoff `now - DeviceAccount.RemovedRetention`. Each batch deletes with `ExecuteDelete` over `AcrossFamilies()`. The outer `Where` repeats the cutoff next to the ID list, so an account restored in the meantime stays. State in a comment why the family scope is skipped and why no advisory lock is needed.
- [ ] **Step 4: Update ADR-0014.** In Family isolation, replace the sentence "No job writes family-owned data yet, so there is no opt-out; the first job that needs one adds it with an ADR update." with: "The one exception is described in the update of 2026-12-22 below." After the list add: "Update of 2026-12-22 (owner decision, E04-F02-S01): a cleanup job (`ICleanupJob`) in module `Infrastructure` may delete family-owned rows of all families with `ExecuteDelete` over `FamilyScope.AcrossFamilies`. The condition may use only the age or state of the row itself, never input from a caller. Inserting or updating rows across families still has no opt-out. First user: the job `devices-accounts`, which deletes device accounts 90 days after they were removed from the PC." Add the same exception, in one sentence with a link, to the family scope rule in `backend.md`.
- [ ] **Step 5: Run** the tests, `CleanupCommandTests`, and the architecture tests. Expected: pass.

### Task 8: Documentation and final checks

- [ ] **Step 1: Architecture docs.** `security-and-privacy.md`: section 4, the residual risk about raw SQL, `ExecuteUpdate`, and `ExecuteDelete` names the cleanup job exception of ADR-0014; section 5, account reports are limited to six per minute per device; section 7, a bullet "Windows accounts (E04-F02-S01)" (table `devices.device_accounts`; SID, name, admin flag, mapping, and removal time of every real person with an account on the PC, adults included; never logged; SID never returned to parents; deleted 90 days after removal, or earlier when a device exceeds 200 stored accounts) and the 90 days in Retention. `overview.md` section 7: removal time and 90 days in the `DeviceAccount` row.
- [ ] **Step 2: E2E scenarios.** Create `docs/operations/test-scenarios/e2e/server/device-accounts.md` in the catalog format, status `Planned: E15-F02-S01`: `SRV-ACC-01` report, list, map, and unmap; `SRV-ACC-02` an account that disappears and returns keeps its mapping; `SRV-ACC-03` removing a child unmaps its account; `SRV-ACC-04` another family gets `404`.
- [ ] **Step 3: Test helpers.** Describe `StoredAccounts` and `AccountApi` in `.agents/rules/tests.md`.
- [ ] **Step 4: Backlog.**
  - E04-F02-S01: status `Done`; acceptance criteria adjusted (route with the account ID, two read endpoints, 90-day deletion, at most 200 stored accounts per device, lost events handled by E01-F01-S09); notes with the owner decisions of 2026-12-22 and the known limit until the outbox exists.
  - E04-F02-S02 notes: send nothing when the list could not be collected completely; one request at a time; cut names to 256 characters; repeat after `429` and `5xx`; send the full list periodically, not only on change, so a delayed older report cannot hide a new account for long; confirm the SID form of Microsoft Entra accounts on a real PC (`whoami /user`), because a different form makes the API refuse the whole list.
  - Notes on E04-F04: unpairing must also remove or expire the device's accounts, because their 90 days start only with a new report.
  - New `### E01-F01-S09 Transactional outbox for integration events` in `E01-platform.md`, milestone M1, `Todo`, depends on E04-F02-S01. Criteria: an event is stored in the transaction of the change that caused it; it is delivered right after commit and, after a failure, again by a scheduled job (ADR-0022) until handled (test with a failing handler and a simulated crash); handlers are idempotent and get the family scope without a request caller; delivered events are deleted; `ChildProfileRemoved` uses it first; a new ADR records the design, and ADR-0014 (Events) links to it.
  - E06-F06-S01: add E01-F01-S09 to `Depends on`; replace the lost event sentence with a reference to the outbox; note that usage must store the child it belongs to, because an account can be remapped, unmapped, or deleted before its usage expires.
  - E09-F06-S02 notes: the three parent endpoints; `childId: null` unmaps and the property is required; show a placeholder when `displayName` is `null`.
  - `docs/backlog/README.md`: E01-F01-S09 right after E04-F02-S01 in the M1 server order, and the story count in the M1 heading goes up by one.
- [ ] **Step 5: Final checks** from `src/`: `dotnet build server.slnf`, `dotnet test --solution server.slnf`, `dotnet csharpier check .`, and `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings, no failures, no findings. Search the changed files for em-dashes and for references to `docs/superpowers`. Expected: none outside that folder.

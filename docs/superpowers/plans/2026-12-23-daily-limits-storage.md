# Store and edit daily limits Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

Story: E05-F02-S01
Communication: branch `comm/e05-f02-s01` (local, not pushed), file `communication.md`, script `.agents/scripts/story-comm.sh`

**Goal:** Parents read and replace a child's shared and per-PC daily limits, with a kept version for every change and no lost updates.

**Architecture:** The Policies module gets its first aggregate, tables, and endpoints. It asks Families for the child's family and Devices for the linked PCs through their `Contracts`. Devices publishes an outbox event when a parent changes a mapping, and Policies resets the limit of a PC that is no longer linked.

**Tech Stack:** .NET 11, EF Core with Npgsql (`jsonb`, `xmin`), Mediator, Mapperly, NUnit, Shouldly, NSubstitute, Testcontainers. No new dependency.

**Spec:** `docs/superpowers/specs/2026-12-23-daily-limits-storage-design.md`

## Global Constraints

- E01-F01-S09 is merged and this branch was updated from `main` on 2026-12-25. Work in the worktree `E:\Repository\game-over-worktrees\E05-F02-S01`.
- Run every `dotnet` command from `src/`. Before writing C#, read `.agents/rules/csharp.md`, `csharp-style.md`, `backend.md`, `tests.md`.
- Limits are 0 to 1440 minutes per weekday; `null` means unlimited; a missing weekday is an error.
- `If-Match` is required on `PUT`: missing `428`, malformed or `*` `400`, no equal tag `412`.
- Entity tag: `"<version>.<hash>"`, hash = first 16 lowercase hexadecimal characters of SHA-256 over the sorted linked device IDs.
- Only the parent's action resets a limit. When in doubt the old limit stays.
- Logs hold IDs and the version, never limits.
- Architecture tests change only as Task 1 says.
- Migrations are additive.

## Review Focus

- Two parents save a child's first policy at the same moment: one gets `200`, the other `412`, not `500` (Task 6, `PutPolicy_ReturnsPreconditionFailed_WhenFirstSavesRace`).
- The parent unlinks a PC, links it again, and sets a limit before a failed event is repeated: the new limit stays (Task 7, `Handle_ChangesNothing_WhenDeviceIsStillLinked`).
- The parent saves the form without changing anything: `200`, same tag, no new version (Task 6, `Handle_DoesNotCommit_WhenNothingChanged`; limits read back equal from `jsonb`: Task 3, `Commit_StoresPolicyAndVersion_WhenPolicyIsNew`).
- A PC is linked while the editor is open: `412`, not a silent save without that PC (Task 6, `PutPolicy_ReturnsPreconditionFailed_WhenDeviceWasLinkedSinceRead`).
- A child has no PC at all: `GET` returns an empty `devices`, and `PUT` with an empty list saves the shared limit (Task 6, `PutPolicy_StoresSharedLimit_WhenChildHasNoDevice`).

---

### Task 1: Architecture rule for `GameOver.Shared.Policy`

**Files:**
- Modify: `src/tests/fitness/GameOver.ArchitectureTests/Graph/ReferenceRules.cs`, `PackageRules.cs`
- Test: `ReferenceRulesTests.cs`, `PackageRulesTests.cs` in the same folder
- Modify: `docs/architecture/decisions/0014-clean-architecture-modules.md`, `.agents/rules/backend.md`

- [ ] **Step 1: Write failing tests.**
  - `DisallowedReferences_ReturnsNone_WhenAllowedReferenceIsPlanted`: add cases `GameOver.Devices.Domain` and `GameOver.Devices.Application` to `GameOver.Shared.Policy`.
  - `DisallowedReferences_ReportsViolation_WhenReferenceIsPlanted`: add cases `GameOver.Devices.Contracts`, `GameOver.Devices.Infrastructure`, `GameOver.Devices.Api` to `GameOver.Shared.Policy`; `GameOver.Devices.Domain` and `GameOver.Devices.Application` to `GameOver.Shared.Theming`; `GameOver.Shared.Policy` to `GameOver.Shared.Contracts` and to `GameOver.Shared.Theming`.
  - `ForbiddenPackages_ReportsViolation_WhenPackageIsPlanted`: add `GameOver.Shared.Policy` with `Any.Package` and with `NodaTime.Serialization.SystemTextJson` (the allowlist matches whole names, not prefixes).
  - `ForbiddenPackages_ReportsViolation_WhenAspNetCoreFrameworkIsPlanted`: add `GameOver.Shared.Policy`. Add `Shared.Policy` to `_checkedKinds`, and to `_allowlistKinds` in `ReferenceRulesTests`.
- [ ] **Step 2: Run** `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: the new cases fail.
- [ ] **Step 3: Implement.** `ModuleLayerMayReference` accepts `SharedKind { Name: "Policy" }` for `Domain` and `Application`. `SharedKind { Name: "Policy" }` may reference no project. `ForbiddenPackages` gets a case for it with the allowlist `["NodaTime"]` and the reason "GameOver.Shared.Policy holds pure rules without external dependencies". `SharedReachingOutward_ReportsSharedProject_WhenOutsideProjectIsReachedThroughAnotherSharedProject` tests another rule and stays.
- [ ] **Step 4: Run** the project. Expected: PASS.
- [ ] **Step 5: Update ADR-0014**: the projects table (`Domain`, `Application`), the paragraph on `GameOver.Shared.*`, and Enforcement, as an update of 2026-12-23 (owner decision, E05-F02-S01). Reason: the engine is pure domain rules that the server and the PC share (ADR-0027, ADR-0028), and the allowlist predates it. Update the module structure line in `backend.md`.
- [ ] **Step 6: Commit** `feat: Allow module domain code to use the shared policy library`.

### Task 2: Policy aggregate

**Files:**
- Modify: `src/server/modules/policies/GameOver.Policies.Domain/GameOver.Policies.Domain.csproj` (reference `GameOver.Shared.Policy`)
- Create in `src/server/modules/policies/GameOver.Policies.Domain/Limits/`: `ChildPolicy.cs`, `DeviceLimits.cs`, `ChildPolicyVersion.cs`, `PolicyChangeReason.cs`, `PolicyChangeResult.cs`
- Test: `src/tests/unit/GameOver.Policies.UnitTests/Limits/ChildPolicyTests.cs`

**Interfaces:**
- Consumes: `GameOver.Shared.Policy.Limits.DailyLimits`
- Produces:

```csharp
public sealed record DeviceLimits(Guid DeviceId, DailyLimits Limits);

public enum PolicyChangeReason { ParentEdit, DeviceUnlinked }

public sealed record PolicyUnchanged;

public union PolicyChangeResult(ChildPolicyVersion, PolicyUnchanged);

public sealed class ChildPolicy : AggregateRoot, IFamilyOwned
{
    // FamilyId, ChildId, int Version, DailyLimits Shared, IReadOnlyList<DeviceLimits> Devices; private setters
    public static ChildPolicy Create(Guid familyId, Guid childId); // Version 0, everything unlimited
    public DailyLimits For(Guid deviceId);                         // Unlimited when the PC has no entry
    public PolicyChangeResult Replace(DailyLimits shared, IReadOnlyList<DeviceLimits> devices, Guid parentId, DateTimeOffset now);
    public PolicyChangeResult ResetDevice(Guid deviceId, DateTimeOffset now);
}

public sealed class ChildPolicyVersion : AggregateRoot, IFamilyOwned
{
    // FamilyId, ChildId, Version, Shared, Devices, DateTimeOffset ChangedAt, Guid? ChangedBy, PolicyChangeReason Reason
    // created only by ChildPolicy (internal factory)
}
```

- [ ] **Step 1: Write failing tests:**
  - `Replace_CreatesVersion_WhenLimitsDiffer`: version 1; the result holds the family, child, both limits, `now`, the parent ID, `ParentEdit`. A second different call gives version 2.
  - `Replace_ReturnsUnchanged_WhenLimitsAreEqual`: also with the PCs in another order.
  - `Replace_ReturnsUnchanged_WhenNewPolicyIsUnlimited`: version stays 0.
  - `Replace_DropsDevice_WhenAllDaysAreUnlimited`: not in `Devices`, `For` gives `DailyLimits.Unlimited`.
  - `Replace_DropsStoredDevice_WhenItIsNotInTheList`.
  - `ResetDevice_CreatesVersion_WhenDeviceHasLimit`: only that PC is gone, shared and other PCs stay, `ChangedBy` is `null`, reason `DeviceUnlinked`.
  - `ResetDevice_ReturnsUnchanged_WhenDeviceHasNoLimit`.
  - `ChildPolicyVersion` keeps its limits after a later `Replace` of the policy: `Replace_KeepsEarlierVersion_WhenPolicyChangesAgain`.
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Policies.UnitTests/GameOver.Policies.UnitTests.csproj`. Expected: build fails on the missing types.
- [ ] **Step 3: Implement.** `Devices` is stored sorted by `DeviceId` and assigned as a new list on each change. A repeated PC in `Replace` is a programmer error (`ArgumentException`): the handler checks the set first.
- [ ] **Step 4: Run** the project and the architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: Add the child policy aggregate`.

### Task 3: Storage

**Files:**
- Create in `src/server/modules/policies/GameOver.Policies.Infrastructure/Data/`: `ChildPolicyConfiguration.cs`, `ChildPolicyVersionConfiguration.cs`, `LimitsJson.cs`
- Create: `.../GameOver.Policies.Infrastructure/Limits/PolicyCommits.cs`, `.../GameOver.Policies.Application/Limits/IPolicyCommits.cs`
- Create in `.../GameOver.Policies.Application/Limits/`: `PolicyOfChild.cs`, `VersionsOfChild.cs` (specifications by family ID and child ID)
- Modify: `PoliciesDbContext.cs`, `PoliciesInfrastructureBootstrap.cs`
- Create: migration `AddChildPolicies`
- Test: create `src/tests/integration/GameOver.Host.IntegrationTests/Policies/StoredPolicies.cs`, `ChildPolicyPersistenceTests.cs`

**Interfaces:**
- Consumes: Task 2
- Produces:

```csharp
public interface IPolicyCommits
{
    Task<PolicyCommitResult> Commit(CancellationToken cancellationToken);
}
public sealed record PolicyCommitted;
public sealed record PolicyChangedError : IError;
public union PolicyCommitResult(PolicyCommitted, PolicyChangedError);

// tests
internal static class StoredPolicies
{
    public static Task<ChildPolicy?> Find(IServiceProvider services, Guid familyId, Guid childId);
    public static Task<IReadOnlyList<ChildPolicyVersion>> Versions(IServiceProvider services, Guid familyId, Guid childId); // ordered by version
}
```

- [ ] **Step 1: Write failing tests** (fresh IDs, one shared host):
  - `Commit_StoresPolicyAndVersion_WhenPolicyIsNew`: limits with a `null` day, a 0 day, and a 1440 day read back equal in both tables.
  - `Commit_ReturnsPolicyChanged_WhenPolicyWasChangedInBetween`: two scopes load version 1, both change and commit; the second gets `PolicyChangedError`, one version 2 is stored.
  - `Commit_ReturnsPolicyChanged_WhenChildAlreadyHasPolicy`: two scopes create the policy of one child.
  - `Commit_KeepsNoFailedChange_WhenConflictWasReported`: after the conflict the same scope loads the policy again, changes it, and commits.
  - `Migration_WritesWeekdayNames_WhenPolicyIsStored`: read `shared_limits` as text and compare the parsed JSON with literal property names `monday` to `sunday`; `device_limits` entries have `deviceId` and `limits`.
- [ ] **Step 2: Run** the host integration project with a filter on the class. Expected: build fails.
- [ ] **Step 3: Implement.**
  - Tables `child_policies` and `child_policy_versions` with the columns and unique indexes of the spec. The shadow row version is `builder.Property<uint>("RowVersion").IsRowVersion()`: the name `Version` is taken by the policy's own version. `Reason` is stored as text, `Id` with `ValueGeneratedNever()`, `DomainEvents` ignored.
  - `LimitsJson` converts `DailyLimits` and the device list to `jsonb` through private storage records with explicit JSON names, reads back through `DailyLimits.Create`, and supplies value comparers.
  - `PolicyCommits` follows `PairingCommits`: `DbUpdateConcurrencyException` or a unique violation of `ix_child_policies_child_id` or `ix_child_policy_versions_child_id_version` becomes `PolicyChangedError`; the change tracker is cleared after every failure.
  - Register `IRepository` and `IReadRepository` for both aggregates and `IPolicyCommits`.
- [ ] **Step 4: Generate the migration:** `dotnet ef migrations add AddChildPolicies --project server/modules/policies/GameOver.Policies.Infrastructure --startup-project server/host/GameOver.Host --context PoliciesDbContext --output-dir Data/Migrations`. Review: two new tables, `xmin` of type `xid`, no `ValueGeneratedOnAdd`.
- [ ] **Step 5: Run** the filtered tests and `Migrations/DatabaseNamingTests`. Expected: PASS.
- [ ] **Step 6: Commit** `feat: Store child policies and their versions`.

### Task 4: Devices tells about linked PCs

**Files:**
- Create: `src/server/modules/devices/GameOver.Devices.Contracts/Accounts/IChildDevices.cs`, `ChildAccountUnmapped.cs`
- Create: `.../GameOver.Devices.Application/Accounts/ChildDevices.cs`; move `UnmapRemovedChild/DeviceIdsOfChildAccounts.cs` to `Accounts/` (now used by two slices)
- Create: `.../GameOver.Devices.Domain/Accounts/AccountUnmappedDomainEvent.cs`; modify `DeviceAccount.cs`
- Modify: `DevicesApplicationBootstrap.cs`, `DevicesDbContext.cs`; create migration `AddOutbox`
- Test: `src/tests/unit/GameOver.Devices.UnitTests/Accounts/DeviceAccountTests.cs` (new), `src/tests/integration/GameOver.Host.IntegrationTests/Devices/ChildDevicesTests.cs` (new), `MapAccountTests.cs`
- Modify: `src/tests/integration/GameOver.Host.IntegrationTests/Families/StoredOutbox.cs` (`Count` takes the schema) and its callers `Families/OutboxRetryTests.cs`, `Devices/ChildRemovalTests.cs`

**Interfaces:**
- Consumes: `AddIntegrationEvent`, `AddOutbox()` from E01-F01-S09
- Produces:

```csharp
public interface IChildDevices
{
    /// <summary>
    /// IDs of the PCs with an account mapped to the child, ordered. Includes accounts currently removed from the PC.
    /// </summary>
    Task<IReadOnlyList<Guid>> List(Guid familyId, Guid childId, CancellationToken cancellationToken);
}
public sealed record ChildAccountUnmapped(Guid FamilyId, Guid DeviceId, Guid ChildId) : IIntegrationEvent;
```

- [ ] **Step 1: Write failing unit tests:** `Unmap_RaisesEvent_WhenAccountIsMapped` and `MapTo_RaisesEventForPreviousChild_WhenChildChanges` (family, device, previous child); `MapTo_RaisesNoEvent_WhenChildIsSame`, `MapTo_RaisesNoEvent_WhenAccountWasUnmapped`, `Unmap_RaisesNoEvent_WhenAccountIsUnmapped`, `MarkRemoved_RaisesNoEvent_WhenAccountIsMapped`; `AddDevicesApplication_DeclaresChildAccountUnmapped_WhenRegistered` (literal name `devices.child-account-unmapped`, same IDs).
- [ ] **Step 2: Write failing integration tests:** `List_ReturnsDistinctDevices_WhenChildHasAccounts` (two accounts on one PC, a removed account on another, a sibling's PC, the same child ID in another family); `PutAccountMapping_LeavesNoOutboxRow_WhenAccountIsUnmapped` in `MapAccountTests` (count `devices.outbox_messages` by family: `StoredOutbox` of E01-F01-S09 names the `families` schema in its SQL, so give its `Count` a schema parameter instead of copying it).
- [ ] **Step 3: Run** both projects. Expected: build fails on the missing types.
- [ ] **Step 4: Implement.** `ChildDevices` is `internal`, reads `DeviceIdsOfChildAccounts` through `IReadRepository<DeviceAccount>`, then applies `Distinct` and `Order`, and is registered as `IChildDevices`. Generate `AddOutbox` for `DevicesDbContext` with the command of Task 3 (project, context, and name changed); review: only `devices.outbox_messages`.
- [ ] **Step 5: Run** the Devices unit project and the `Devices` folder of the host tests. Expected: PASS, `ChildRemovalTests` included.
- [ ] **Step 6: Commit** `feat: Publish account unmapping and expose linked devices`.

### Task 5: `GET /api/v1/children/{childId}/policy`

**Files:**
- Modify: `src/server/modules/families/GameOver.Families.Contracts/Children/IChildProfiles.cs`, `.../GameOver.Families.Application/Children/ChildProfiles.cs`
- Create in `src/shared/contracts/GameOver.Shared.Contracts/Policies/`: `WeekdayLimits.cs`, `LimitFields.cs`, `ChildPolicyResponse.cs`
- Modify: `GameOver.Policies.Application.csproj` (references `Families.Contracts`, `Devices.Contracts`, `Identity.Contracts`; packages as in `GameOver.Devices.Application.csproj`; `InternalsVisibleTo` for the unit tests), `GameOver.Policies.Api.csproj` (`InternalsVisibleTo`), `GameOver.Policies.UnitTests.csproj` (reference `Api`, add the two testing packages as in the Devices unit tests)
- Create in `GameOver.Policies.Application/`: `PolicyAccessPolicies.cs` (`ParentAccount`), `Limits/PolicyTag.cs`, `Limits/Models/ChildPolicyModel.cs`, `Limits/GetPolicy/GetPolicyQuery.cs`, `GetPolicyHandler.cs`
- Create in `GameOver.Policies.Api/Limits/`: `PolicyEndpoints.cs`, `PolicyResponseMapper.cs`; modify `PoliciesModuleBootstrap.cs` (`AddValidation()`, mapping under `ApiRoutes.V1`)
- Create: `bruno/Policies/folder.yml`, `get-policy.yml` (stores the `ETag` in a variable)
- Test: `src/tests/unit/GameOver.Policies.UnitTests/Limits/PolicyTagTests.cs`, `GetPolicyHandlerTests.cs`, `src/tests/unit/GameOver.Families.UnitTests/Children/ChildProfilesTests.cs`, `src/tests/integration/GameOver.Host.IntegrationTests/Policies/PolicyApi.cs`, `GetPolicyTests.cs`

**Interfaces:**
- Consumes: Tasks 2 to 4
- Produces:

```csharp
// IChildProfiles; null also for a child outside the caller's family scope
Task<Guid?> FindFamily(Guid childId, CancellationToken cancellationToken);

// Shared.Contracts; every weekday is [JsonRequired] and [Range(LimitFields.MinMinutes, LimitFields.MaxMinutes)] (0, 1440)
public sealed record WeekdayLimits(int? Monday, int? Tuesday, int? Wednesday, int? Thursday, int? Friday, int? Saturday, int? Sunday);
public sealed record ChildPolicyResponse(WeekdayLimits Shared, IReadOnlyList<DeviceLimitsResponse> Devices);
public sealed record DeviceLimitsResponse(Guid DeviceId, WeekdayLimits Limits);

// Application
internal static class PolicyTag { public static string For(int version, IEnumerable<Guid> deviceIds); } // without quotes
public sealed record ChildPolicyModel(string Tag, DailyLimits Shared, IReadOnlyList<DeviceLimits> Devices);
public sealed record GetPolicyQuery(Guid ChildId) : IQuery<GetPolicyResult>;
public union GetPolicyResult(ChildPolicyModel, NotFoundError);

// tests
internal static class PolicyApi
{
    public static string Path(Guid childId);
    public static HttpRequestMessage Get(Guid childId);
    public static HttpRequestMessage Put(Guid childId, string? ifMatch, JsonObject body);
    public static JsonObject Weekdays(int? everyDay);
    public static JsonObject Body(int? shared, params (Guid DeviceId, int? EveryDay)[] devices);
}
```

- [ ] **Step 1: Write failing unit tests:** `For_ReturnsVersionAndHash_WhenDevicesAreGiven` (regex `^5\.[0-9a-f]{16}$` for version 5, and one literal expected value for a fixed ID computed outside the code); `For_ReturnsSameTag_WhenOrderDiffers`; `For_ReturnsOtherTag_WhenVersionOrDevicesDiffer`; `FindFamily_ReturnsFamily_WhenChildExists`, `FindFamily_ReturnsNull_WhenChildIsUnknown`. `GetPolicyHandler`: `Handle_ReturnsNotFound_WhenChildIsUnknown` (no other call), `Handle_ReturnsNoDevices_WhenChildHasNoDevice`, `Handle_HidesStoredLimit_WhenDeviceIsNotLinked`, `Handle_ReadsPolicyBeforeDevices_WhenCalled`.
- [ ] **Step 2: Write failing integration tests:** `GetPolicy_ReturnsUnlimited_WhenNothingIsStored` (one linked PC listed with seven `null` days, `ETag` is strong, no row stored); `GetPolicy_ReturnsNotFound_WhenParentIsOfOtherFamily` (`CrossFamily`) and `..._WhenChildIsUnknown`; `GetPolicy_ReturnsUnauthorized_WhenCallerIsDevice` and `..._WhenNoToken`; `GetPolicy_ReturnsForbidden_WhenParentHasNoAccount`; `GetPolicy_ReturnsPolicy_WhenCallerIsAdmin` (`CreateMemberParent`).
- [ ] **Step 3: Run** the three projects. Expected: build fails.
- [ ] **Step 4: Implement.** The hash input is the sorted IDs in format `D`, joined with a line feed, in UTF-8. The handler loads the policy first (or `ChildPolicy.Create` without adding it), then the linked PCs; `Devices` of the model holds exactly the linked PCs in the order of `IChildDevices`, with `policy.For(id)`. The endpoint sets `ETag` with quotes and declares `401`, `403`, `404`. Mapping between `DailyLimits` and `WeekdayLimits` is written by hand in `PolicyResponseMapper`, because Mapperly cannot read `DailyLimits.For`.
- [ ] **Step 5: Run** the three projects and `Authorization/EndpointAuthorizationTests`. Expected: PASS. Commit the regenerated OpenAPI document with the change.
- [ ] **Step 6: Commit** `feat: Add endpoint to read a child's policy`.

### Task 6: `PUT /api/v1/children/{childId}/policy`

**Files:**
- Create: `src/shared/contracts/GameOver.Shared.Contracts/Policies/ChildPolicyRequest.cs`
- Create: `GameOver.Policies.Application/Limits/SavePolicy/SavePolicyCommand.cs`, `SavePolicyHandler.cs`
- Create: `GameOver.Policies.Api/Limits/IfMatchHeader.cs`; modify `PolicyEndpoints.cs`
- Create: `bruno/Policies/save-policy.yml` (sends the stored `ETag` as `If-Match`)
- Test: `src/tests/unit/GameOver.Policies.UnitTests/Limits/SavePolicyHandlerTests.cs`, `IfMatchHeaderTests.cs`, `PolicyRequestParityTests.cs`; `src/tests/integration/GameOver.Host.IntegrationTests/Policies/PutPolicyTests.cs`, `PutPolicyRaceTests.cs`

**Interfaces:**
- Consumes: Tasks 2 to 5
- Produces:

```csharp
public sealed record ChildPolicyRequest(WeekdayLimits Shared, IReadOnlyList<DeviceLimitsRequest> Devices); // all [JsonRequired] and [Required]
public sealed record DeviceLimitsRequest(Guid DeviceId, WeekdayLimits Limits);

public sealed record SavePolicyCommand(Guid ChildId, IReadOnlyList<string> ExpectedTags, DailyLimits Shared, IReadOnlyList<DeviceLimits> Devices)
    : ICommand<SavePolicyResult>;
public union SavePolicyResult(ChildPolicyModel, ValidationError, NotFoundError, PolicyChangedError);

// Api; Tags holds the strong tags without quotes, weak ones are left out
internal sealed record ExpectedTags(IReadOnlyList<string> Tags);
internal sealed record MissingIfMatchError : IError;
internal sealed record InvalidIfMatchError : IError;
internal union IfMatchResult(ExpectedTags, MissingIfMatchError, InvalidIfMatchError);
internal static class IfMatchHeader { public static IfMatchResult Parse(string? value); }
```

- [ ] **Step 1: Write failing unit tests:**
  - `Parse_*`: one strong tag; two tags; a weak tag gives `ExpectedTags` with an empty list; `null` gives `MissingIfMatchError`; an empty value, `*`, `5`, and `"5` give `InvalidIfMatchError`.
  - Handler: `Handle_ReturnsNotFound_WhenChildIsUnknown`; `Handle_ReturnsPolicyChanged_WhenNoTagIsCurrent`, also when the set of PCs is wrong too; `Handle_SavesPolicy_WhenOneOfSeveralTagsIsCurrent`; `Handle_ReturnsValidationError_WhenDevicesDiffer` (missing, extra, repeated PC) without a commit; `Handle_DoesNotCommit_WhenNothingChanged` (the result holds the unchanged tag); `Handle_ReturnsPolicyChanged_WhenCommitConflicts`; `Handle_ReadsPolicyBeforeDevices_WhenCalled` (`Received.InOrder`); `Handle_StoresParentAndTime_WhenPolicyChanges`.
  - Parity: `LimitFields.MaxMinutes` equals `DailyLimits.MaxMinutes`.
- [ ] **Step 2: Write failing integration tests:**
  - `PutPolicy_StoresNewVersion_WhenTagIsCurrent`: `GET`, `PUT`, `GET`; the body reads back equal, the `ETag` of `PUT` equals that of the second `GET` and differs from the first. A second `PUT` stores version 2; both version rows hold the parent ID, `ParentEdit`, and their own limits.
  - `PutPolicy_StoresSharedLimit_WhenChildHasNoDevice`.
  - `PutPolicy_ReturnsPreconditionFailed_WhenDeviceWasLinkedSinceRead`; nothing is stored. It is the one `412` through HTTP and also proves the link made through the Devices API reaches the tag; a changed version is covered by the handler and tag tests.
  - `PutPolicy_ReturnsPreconditionRequired_WhenIfMatchIsMissing`; `PutPolicy_ReturnsBadRequest_WhenIfMatchIsStar`.
  - `PutPolicy_ReturnsBadRequest_WhenLimitIsOutOfRange` (a device limit of 1441, so nested validation is proven); `..._WhenWeekdayIsMissing`; `..._WhenDeviceEntryIsNull`; `..._WhenDeviceIsOfOtherFamily` (same body as for an unknown ID).
  - `PutPolicy_ReturnsNotFound_WhenParentIsOfOtherFamily` (`CrossFamily`, with a valid body and header); `PutPolicy_StoresChildsFamily_WhenParentHasTwoFamilies`; `401` for a device and without a token, `403` without a parent account; `PutPolicy_ReturnsOk_WhenCallerIsAdmin`.
  - `PutPolicy_LogsOnlyIdsAndVersion_WhenPolicyIsSaved`: use the unusual limit 1237 and assert that no log text contains it, and that the child ID is logged.
  - `PutPolicyRaceTests`, a host whose `IChildDevices` holds two callers until both have arrived, so both passed the load of the policy: `PutPolicy_ReturnsPreconditionFailed_WhenSavesRace` and `..._WhenFirstSavesRace`: one `200`, one `412`, exactly one new version.
- [ ] **Step 3: Run** both projects. Expected: build fails.
- [ ] **Step 4: Implement.**
  - The handler follows "Saving a change" of the spec, adds a new policy to the repository only when it changed, adds the version, commits through `IPolicyCommits`, and logs child ID, family ID, and version. The parent is `ICallerContext.RequiredParentId`.
  - `IfMatchHeader` uses `Microsoft.Net.Http.Headers.EntityTagHeaderValue.TryParseStrictList`, which takes a list of header values; the endpoint takes `[FromHeader(Name = "If-Match")] string?`, so it is in the OpenAPI document. `412` and `428` are `TypedResults.Problem`. A `null` device entry is refused as `AccountEndpoints.Report` does.
  - The endpoint checks the header before it sends the command.
- [ ] **Step 5: Run** both projects. Expected: PASS. Check that the OpenAPI document lists `If-Match`, `400`, `404`, `412`, and `428`.
- [ ] **Step 6: Commit** `feat: Add endpoint to save a child's policy`.

### Task 7: React to unlinking and child removal

**Files:**
- Create: `GameOver.Policies.Application/Limits/ResetUnlinkedDevice/ResetUnlinkedDeviceHandler.cs`, `GameOver.Policies.Application/Limits/RemovePolicy/RemovePolicyHandler.cs`, `GameOver.Policies.Application/Limits/CommitAttempts.cs`
- Modify: `PoliciesApplicationBootstrap.cs`
- Test: `src/tests/unit/GameOver.Policies.UnitTests/Limits/ResetUnlinkedDeviceHandlerTests.cs`, `RemovePolicyHandlerTests.cs`; `src/tests/integration/GameOver.Host.IntegrationTests/Policies/UnlinkedDeviceTests.cs`, `RemovedChildPolicyTests.cs`

**Interfaces:**
- Consumes: `ChildAccountUnmapped`, `ChildProfileRemoved`, `IChildDevices`, `IPolicyCommits`, `AddIntegrationEventHandler`
- Produces: `internal static class CommitAttempts { public const int Max = 3; public static Task Run(Func<CancellationToken, Task<PolicyCommitResult>> attempt, CancellationToken cancellationToken); }`. It repeats the attempt after `PolicyChangedError` and throws `InvalidOperationException` after the third.

- [ ] **Step 1: Write failing unit tests:**
  - `Handle_ResetsLimit_WhenDeviceIsNoLongerLinked`: version with `DeviceUnlinked`, committed once.
  - `Handle_ChangesNothing_WhenDeviceIsStillLinked`, `..._WhenChildHasNoPolicy`, `..._WhenDeviceHasNoLimit` (no call of `IChildDevices` in the last two).
  - `Handle_ReadsPolicyBeforeDevices_WhenCalled`; `Handle_ReadsAgain_WhenCommitConflicts` (linked on the second attempt: nothing is changed); `Handle_Throws_WhenThreeCommitsConflict`.
  - `RemovePolicyHandler`: removes policy and versions; does not commit without a policy and versions; repeats after a conflict.
- [ ] **Step 2: Write failing integration tests** through the API:
  - `PutAccountMapping_ResetsDeviceLimit_WhenAccountIsUnmappedAndMappedAgain`: the PC is unlimited, the shared limit stays, the last version is `DeviceUnlinked` without a parent.
  - `PutAccounts_KeepsLimit_WhenMappedAccountDisappearsFromReport`: `GET` still lists the PC with its limit.
  - `DeleteChild_RemovesPolicyAndVersions_WhenChildHasPolicy`: the sibling's rows stay.
- [ ] **Step 3: Run** both projects. Expected: build fails.
- [ ] **Step 4: Implement** the handlers with `familyId` from the event in every query and call. Log IDs and the version. Register both with `AddIntegrationEventHandler`.
- [ ] **Step 5: Run** `dotnet test --solution server.slnf`. Expected: PASS.
- [ ] **Step 6: Commit** `feat: Reset limits of unlinked devices and remove policies of removed children`.

### Task 8: E2E scenarios

**Files:**
- Create: `docs/operations/test-scenarios/e2e/server/policies.md`
- Modify in `src/tests/e2e/GameOver.Server.E2ETests/`: `Api/ApiRequest.cs`, `Api/ApiReply.cs`, `Api/ApiClient.cs`, `Api/ApiPaths.cs`
- Create in the same project: `Api/Models/ChildPolicyResponse.cs` (only the fields the tests read), `Scenarios/PolicyTests.cs` (a `TwoFamiliesApiTest`)

- [ ] **Step 1: Write the scenarios** in the format of the catalog README, with the `Status` line `Automated: <test names>`: `SRV-POL-01` read and save, `SRV-POL-02` stale editor gets `412`, `SRV-POL-03` unlinking resets the limit, `SRV-POL-04` another family finds nothing.
- [ ] **Step 2: Extend the client.** `ApiRequest` gets `string? IfMatch`, sent as the `If-Match` header; `ApiReply` gets `string? ETag`. Both are init-only properties, so existing callers and `Checks/` stay as they are. `ApiPaths` gets the policy path.
- [ ] **Step 3: Write the tests,** each name starting with its scenario ID, as in `DeviceAccountTests`. The steps that report and map accounts are private there: move the ones both classes need to a shared place instead of copying them. For `SRV-POL-03` wait for the reset with `Polling.Until`.
- [ ] **Step 4: Run** the suite as described in `docs/operations/local-development.md` (Run the server e2e tests), against an API image built from this branch. It needs the dev stack for itself. When it cannot run, say so in the report; never call it passed.
- [ ] **Step 5: Commit** `test: Automate the child policy scenarios`.

### Task 9: Documentation and definition of done

**Files:**
- Modify: `docs/architecture/decisions/0027-device-and-shared-daily-limits.md`, `docs/architecture/overview.md`, `docs/architecture/security-and-privacy.md`, `.agents/rules/backend.md`, `.agents/rules/tests.md`, `docs/backlog/README.md`, `docs/backlog/epics/E05-policies.md`, `E09-web-panel.md`, `E13-privacy.md`

- [ ] **Step 1: Update the documents** as the spec lists under Documentation. ADR-0027: a limit ends when a parent unlinks the PC, and a PC linked again starts unlimited. `overview.md`: section 7, and in section 8.2 step 1 the policy version records who changed what and when, while the general audit log comes with E03-F06. `security-and-privacy.md`: both tables, the parent ID (owner decision of 2026-12-23), deletion with the child, 1 year for old versions (E13-F04). `backend.md`: a resource that several people edit as a whole returns a strong `ETag` and requires `If-Match` on `PUT` (`428`, `412`, `*` refused). `tests.md`: `StoredPolicies`, `PolicyApi`, the schema parameter of `StoredOutbox.Count`, and the new E2E client members and shared steps. Do not mention or link `docs/superpowers/`.
- [ ] **Step 2: Update the backlog:** story status `Done`, notes with the decisions and known limits, dependency on E01-F01-S09, and that story before this one in the server order of `docs/backlog/README.md`; the notes for E09-F03-S01 and E13-F04 from the spec.
- [ ] **Step 3: Run the definition of done** from `src/`: `dotnet csharpier check .`, `dotnet build GameOver.slnx`, `dotnet test --solution server.slnf`, `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings, no failures, no findings, and a committed, unchanged OpenAPI document.
- [ ] **Step 4: Commit** `docs: Record daily limit storage`.

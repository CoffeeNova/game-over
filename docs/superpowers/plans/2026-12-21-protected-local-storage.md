# Protected local storage Implementation Plan

Story: E06-F05-S01
Communication: branch `comm/e06-f05-s01`, file `communication.md`, script `.agents/scripts/story-comm.sh`

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Protect `%ProgramData%\GameOver\` before the service touches it, add a migrated local SQLite database, and store the device credential encrypted with DPAPI under LocalSystem.

**Architecture:** A pure decision (`DataRootPolicy`) in `GameOver.Windows.Application` picks create, recreate, or sanitize; `.Infrastructure` applies it through file handles (P/Invoke) and is called by the service before the host is built and by `dev-install.cs` through `#:project`. RedirectionGuard runs first in both processes. EF Core SQLite (`LocalDbContext`, one context per operation) migrates in the first hosted service after clearing a stale migration lock, guarded by a single-instance lock file. The credential flows through Application ports to a DPAPI adapter and a SQLite table.

**Tech Stack:** .NET 11, C# 15, EF Core 11 SQLite, `EFCore.NamingConventions`, `System.Security.Cryptography.ProtectedData`, `LibraryImport` P/Invoke, NUnit, Shouldly, NSubstitute, `Microsoft.Extensions.Diagnostics.Testing`.

**Spec:** `docs/superpowers/specs/2026-12-21-protected-local-storage-design.md` (read it first; decisions D1 to D7 and the acceptance table are referenced by number below).

## Global Constraints

- All `dotnet` commands run from `src/` of the worktree.
- `GameOver.Windows.Application` and `.Domain` target `net11.0` and call no Windows API.
- Protected ACL: owner `S-1-5-32-544`; exactly two allow entries, `FileSystemRights.FullControl`, `InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit`, `PropagationFlags.None`, for `S-1-5-18` and `S-1-5-32-544`; DACL protected (no inheritance from `%ProgramData%`).
- Trusted owners: `S-1-5-18`, `S-1-5-32-544`. Anything else is foreign.
- Inside the data root, facts and changes go through handles opened with `FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_BACKUP_SEMANTICS` and without `FILE_SHARE_DELETE`; never follow a link; set the root's protected ACL last.
- Privileges (`SeTakeOwnershipPrivilege`, `SeRestorePrivilege`) are enabled only around an operation and restored to their previous state.
- Database file `Path.Combine(dataRoot, "gameover.db")`; lock file `Path.Combine(dataRoot, "service.lock")`; table `device_credentials`; snake case via `UseSnakeCaseNamingConvention()`; migration step timeout 5 minutes.
- DPAPI: `ProtectedData.Protect(secret, optionalEntropy: null, DataProtectionScope.CurrentUser)`; never `LocalMachine`.
- Exact log texts: `Device credential cannot be decrypted; the device is treated as not paired.`; data root templates in Task 4. No blob, key, exception message, entry names, counts, paths beyond the data root, or SIDs in any log.
- Elevated tests: `[Category("Elevated")]`; Inconclusive without elevation locally; fail when `GITHUB_ACTIONS` is `true` and the process is not elevated.
- New packages must pass `build/license-allowlist.json` (CI `Licenses` job); record verified licenses in ADR-0011.
- Follow `.agents/rules/csharp.md`, `csharp-style.md`, `windows-client.md`, `tests.md`, `deploy.md`. No commits are part of this plan; the owner's commit policy applies.

## Review Focus

1. A child process holds a handle without `FILE_SHARE_DELETE` on a file in a foreign root during start: rename aside succeeds or sanitize takes over, the aside folder stays and is retried, the service starts (Task 2, `Protect_WarnsAndKeepsAside_WhenAsideFolderCannotBeDeleted`).
2. A legacy trusted root inherits `BUILTIN\Users` write rights and holds a child-planted junction: sanitize must remove it before the root ACL propagates (Task 2, `Protect_RemovesJunctionWithoutTouchingTarget_WhenTrustedRootContainsJunction`).
3. Host tests start the host against a temp data root: the root and the lock must not break them (Task 5 updates `ServiceHostFolders`).
4. A power cut left `__EFMigrationsLock` behind (Task 5, `StartAsync_Completes_WhenStaleMigrationLockExists`).
5. The DPAPI adapter receives a truncated, random, or empty blob: `CredentialUnreadableError`, never an exception (Task 7).

---

### Task 1: Data root decision (Application)

**Files:**
- Create in `src/windows/GameOver.Windows.Application/Storage/`: `DataRootFacts.cs`, `DataRootAction.cs`, `DataRootOutcome.cs`, `DataRootPolicy.cs`, `IDataRootProtection.cs`
- Test: `src/tests/unit/GameOver.Windows.UnitTests/Storage/DataRootPolicyTests.cs`

**Interfaces (namespace `GameOver.Windows.Application.Storage`, all `public`):**
- `sealed record DataRootFacts(bool Exists, bool IsDirectory, bool IsReparsePoint, bool OwnerIsTrusted)`
- `enum RecreateReason { ReparsePoint, NotDirectory, ForeignOwner }`
- `closed record DataRootAction`; cases `sealed record CreateDataRoot`, `sealed record RecreateDataRoot(RecreateReason Reason)`, `sealed record SanitizeDataRoot`
- `closed record DataRootOutcome`; cases `DataRootCreated`, `DataRootRecreated(RecreateReason Reason)`, `DataRootRepaired`, `DataRootForeignEntriesRemoved`, `DataRootUnchanged`
- `static class DataRootPolicy { public static DataRootAction Decide(DataRootFacts facts) }`
- `interface IDataRootProtection { DataRootProtectionResult Protect(string dataRoot); void Remove(string dataRoot); }` with `sealed record DataRootProtectionResult(DataRootOutcome Outcome, bool AsideCleanupFailed)`

- [ ] **Step 1: Write the failing tests** (acceptance 6), one per row:
  - `Decide_ReturnsCreate_WhenRootIsMissing`: `(false, false, false, false)` → `CreateDataRoot`
  - `Decide_ReturnsRecreateForReparsePoint_WhenRootIsReparsePoint`: `(true, true, true, true)` → `RecreateDataRoot(ReparsePoint)`
  - `Decide_ReturnsRecreateForNotDirectory_WhenRootIsFile`: `(true, false, false, true)` → `RecreateDataRoot(NotDirectory)`
  - `Decide_ReturnsRecreateForForeignOwner_WhenOwnerIsNotTrusted`: `(true, true, false, false)` → `RecreateDataRoot(ForeignOwner)`
  - `Decide_ReturnsSanitize_WhenOwnerIsTrusted`: `(true, true, false, true)` → `SanitizeDataRoot`
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Windows.UnitTests/GameOver.Windows.UnitTests.csproj`. Expected: compile failure.
- [ ] **Step 3: Implement.** Order of checks: `Exists`, `IsReparsePoint`, `IsDirectory`, `OwnerIsTrusted`.
- [ ] **Step 4: Run.** Expected: PASS.

### Task 2: Handle-based data root protection (Infrastructure) and elevated test support

**Files:**
- Create in `src/windows/GameOver.Windows.Infrastructure/`:
  - `Storage/Native/FileHandles.cs` (`LibraryImport`: `CreateFileW`, `GetFileInformationByHandleEx` for `FileBasicInfo`, `FileAttributeTagInfo`, `FileStandardInfo` (link count) and directory enumeration (`FileIdBothDirectoryInfo` or `FileFullDirectoryInfo`), `SetFileInformationByHandle` with `FileDispositionInfoEx` (`FILE_DISPOSITION_FLAG_DELETE | FILE_DISPOSITION_FLAG_POSIX_SEMANTICS | FILE_DISPOSITION_FLAG_IGNORE_READONLY_ATTRIBUTE`) and `FileRenameInfo`; `GetSecurityInfo`, `SetSecurityInfo` from `advapi32.dll`). Every return value checked; failures throw `Win32Exception`. Take constants and struct layouts from the Windows SDK headers or Microsoft Learn, never guessed.
  - `Storage/EntryHandle.cs` (owns a `SafeFileHandle`; reads facts, owner, link count; sets owner and DACL; deletes; renames; enumerates children relative to the handle by name joined to the pinned parent path)
  - `Storage/ProtectedAcl.cs` (protected root security, inherited-only DACL for kept entries, trusted SID set)
  - `Storage/DataRootSanitizer.cs` (depth-first walk with pinned ancestors, rules from spec D1 Sanitize)
  - `Storage/LinkSafeDeletion.cs` (take ownership, grant Administrators, POSIX delete through the handle; links deleted, never followed)
  - `Storage/DataRootProtection.cs` (internal, implements `IDataRootProtection`)
  - `Security/TokenPrivileges.cs` (`LibraryImport` of `OpenProcessToken`, `LookupPrivilegeValueW`, `AdjustTokenPrivileges`; `ERROR_NOT_ALL_ASSIGNED` is a failure)
  - `Bootstrap/DataRootProtections.cs`
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Storage/DataRootProtectionTests.cs`, `Support/Elevation.cs`, `Support/Junctions.cs`, `Support/TempFolder.cs`

**Interfaces:**
- Consumes: Task 1 types.
- Produces:
  - `public static class DataRootProtections { public static IDataRootProtection Create(); }` in `GameOver.Windows.Infrastructure.Bootstrap` (comment: used before DI exists, by service startup and by `dev-install.cs`).
  - `internal static class TokenPrivileges { public static IDisposable Enable(string privilegeName); }` returns a scope that restores the previous state on dispose; constants `TakeOwnership = "SeTakeOwnershipPrivilege"`, `Restore = "SeRestorePrivilege"`.
  - Test support (`GameOver.Windows.IntegrationTests.Support`): `Elevation.Require()`; `Junctions.CreateAsAdministrator(string link, string target)` (`cmd.exe /c mklink /J`), `Junctions.CreateAsBasicUser(string link, string target)` (`runas /trustlevel:0x20000 "cmd /c mklink /J ..."`, waits for the link to exist; hypothesis per spec D7: if it cannot create the junction, stop and report); `TempFolder : IDisposable` (unique folder under `Path.GetTempPath()`; `Dispose` uses `LinkSafeDeletion` so protected and denied folders are removable).

`Protect(dataRoot)` flow (spec D1): open root handle (missing → create path); facts from the handle; `DataRootPolicy.Decide`; act:
- create: `FileSystemAclExtensions.Create` with the protected security, reopen by handle, verify facts; up to 3 attempts, then `InvalidOperationException("Data root could not be secured.")`.
- recreate: `FileRenameInfo` on the root handle to `GameOver.removed-<random 16 hex>` in the same parent; create; `Remove` the aside path inside a `try` that turns any exception into `AsideCleanupFailed = true` (the only broad catch, with a comment: cleanup is retried at the next start, spec D1). If the rename fails, take ownership of the root and continue with sanitize.
- sanitize: `DataRootSanitizer` on the pinned root; then set owner and protected DACL on the root handle last. Outcome: `DataRootForeignEntriesRemoved` if anything was deleted; else `DataRootRepaired` if the root security changed; else `DataRootUnchanged`.
- Every start first looks for `GameOver.removed-*` siblings of the data root and removes them the same way (failure sets the flag, never throws).

- [ ] **Step 1: Write the failing tests.** All `[Category("Elevated")]`, `Elevation.Require()` first, a `TempFolder` with the data root as child `root`; foreign owner means owner set to `S-1-5-32-545` inside a `TokenPrivileges.Enable(Restore)` scope that ends before `Protect` runs:
  - `Protect_CreatesRootWithProtectedAcl_WhenRootIsMissing` (acceptance 1)
  - `Protect_RepairsRootAndResetsTrustedEntries_WhenAclIsLoosened` (acceptance 2): trusted `keep.txt` with an explicit Users entry; outcome `DataRootRepaired`; root ACL protected; `keep.txt` exists with no explicit entries.
  - `Protect_ReturnsUnchanged_WhenRootIsAlreadyProtected`
  - `Protect_RemovesForeignEntries_WhenTrustedRootIsUnprotected` (acceptance 2a): root inherits a Users create grant; foreign `appsettings.machine.json` and foreign `logs\` with a trusted file inside; trusted `keep.txt`; outcome `DataRootForeignEntriesRemoved`; only `keep.txt` remains.
  - `Protect_RemovesJunctionWithoutTouchingTarget_WhenTrustedRootContainsJunction` (acceptance 2b, `[TestCase]` basic-user and administrator junction; placed in the RG fixture of Task 3, written after Task 3 exists): target folder with `target.txt`; record the target's SDDL first; after `Protect` the junction is gone, `target.txt` exists, target SDDL unchanged.
  - `Protect_DeletesHardLinkedFile_WhenTrustedRootContainsHardLink` (acceptance 2c): `File.CreateHardLink`-style link (P/Invoke `CreateHardLinkW` in the test) from `root\linked.txt` to a file outside; after `Protect` `linked.txt` is gone, the outside file exists with its SDDL unchanged.
  - `Protect_RecreatesEmptyRoot_WhenOwnerIsForeign` (acceptance 3): outcome `DataRootRecreated(ForeignOwner)`; root empty and protected; no `GameOver.removed-*` sibling remains (test folder names the root `GameOver` inside the temp folder so the aside pattern applies).
  - `Protect_ReplacesFileWithProtectedFolder_WhenRootIsFile` (acceptance 3a): outcome `DataRootRecreated(NotDirectory)`.
  - `Protect_ReplacesJunctionAndKeepsTarget_WhenRootIsJunction` (acceptance 4)
  - `Protect_DoesNotFollowJunction_WhenForeignRootContainsJunction` (acceptance 5)
  - `Protect_RecreatesRoot_WhenForeignEntriesDenyAccess` (acceptance 5a): foreign root with read-only `locked.txt` whose protected DACL has one deny `FullControl` for `S-1-1-0`; `SeRestorePrivilege` is disabled when `Protect` runs.
  - `Protect_WarnsAndKeepsAside_WhenAsideFolderCannotBeDeleted` (acceptance 5b): foreign root with `held.txt`; hold a `FileStream` on it with `FileShare.None` during the first `Protect`; result `AsideCleanupFailed = true`, new root protected; dispose the stream; second `Protect` leaves no `GameOver.removed-*` sibling and returns `AsideCleanupFailed = false`.
  - `Remove_DeletesRootWithoutFollowingJunction_WhenRootContainsJunction`
- [ ] **Step 2: Run** `dotnet test --project tests/integration/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj` from an elevated terminal. Expected: compile failure.
- [ ] **Step 3: Implement** the files above.
- [ ] **Step 4: Run elevated.** Expected: PASS. Run 5a alone in a fresh process (`--filter`) too, so no earlier test's privilege state helps it. Run once non-elevated: Elevated tests Inconclusive, nothing fails.
- [ ] **Step 5: Confirm on CI** after the first push: the `Windows integration` job runs the Elevated tests and they pass (spec D7). If not, stop and report through the channel.

### Task 3: RedirectionGuard and Developer Mode check

**Files:**
- Create: `src/windows/GameOver.Windows.Infrastructure/Security/RedirectionGuard.cs`, `Security/DeveloperMode.cs`
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Security/RedirectionGuardTests.cs`

**Interfaces:**
- `public static class RedirectionGuard { public static RedirectionGuardResult Enable(); }` with `public union RedirectionGuardResult(RedirectionGuardEnabled, RedirectionGuardUnavailable)` and `sealed record RedirectionGuardUnavailable(int Win32Error)`. `SetProcessMitigationPolicy(ProcessRedirectionTrustPolicy, ref policy, size)` with `EnforceRedirectionTrust` = bit 0; enum value and struct from the Windows SDK, not guessed. Never throws.
- `public static class DeveloperMode { public static bool IsEnabled(); }`: verify the registry location against a primary Microsoft source first (spec D3 marks it a hypothesis); if none confirms it, stop and report.

- [ ] **Step 1: Write the failing tests** in one `[NonParallelizable]` fixture that is the only one enabling RG (comment: the policy cannot be turned off; spec acceptance table note on RG):
  - `Enable_ReturnsEnabledAndSetsEnforceFlag_WhenCalled` (acceptance 9): result `RedirectionGuardEnabled`; `GetProcessMitigationPolicy` (test-local `LibraryImport`) shows the enforce bit.
  - `Enable_BlocksBasicUserJunction_WhenEnabled` (acceptance 9a, Elevated): junction from `Junctions.CreateAsBasicUser` to a folder with a file; after `Enable`, `Directory.GetFiles(link)` fails with `IOException` whose `HResult` maps to Win32 error 448.
  - `Protect_RemovesJunctionWithoutTouchingTarget_WhenTrustedRootContainsJunction` from Task 2 (acceptance 2b) lives in this fixture, because the spec requires it with RG enabled; Task 2 writes the test body, this fixture hosts it.
- [ ] **Step 2: Run.** Expected: compile failure.
- [ ] **Step 3: Implement** both classes.
- [ ] **Step 4: Run.** Expected: PASS.

### Task 4: Service startup order, lock file, and outcome log

**Files:**
- Create: `src/windows/GameOver.Windows.Service/Hosting/ServiceStartup.cs`, `Hosting/StartupReport.cs`, `Hosting/SingleInstanceLock.cs`
- Modify: `src/windows/GameOver.Windows.Service/Program.cs`
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/ServiceStartupTests.cs`, `Hosting/StartupReportTests.cs`

**Interfaces:**
- Consumes: Tasks 1 to 3.
- Produces:
  - `internal sealed record StartupFacts(RedirectionGuardResult RedirectionGuard, DataRootProtectionResult DataRoot, bool DeveloperModeEnabled)`
  - `internal sealed class SingleInstanceLock : IDisposable { public static SingleInstanceLock Acquire(string dataRoot); }`: `new FileStream(Path.Combine(dataRoot, "service.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)`; an `IOException` becomes `InvalidOperationException("Another GameOver service instance is running.")`. Registered as a singleton instance in the host so it lives as long as the host.
  - `internal static class ServiceStartup { public static IHost CreateHost(string[] args, ServiceHostPaths paths, RedirectionGuardResult guard, IDataRootProtection protection); }`: `protection.Protect(paths.DataRoot)`, `SingleInstanceLock.Acquire`, `ServiceHostFactory.CreateBuilder(args, paths)`, register the lock, `Build()`, `StartupReport.Write(logger, facts)`, return the host.
  - `internal static class StartupReport { public static void Write(ILogger logger, StartupFacts facts); }`, templates: `Information` `"Data root {Outcome}."` (`created`, `repaired`, `unchanged`); `Warning` `"Data root recreated: {Reason}."`; `Warning` `"Data root repaired: foreign entries removed."`; `Warning` `"Removed data root copy could not be deleted; retrying at next start."`; `Warning` `"RedirectionGuard unavailable: error {Win32Error}."`; `Warning` `"Developer Mode is enabled; symbolic links by standard users are outside the protection."`. Branch over the outcome hierarchy with a `switch` expression returning an `Action`.
  - `Program.cs`: `var guard = RedirectionGuard.Enable();` first, then `using var host = ServiceStartup.CreateHost(args, ServiceHostPaths.ForMachine(), guard, DataRootProtections.Create()); await host.RunAsync();`

- [ ] **Step 1: Write the failing tests:**
  - `CreateHost_Throws_WhenDataRootCannotBeProtected` (acceptance 7): substitute `Protect` throws; `CreateHost` throws; `logs` folder does not exist.
  - `CreateHost_ProtectsDataRootBeforeBuilding_WhenCalled`: `Protect` received `paths.DataRoot` once.
  - `Acquire_Throws_WhenLockIsHeld` (acceptance 12a): hold `service.lock` with `FileShare.None`; `Acquire` throws `InvalidOperationException`.
  - `Write_LogsExpectedRecord_WhenOutcomeIsGiven` (`[TestCaseSource]` over every outcome, the aside flag, RG unavailable, Developer Mode) (acceptance 8): exactly the expected records with level and rendered message as in the templates; no message contains `S-1-`.
- [ ] **Step 2: Run.** Expected: compile failure.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run.** Expected: PASS, including existing `ServiceHostFactoryTests` and `ServiceLoggingTests`.

### Task 5: Local database and migration at start

**Files:**
- Modify: `src/Directory.Packages.props` (Windows client group: `Microsoft.EntityFrameworkCore.Sqlite` 11.0.1, matching `Microsoft.EntityFrameworkCore`), `GameOver.Windows.Infrastructure.csproj` (`Microsoft.EntityFrameworkCore.Sqlite`, `EFCore.NamingConventions`, `Microsoft.EntityFrameworkCore.Design` with `PrivateAssets="all"`), `src/.editorconfig` (`[windows/**/Data/Migrations/*.cs]` with `generated_code = true`), `Bootstrap/WindowsInfrastructureBootstrap.cs`, `GameOver.Windows.Service/Bootstrap/WindowsServiceBootstrap.cs`, `Bootstrap/ServiceHostFactory.cs`, `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/ServiceHostFolders.cs`, `docs/architecture/decisions/0011-license-agpl.md`
- Create in `.Infrastructure/Data/`: `LocalDbContext.cs`, `DeviceCredentialRecord.cs`, `LocalDbContextDesignFactory.cs` (`IDesignTimeDbContextFactory<LocalDbContext>` with a temp path), `LocalDatabaseMigration.cs`, `Migrations/*` (generated)
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Data/LocalDatabaseMigrationTests.cs`

**Interfaces:**
- `internal sealed class LocalDbContext : DbContext` with `DbSet<DeviceCredentialRecord> DeviceCredentials`.
- `internal sealed class DeviceCredentialRecord` with required `int Id`, `byte[] ProtectedKey`, `DateTimeOffset WrittenAt`; `public const int SingleRowId = 1`; key mapped `ValueGeneratedNever()`; columns `id`, `protected_key`, `written_at`.
- `AddWindowsInfrastructure(string dataRoot)` registers `AddDbContextFactory<LocalDbContext>` (`UseSqlite($"Data Source={Path.Combine(dataRoot, "gameover.db")}")`, `UseSnakeCaseNamingConvention()`) and `AddHostedService<LocalDatabaseMigration>()` as its first hosted service.
- `AddServiceHost(ServiceHostPaths paths, ServiceRunMode runMode)` passes `paths.DataRoot`.
- `internal sealed class LocalDatabaseMigration : IHostedService`: `StartAsync` links the token with a 5-minute timeout, then: `ExecuteSqlRawAsync("DELETE FROM \"__EFMigrationsLock\"")` only when the table exists (`sqlite_master` check); `GetPendingMigrationsAsync`; `MigrateAsync` only when pending. Exceptions propagate.
- `ServiceHostFolders` creates `DataRoot` in its constructor; update its comment.

- [ ] **Step 1: Verify licenses before adding packages** with the license check from `docs/operations/local-development.md#check-dependency-licenses`. Every new direct and transitive package (including `SQLitePCLRaw.*`) must be on the allowlist; if not, stop and report, no override without the owner.
- [ ] **Step 2: Write the failing tests:**
  - `StartAsync_CreatesSchema_WhenDatabaseIsNew` (acceptance 10)
  - `StartAsync_WritesNothing_WhenNoMigrationIsPending` (acceptance 10): second run leaves the history count and `File.GetLastWriteTimeUtc` of `gameover.db` unchanged.
  - `StartAsync_Succeeds_WhenDatabaseHasUnknownLaterMigration` (acceptance 11): history row `29991231000000_FromNewerRelease` plus a `device_credentials` row; second run succeeds; both rows remain.
  - `StartAsync_Completes_WhenStaleMigrationLockExists` (acceptance 11a): after a first run create `__EFMigrationsLock` as EF Core does (read its shape from the EF Core 11 SQLite provider source or a generated database, not guessed) and insert a row; second run completes within 30 seconds (`CancelAfter`).
  - `CreateBuilder_RegistersMigrationAsFirstHostedService_WhenHostIsBuilt` (acceptance 12)
- [ ] **Step 3: Run.** Expected: compile failure.
- [ ] **Step 4: Implement**; generate: `dotnet ef migrations add Initial --project windows/GameOver.Windows.Infrastructure --startup-project windows/GameOver.Windows.Infrastructure --context LocalDbContext --output-dir Data/Migrations`.
- [ ] **Step 5: Run.** Expected: PASS, including all existing Windows integration tests.
- [ ] **Step 6: Record the verified licenses** in ADR-0011.

### Task 6: Device credential service (Application)

**Files:**
- Create in `src/windows/GameOver.Windows.Application/Credentials/`: `DeviceCredential.cs`, `DeviceNotPaired.cs`, `CredentialUnreadableError.cs`, `UnprotectResult.cs`, `LoadDeviceCredentialResult.cs`, `ICredentialProtection.cs`, `IDeviceCredentialRecords.cs`, `IDeviceCredentials.cs`, `DeviceCredentials.cs`
- Modify: `GameOver.Windows.Application.csproj` (`Microsoft.Extensions.Logging.Abstractions` if not transitive, `stbychkov.AutoLoggerMessage` with `PrivateAssets="all"`), `Bootstrap/WindowsApplicationBootstrap.cs` (singleton `IDeviceCredentials` → `DeviceCredentials`), `GameOver.Windows.UnitTests.csproj` (`Microsoft.Extensions.Diagnostics.Testing`)
- Test: `src/tests/unit/GameOver.Windows.UnitTests/Credentials/DeviceCredentialsTests.cs`

**Interfaces (namespace `GameOver.Windows.Application.Credentials`, public unless noted):**
- `sealed record DeviceCredential(byte[] PrivateKeyPkcs8)`; `sealed record DeviceNotPaired`; `sealed record CredentialUnreadableError`
- `union UnprotectResult(byte[], CredentialUnreadableError)`; `union LoadDeviceCredentialResult(DeviceCredential, DeviceNotPaired)`
- `interface ICredentialProtection { byte[] Protect(byte[] secret); UnprotectResult Unprotect(byte[] blob); }`
- `interface IDeviceCredentialRecords { Task<byte[]?> Read(CancellationToken cancellationToken); Task Write(byte[] protectedKey, CancellationToken cancellationToken); }`
- `interface IDeviceCredentials { Task Save(DeviceCredential credential, CancellationToken cancellationToken); Task<LoadDeviceCredentialResult> Load(CancellationToken cancellationToken); }`
- `internal sealed class DeviceCredentials : IDeviceCredentials` (constructor: `ICredentialProtection`, `IDeviceCredentialRecords`, `ILogger<DeviceCredentials>`)

- [ ] **Step 1: Write the failing tests** (acceptance 13 to 15): `Save_WritesProtectedBytes_WhenCredentialIsGiven`; `Load_ReturnsCredential_WhenBlobIsReadable`; `Load_ReturnsNotPairedWithoutLog_WhenNoRecordExists` (`Unprotect` not called); `Load_ReturnsNotPairedAndWarns_WhenBlobIsUnreadable` (one `Warning` with the exact text; message and values contain no byte array).
- [ ] **Step 2: Run** the unit test project. Expected: compile failure.
- [ ] **Step 3: Implement**; union `switch` expressions with a `null` arm.
- [ ] **Step 4: Run.** Expected: PASS.

### Task 7: DPAPI adapter, credential records, and the LocalMachine fitness rule

**Files:**
- Create: `.Infrastructure/Credentials/DpapiCredentialProtection.cs`, `Credentials/DeviceCredentialRecords.cs`
- Modify: `src/Directory.Packages.props` (`System.Security.Cryptography.ProtectedData`, current 11.0.x), `GameOver.Windows.Infrastructure.csproj`, `Bootstrap/WindowsInfrastructureBootstrap.cs` (singletons `ICredentialProtection` → `DpapiCredentialProtection`, `IDeviceCredentialRecords` → `DeviceCredentialRecords`), ADR-0011 line from Task 5
- Modify (fitness): the architecture tests in `src/tests/fitness/GameOver.ArchitectureTests/` gain a rule that fails when any type in a `GameOver.Windows.*` assembly references `System.Security.Cryptography.DataProtectionScope.LocalMachine` (a field load of that enum member, found the way the existing method-call rules find calls; read `Code/CodeRules.QueryFilters.cs` for the pattern), with a fixture that breaks it and a test that the rule reports exactly that fixture. This adds a rule and weakens none; ADR-0030 and the ADR-0014 Enforcement list record it (Task 9).
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Credentials/DpapiCredentialProtectionTests.cs`, `Credentials/DeviceCredentialRecordsTests.cs`, the architecture test file next to the existing code rule tests

**Interfaces:**
- `DpapiCredentialProtection.Protect` and `Unprotect` first throw `InvalidOperationException` when the thread impersonates (`WindowsIdentity.GetCurrent(ifImpersonating: true)` is not null). `Unprotect` catches only `CryptographicException` → `CredentialUnreadableError` (comment: unreadable means not paired, spec D6).
- `DeviceCredentialRecords`: one context per call; `Write` inserts or updates `SingleRowId`, `WrittenAt` from `TimeProvider`.

- [ ] **Step 1: Write the failing tests:** `Protect_ReturnsBlobThatUnprotectsToSecret_WhenCalled` (acceptance 16); `Unprotect_ReturnsUnreadable_WhenBlobIsTampered` (flipped byte, random 64 bytes, empty array; acceptance 16); `Write_OverwritesSingleRow_WhenCalledTwice` and `Read_ReturnsNull_WhenNothingIsStored` (acceptance 17); the fitness rule tests (acceptance 16a); `CreateBuilder_ResolvesDeviceCredentials_WhenHostIsBuilt` in `ServiceHostFactoryTests`.
- [ ] **Step 2: Run** the integration and architecture test projects. Expected: compile failure.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run.** Expected: PASS.

### Task 8: Developer install script

**Files:**
- Modify: `deploy/windows/dev-install.cs`

- [ ] **Step 1:** Add `#:project ../../src/windows/GameOver.Windows.Infrastructure/GameOver.Windows.Infrastructure.csproj` and build the script from `src/` (`dotnet build ../deploy/windows/dev-install.cs`). If it does not build, stop and report; do not copy the code (spec D2).
- [ ] **Step 2:** In `Script.Run`, after the elevation check and before the command: `RedirectionGuard.Enable()`; on `RedirectionGuardUnavailable` print `RedirectionGuard is unavailable on this Windows build (error <n>); install refused.` and return 1.
- [ ] **Step 3:** In `Installer.Install`, after `StopIfRunning` and before `Publish`: `Protect(Installation.DataRoot)`; print `Data root created`, `recreated (<reason>)`, `repaired`, `repaired (foreign entries removed)`, or `unchanged`, plus a line when the aside cleanup failed. In `Uninstaller`, replace `Folders.Delete(Installation.DataRoot)` with `Remove(Installation.DataRoot)`.
- [ ] **Step 4:** `dotnet csharpier check --config-path .csharpierrc ../deploy/windows` from `src/`; the script builds without warnings.
- [ ] **Step 5: Manual checks** (acceptance 18, 9b), results in the PR description: as a standard user create `%ProgramData%\GameOver\appsettings.machine.json` (or reuse a legacy root that inherits Users rights); elevated, run `install`; output says recreated or foreign entries removed; `icacls %ProgramData%\GameOver` shows only SYSTEM and Administrators `(OI)(CI)(F)`, owner Administrators; the file is gone. For 9b, temporarily force the guard result to unavailable in a local build and confirm the refusal message, then revert.

### Task 9: Documentation and final checks

**Files:**
- Create: `docs/architecture/decisions/0030-windows-client-local-storage.md` (Status: Proposed; Context; Decision with D1, D3, D4, D5, D6; Alternatives from the spec's Approaches considered and the rejected global mutex; Consequences with every residual risk named in spec D1, D3, D5; the fitness rule)
- Modify: `docs/architecture/decisions/README.md` (row 0030); `docs/architecture/decisions/0014-clean-architecture-modules.md` Enforcement (LocalMachine rule); `docs/architecture/overview.md` section 6.5; `docs/architecture/security-and-privacy.md` (pre-created folder row, line 70 DPAPI scope, line 73 residual risk: an administrator or any process running as SYSTEM can extract the key; Developer Mode out of scope); `docs/architecture/decisions/0024-external-identity-provider.md` (DPAPI scope line with link); `.agents/rules/windows-client.md` (local state bullet per spec Documentation changes); `docs/backlog/epics/E06-windows-service.md` (criterion, notes, status Done); the E12 epic file (MSI reuses the data root code with RedirectionGuard and refuses without it); `docs/operations/local-development.md` (console mode needs elevation; credential bound to the developer in console mode; install behavior and refusal without RedirectionGuard; Developer Mode); `.agents/rules/tests.md` (`Support/Elevation`, `Support/Junctions`, `Support/TempFolder`, changed `ServiceHostFolders`)

- [ ] **Step 1: Write the documents.** Nothing outside `docs/superpowers/` links to or mentions the spec or this plan.
- [ ] **Step 2: Manual check (acceptance 19):** install with `dev-install.cs`; service runs; `gameover.db` and `service.lock` exist; the log has the data root line. Make the start fail on purpose (for example hold `service.lock` from an elevated PowerShell with `[IO.File]::Open(..., 'OpenOrCreate', 'ReadWrite', 'None')` and restart the service): record whether the Application Event Log has the .NET runtime entry, whether the System log has 7031 or 7034, whether SCM restarts the service, and the exit code. Record the findings in ADR-0030.
- [ ] **Step 3: Format:** `dotnet csharpier format .`, then `dotnet csharpier check .` from `src/`. Expected: no changes.
- [ ] **Step 4: Build and test** elevated: `dotnet build GameOver.slnx`, `dotnet test --solution windows.slnf`, `dotnet test --solution linux.slnf`, `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: all pass, no warnings in touched projects.
- [ ] **Step 5: Inspection gate:** `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings or errors.

# Protected local storage Implementation Plan

Story: E06-F05-S01
Communication: branch `comm/e06-f05-s01`, file `communication.md`, script `.agents/scripts/story-comm.sh`

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Protect `%ProgramData%\GameOver\` before the service touches it, add a migrated local SQLite database, and store the device credential encrypted with DPAPI under LocalSystem.

**Architecture:** A pure decision (`DataRootPolicy`) in `GameOver.Windows.Application` picks create, recreate, or repair; `.Infrastructure` applies it with Windows ACL APIs and is called by the service before the host is built and by `dev-install.cs` through `#:project`. EF Core SQLite (`LocalDbContext`, one context per operation) migrates in the first hosted service. The credential flows through Application ports (`IDeviceCredentials`, `ICredentialProtection`, `IDeviceCredentialRecords`) to a DPAPI adapter and a SQLite table.

**Tech Stack:** .NET 11, C# 15, EF Core 11 SQLite, `EFCore.NamingConventions`, `System.Security.Cryptography.ProtectedData`, `LibraryImport` P/Invoke, NUnit, Shouldly, NSubstitute, `Microsoft.Extensions.Diagnostics.Testing`.

**Spec:** `docs/superpowers/specs/2026-12-21-protected-local-storage-design.md` (read it first; decisions D1 to D7 and the acceptance table are referenced by number below).

## Global Constraints

- All `dotnet` commands run from `src/` of the worktree.
- `GameOver.Windows.Application` and `.Domain` target `net11.0` and call no Windows API.
- Protected ACL: owner `S-1-5-32-544` (BUILTIN\Administrators); exactly two allow entries, `FileSystemRights.FullControl`, `InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit`, `PropagationFlags.None`, for `S-1-5-18` and `S-1-5-32-544`; `SetAccessRuleProtection(isProtected: true, preserveInheritance: false)`.
- Trusted owners: `S-1-5-18`, `S-1-5-32-544`. Anything else is foreign.
- Database file: `Path.Combine(dataRoot, "gameover.db")`. Table `device_credentials`. Snake case names via `UseSnakeCaseNamingConvention()`.
- DPAPI: `ProtectedData.Protect(secret, optionalEntropy: null, DataProtectionScope.CurrentUser)`. No entropy, no machine scope.
- Warning text for an unreadable credential, exact: `Device credential cannot be decrypted; the device is treated as not paired.` No blob, key, exception message, path beyond the data root, or SID in any log.
- Elevated tests: `[Category("Elevated")]`; Inconclusive without elevation locally; fail when environment variable `GITHUB_ACTIONS` is `true` and the process is not elevated.
- New packages must pass `build/license-allowlist.json` (CI `Licenses` job); record verified licenses in ADR-0011.
- Follow `.agents/rules/csharp.md`, `csharp-style.md`, `windows-client.md`, `tests.md`. No commits are part of this plan; the owner's commit policy applies.

## Review Focus

1. A child sets a deny-everyone entry and the read-only attribute on files inside a pre-created root: the recreate must still succeed (test in Task 2, `Protect_RecreatesRoot_WhenForeignEntriesDenyAccess`).
2. A junction inside a foreign root that points at a folder with files: deletion removes the link and never touches the target (Task 2, `Protect_DoesNotFollowJunction_WhenForeignRootContainsJunction`).
3. The service host tests start the host against a temp data root: the root must exist before the migration hosted service runs, or SQLite fails to open the file (Task 5 updates `ServiceHostFolders`).
4. A rolled-back older client opens a database migrated by a newer release (Task 5, `StartAsync_Succeeds_WhenDatabaseHasUnknownLaterMigration`).
5. The DPAPI adapter receives a truncated or random blob: it returns `CredentialUnreadableError` and never throws (Task 7, `Unprotect_ReturnsUnreadable_WhenBlobIsTampered`).

---

### Task 1: Data root decision (Application)

**Files:**
- Create: `src/windows/GameOver.Windows.Application/Storage/DataRootFacts.cs`, `DataRootAction.cs`, `DataRootOutcome.cs`, `DataRootPolicy.cs`, `IDataRootProtection.cs`
- Test: `src/tests/unit/GameOver.Windows.UnitTests/Storage/DataRootPolicyTests.cs`

**Interfaces:**
- Produces (namespace `GameOver.Windows.Application.Storage`, all `public`, used by `.Infrastructure` and `.Service`):
  - `sealed record DataRootFacts(bool Exists, bool IsReparsePoint, bool OwnerIsTrusted)`
  - `enum RecreateReason { ReparsePoint, ForeignOwner }`
  - `closed record DataRootAction`; cases `sealed record CreateDataRoot : DataRootAction`, `sealed record RecreateDataRoot(RecreateReason Reason) : DataRootAction`, `sealed record RepairDataRoot : DataRootAction`
  - `closed record DataRootOutcome`; cases `DataRootCreated`, `DataRootRecreated(RecreateReason Reason)`, `DataRootRepaired`, `DataRootUnchanged` (all `sealed record ... : DataRootOutcome`)
  - `static class DataRootPolicy { public static DataRootAction Decide(DataRootFacts facts) }`
  - `interface IDataRootProtection { DataRootOutcome Protect(string dataRoot); void Remove(string dataRoot); }` (synchronous: ACL APIs have no async form)

- [ ] **Step 1: Write the failing tests** (acceptance 6), one per row:
  - `Decide_ReturnsCreate_WhenRootIsMissing`: `new DataRootFacts(false, false, false)` → `CreateDataRoot`
  - `Decide_ReturnsRecreateForReparsePoint_WhenRootIsReparsePoint`: `(true, true, true)` → `RecreateDataRoot(RecreateReason.ReparsePoint)` (reparse point wins over a trusted owner)
  - `Decide_ReturnsRecreateForForeignOwner_WhenOwnerIsNotTrusted`: `(true, false, false)` → `RecreateDataRoot(RecreateReason.ForeignOwner)`
  - `Decide_ReturnsRepair_WhenOwnerIsTrusted`: `(true, false, true)` → `RepairDataRoot`
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Windows.UnitTests/GameOver.Windows.UnitTests.csproj`. Expected: compile failure (types missing).
- [ ] **Step 3: Implement the types above.** `Decide` checks `Exists`, then `IsReparsePoint`, then `OwnerIsTrusted`.
- [ ] **Step 4: Run the same command.** Expected: PASS.

### Task 2: Data root protection (Infrastructure) and elevated test support

**Files:**
- Create: `src/windows/GameOver.Windows.Infrastructure/Storage/DataRootProtection.cs` (internal, implements `IDataRootProtection`), `Storage/ProtectedAcl.cs` (builds the `DirectorySecurity` and the trusted SID set), `Storage/LinkSafeDeletion.cs`, `Security/TokenPrivileges.cs` (`LibraryImport` of `OpenProcessToken`, `LookupPrivilegeValueW`, `AdjustTokenPrivileges`; checks every return value and `GetLastWin32Error` after `AdjustTokenPrivileges` for `ERROR_NOT_ALL_ASSIGNED`), `Bootstrap/DataRootProtections.cs`
- Modify: `src/windows/GameOver.Windows.Infrastructure/GameOver.Windows.Infrastructure.csproj` (`AllowUnsafeBlocks` only if `LibraryImport` needs it for the struct; prefer blittable structs without it)
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Storage/DataRootProtectionTests.cs`, `src/tests/integration/GameOver.Windows.IntegrationTests/Support/Elevation.cs`, `Support/Junctions.cs`, `Support/TempFolder.cs`

**Interfaces:**
- Consumes: Task 1 types.
- Produces:
  - `public static class DataRootProtections { public static IDataRootProtection Create(); }` in `GameOver.Windows.Infrastructure.Bootstrap`. Comment why it exists: used before DI exists, by service startup and by `dev-install.cs`.
  - `internal static class TokenPrivileges { public static void Enable(string privilegeName); }` with constants `TakeOwnership = "SeTakeOwnershipPrivilege"`, `Restore = "SeRestorePrivilege"`. Throws `Win32Exception` on failure. Tests reuse it through the existing `InternalsVisibleTo`.
  - Test support (namespace `GameOver.Windows.IntegrationTests.Support`): `Elevation.Require()` (calls `Assume.That(isElevated)` locally, `Assert.Fail` when `GITHUB_ACTIONS` is `true` and not elevated); `Junctions.Create(string link, string target)` (runs `cmd.exe /c mklink /J`, checks the exit code); `TempFolder : IDisposable` (unique folder under `Path.GetTempPath()`; `Dispose` takes ownership and resets the ACL before deleting, so protected folders are removable).

`Protect(dataRoot)`:
1. Read facts: `Exists` from `Directory.Exists` or the reparse attribute on `new DirectoryInfo(dataRoot)` (a dangling junction must count as existing); `IsReparsePoint` from `FileAttributes.ReparsePoint`; `OwnerIsTrusted` from `GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier))`, read only when the root is not a reparse point.
2. `DataRootPolicy.Decide(facts)` and act:
   - `CreateDataRoot`: `new DirectoryInfo(dataRoot).Create(ProtectedAcl.Create())` (`FileSystemAclExtensions.Create`), then verify the owner is trusted and the root is not a reparse point; otherwise throw `InvalidOperationException` ("Data root could not be secured.").
   - `RecreateDataRoot`: `Remove(dataRoot)`, then the create path; outcome `DataRootRecreated(reason)`.
   - `RepairDataRoot`: compare the current owner and DACL with `ProtectedAcl` (SDDL of owner plus DACL sections); equal → `DataRootUnchanged`; otherwise `SetAccessControl` with the protected security → `DataRootRepaired`.

`Remove(dataRoot)` (`LinkSafeDeletion`): enable `TokenPrivileges.TakeOwnership`; if the path is a reparse point, delete the link itself (`Directory.Delete(path)` non-recursive for a directory link, `File.Delete` for a file link) and stop; otherwise for every entry, depth first: if it is a reparse point delete the link without descending; else set owner Administrators and a DACL granting Administrators full control, clear `ReadOnly`, recurse into directories, delete. Missing path is a no-op.

- [ ] **Step 1: Write the failing tests.** All carry `[Category("Elevated")]` and call `Elevation.Require()` first; each uses `TempFolder` with the data root as a child path `root`:
  - `Protect_CreatesRootWithProtectedAcl_WhenRootIsMissing` (acceptance 1): outcome `DataRootCreated`; owner `S-1-5-32-544`; `AreAccessRulesProtected` true; explicit rules exactly the two entries with `FullControl`, `ContainerInherit | ObjectInherit`, `Allow`; no inherited rules.
  - `Protect_RepairsRootAndKeepsFiles_WhenAclIsLoosened` (acceptance 2): create root, write `keep.txt`, add allow `FullControl` for `S-1-5-32-545`, enable inheritance; outcome `DataRootRepaired`; ACL equals the protected one; `keep.txt` exists.
  - `Protect_ReturnsUnchanged_WhenRootIsAlreadyProtected`: second `Protect` call after a create returns `DataRootUnchanged`.
  - `Protect_RecreatesEmptyRoot_WhenOwnerIsForeign` (acceptance 3): root with `appsettings.machine.json`; enable `TokenPrivileges.Restore`, set owner to `S-1-5-32-545`; outcome `DataRootRecreated(ForeignOwner)`; root empty; ACL protected.
  - `Protect_RecreatesRoot_WhenForeignEntriesDenyAccess` (acceptance 5a): foreign root with `locked.txt` marked read-only, owner `S-1-5-32-545`, protected DACL with a single deny `FullControl` for `S-1-1-0`; outcome `DataRootRecreated(ForeignOwner)`; root empty.
  - `Protect_ReplacesJunctionAndKeepsTarget_WhenRootIsJunction` (acceptance 4): `target` folder with `target.txt`; `root` is a junction to it; outcome `DataRootRecreated(ReparsePoint)`; `root` is a real folder without the reparse attribute and empty; `target/target.txt` exists.
  - `Protect_DoesNotFollowJunction_WhenForeignRootContainsJunction` (acceptance 5): foreign root containing `link` → junction to `target` with `target.txt`; after `Protect`, `target/target.txt` exists and its ACL is unchanged.
  - `Remove_DeletesRootWithoutFollowingJunction_WhenRootContainsJunction`: same layout with a trusted root; `Remove` deletes `root`, `target/target.txt` exists.
- [ ] **Step 2: Run** `dotnet test --project tests/integration/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj` from an elevated terminal. Expected: compile failure.
- [ ] **Step 3: Implement** `ProtectedAcl`, `TokenPrivileges`, `LinkSafeDeletion`, `DataRootProtection`, `DataRootProtections` as described.
- [ ] **Step 4: Run the same command elevated.** Expected: PASS. Run it once non-elevated: the Elevated tests report Inconclusive, nothing fails.
- [ ] **Step 5: Verify the CI hypothesis (spec D7).** Push the story branch and check the `Windows integration` job: the Elevated tests must pass, not fail on `Elevation.Require()`. If the runner is not elevated, stop and report through the channel; do not weaken the guard.

### Task 3: RedirectionGuard

**Files:**
- Create: `src/windows/GameOver.Windows.Infrastructure/Security/RedirectionGuard.cs`
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Security/RedirectionGuardTests.cs`

**Interfaces:**
- Produces: `public static class RedirectionGuard { public static void Enable(); }` in `GameOver.Windows.Infrastructure.Security`. Calls `SetProcessMitigationPolicy(ProcessRedirectionTrustPolicy, ref policy, size)` with `EnforceRedirectionTrust = 1` (bit 0 of `Flags`), `LibraryImport` from `kernel32.dll`; throws `Win32Exception` when it returns false. Take the enum value of `ProcessRedirectionTrustPolicy` from the Windows SDK `winnt.h` and the struct layout from the spec's Microsoft Learn link; do not guess.

- [ ] **Step 1: Write the failing test** `Enable_SetsEnforceFlag_WhenCalled` (acceptance 9) in its own `[NonParallelizable]` fixture: call `RedirectionGuard.Enable()`, then read the policy with `GetProcessMitigationPolicy` (test-local `LibraryImport`) for the current process; `EnforceRedirectionTrust` bit is set. Fixture comment: the policy cannot be turned off and stays for the rest of the run (spec, acceptance 9).
- [ ] **Step 2: Run** the integration test project. Expected: compile failure.
- [ ] **Step 3: Implement** `RedirectionGuard.Enable`.
- [ ] **Step 4: Run.** Expected: PASS.

### Task 4: Service startup order and outcome log

**Files:**
- Create: `src/windows/GameOver.Windows.Service/Hosting/ServiceStartup.cs`, `Hosting/DataRootOutcomeLog.cs`
- Modify: `src/windows/GameOver.Windows.Service/Program.cs`
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/ServiceStartupTests.cs`, `Hosting/DataRootOutcomeLogTests.cs`

**Interfaces:**
- Consumes: `IDataRootProtection`, `DataRootOutcome` (Task 1), `DataRootProtections.Create()` (Task 2), `RedirectionGuard.Enable()` (Task 3), existing `ServiceHostFactory.CreateBuilder(string[] args, ServiceHostPaths paths)` (unchanged).
- Produces:
  - `internal static class ServiceStartup { public static IHost CreateHost(string[] args, ServiceHostPaths paths, IDataRootProtection protection); }`: `protection.Protect(paths.DataRoot)` first, then `ServiceHostFactory.CreateBuilder(args, paths).Build()`, then `DataRootOutcomeLog.Write(logger, outcome)` with `ILogger` for category `GameOver.Windows.Service.Hosting.DataRootOutcomeLog` from the built host, then return the host.
  - `internal static class DataRootOutcomeLog { public static void Write(ILogger logger, DataRootOutcome outcome); }`: `switch` expression over the closed hierarchy returning an `Action`. Templates: `Information` `"Data root {Outcome}."` with `created`, `repaired`, `unchanged`; `Warning` `"Data root recreated: {Reason}."` with the `RecreateReason` name.
  - `Program.cs`: `RedirectionGuard.Enable();` as the first statement, then `using var host = ServiceStartup.CreateHost(args, ServiceHostPaths.ForMachine(), DataRootProtections.Create()); await host.RunAsync();`

- [ ] **Step 1: Write the failing tests:**
  - `CreateHost_Throws_WhenDataRootCannotBeProtected` (acceptance 7): substitute `IDataRootProtection.Protect` throws `InvalidOperationException`; `CreateHost` throws it; the data root's `logs` folder does not exist (the builder never ran).
  - `CreateHost_ProtectsDataRootBeforeBuilding_WhenCalled`: substitute returns `DataRootUnchanged`; `Protect` received `paths.DataRoot` once.
  - `Write_LogsInformation_WhenOutcomeIsNotRecreate` (`[TestCase]` for created, repaired, unchanged) and `Write_LogsWarningWithReason_WhenOutcomeIsRecreate` (`ReparsePoint`, `ForeignOwner`) with `FakeLogger` (acceptance 8): exactly one record, level and rendered message as in the templates; message contains no `S-1-`.
- [ ] **Step 2: Run** the integration test project. Expected: compile failure.
- [ ] **Step 3: Implement** `ServiceStartup`, `DataRootOutcomeLog`, and the new `Program.cs`.
- [ ] **Step 4: Run.** Expected: PASS, including the existing `ServiceHostFactoryTests` and `ServiceLoggingTests` unchanged.

### Task 5: Local database and migration at start

**Files:**
- Modify: `src/Directory.Packages.props` (Windows client group: `Microsoft.EntityFrameworkCore.Sqlite` 11.0.1, matching `Microsoft.EntityFrameworkCore`), `src/windows/GameOver.Windows.Infrastructure/GameOver.Windows.Infrastructure.csproj` (`Microsoft.EntityFrameworkCore.Sqlite`, `EFCore.NamingConventions`, `Microsoft.EntityFrameworkCore.Design` with `PrivateAssets="all"`), `src/.editorconfig` (add `[windows/**/Data/Migrations/*.cs]` with `generated_code = true`, next to the server entry), `Bootstrap/WindowsInfrastructureBootstrap.cs`, `src/windows/GameOver.Windows.Service/Bootstrap/WindowsServiceBootstrap.cs`, `Bootstrap/ServiceHostFactory.cs`, `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/ServiceHostFolders.cs`, `docs/architecture/decisions/0011-license-agpl.md`
- Create: `src/windows/GameOver.Windows.Infrastructure/Data/LocalDbContext.cs`, `Data/DeviceCredentialRecord.cs`, `Data/LocalDbContextDesignFactory.cs` (`IDesignTimeDbContextFactory<LocalDbContext>` with a temp path, so `dotnet ef` never runs `Program`), `Data/LocalDatabaseMigration.cs`, `Data/Migrations/*` (generated)
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Data/LocalDatabaseMigrationTests.cs`

**Interfaces:**
- Produces:
  - `internal sealed class LocalDbContext : DbContext` with `DbSet<DeviceCredentialRecord> DeviceCredentials`.
  - `internal sealed class DeviceCredentialRecord { int Id; byte[] ProtectedKey; DateTimeOffset WrittenAt; }` with required members; key `Id` mapped `ValueGeneratedNever()`; the single row uses `Id = 1` (`DeviceCredentialRecord.SingleRowId`). Columns `id`, `protected_key`, `written_at`.
  - `AddWindowsInfrastructure(string dataRoot)` (new parameter) registers `AddDbContextFactory<LocalDbContext>` with `UseSqlite($"Data Source={Path.Combine(dataRoot, "gameover.db")}")` and `UseSnakeCaseNamingConvention()`, and `AddHostedService<LocalDatabaseMigration>()` as its first hosted service.
  - `AddServiceHost(ServiceHostPaths paths, ServiceRunMode runMode)` passes `paths.DataRoot`; `ServiceHostFactory.CreateBuilder` passes `paths`.
  - `internal sealed class LocalDatabaseMigration : IHostedService`: `StartAsync` creates a context from the factory and awaits `Database.MigrateAsync(cancellationToken)`; `StopAsync` returns completed. Exceptions propagate (spec D5, owner decision).
  - `ServiceHostFolders` creates `DataRoot` in its constructor; update its class comment (the startup step now guarantees the root exists before the host is built).

- [ ] **Step 1: Verify licenses before adding packages.** Add the package versions, restore, and run the license check from `docs/operations/local-development.md#check-dependency-licenses`. Every new direct and transitive package (including `SQLitePCLRaw.*`) must be on the allowlist. If one is not (SQLite itself is public domain), stop and report through the channel; do not add an override without the owner.
- [ ] **Step 2: Write the failing tests** (temp data root from `ServiceHostFolders`; build the host with `ServiceHostFactory.CreateBuilder`):
  - `StartAsync_CreatesSchema_WhenDatabaseIsNew` (acceptance 10): run the migration service; table `device_credentials` exists (query `sqlite_master`); `__EFMigrationsHistory` has one row per migration in the assembly.
  - `StartAsync_ChangesNothing_WhenRunTwice` (acceptance 10): second run leaves the history row count unchanged.
  - `StartAsync_Succeeds_WhenDatabaseHasUnknownLaterMigration` (acceptance 11): after a first run insert a history row `29991231000000_FromNewerRelease` and a row into `device_credentials`; second run succeeds; both rows still exist.
  - `CreateBuilder_RegistersMigrationAsFirstHostedService_WhenHostIsBuilt` (acceptance 12): first `IHostedService` from the built host is `LocalDatabaseMigration`.
- [ ] **Step 3: Run** the integration test project. Expected: compile failure.
- [ ] **Step 4: Implement** the context, record, design factory, hosted service, registrations, and `ServiceHostFolders` change. Generate the migration: `dotnet ef migrations add Initial --project windows/GameOver.Windows.Infrastructure --startup-project windows/GameOver.Windows.Infrastructure --context LocalDbContext --output-dir Data/Migrations`.
- [ ] **Step 5: Run.** Expected: PASS, including all existing Windows integration tests.
- [ ] **Step 6: Record the verified licenses** of the new packages in ADR-0011 (a "Windows client local storage (E06-F05-S01, verified <date> with the CI `nuget-license` command)" line).

### Task 6: Device credential service (Application)

**Files:**
- Create in `src/windows/GameOver.Windows.Application/Credentials/`: `DeviceCredential.cs`, `DeviceNotPaired.cs`, `CredentialUnreadableError.cs`, `UnprotectResult.cs`, `LoadDeviceCredentialResult.cs`, `ICredentialProtection.cs`, `IDeviceCredentialRecords.cs`, `IDeviceCredentials.cs`, `DeviceCredentials.cs`
- Modify: `GameOver.Windows.Application.csproj` (`Microsoft.Extensions.Logging.Abstractions` if not transitive, `stbychkov.AutoLoggerMessage` with `PrivateAssets="all"`), `Bootstrap/WindowsApplicationBootstrap.cs` (register `IDeviceCredentials` → `DeviceCredentials`, singleton), `src/tests/unit/GameOver.Windows.UnitTests/GameOver.Windows.UnitTests.csproj` (`Microsoft.Extensions.Diagnostics.Testing`)
- Test: `src/tests/unit/GameOver.Windows.UnitTests/Credentials/DeviceCredentialsTests.cs`

**Interfaces (namespace `GameOver.Windows.Application.Credentials`, public unless noted):**
- `sealed record DeviceCredential(byte[] PrivateKeyPkcs8)`; `sealed record DeviceNotPaired`; `sealed record CredentialUnreadableError`
- `union UnprotectResult(byte[], CredentialUnreadableError)`; `union LoadDeviceCredentialResult(DeviceCredential, DeviceNotPaired)`
- `interface ICredentialProtection { byte[] Protect(byte[] secret); UnprotectResult Unprotect(byte[] blob); }`
- `interface IDeviceCredentialRecords { Task<byte[]?> Read(CancellationToken cancellationToken); Task Write(byte[] protectedKey, CancellationToken cancellationToken); }`
- `interface IDeviceCredentials { Task Save(DeviceCredential credential, CancellationToken cancellationToken); Task<LoadDeviceCredentialResult> Load(CancellationToken cancellationToken); }`
- `internal sealed class DeviceCredentials : IDeviceCredentials` (constructor: `ICredentialProtection`, `IDeviceCredentialRecords`, `ILogger<DeviceCredentials>`)

- [ ] **Step 1: Write the failing tests** (substitutes for both ports, `FakeLogger<DeviceCredentials>`):
  - `Save_WritesProtectedBytes_WhenCredentialIsGiven` (acceptance 13): `Protect([1,2,3])` returns `[9,9]`; `Write` received `[9,9]`.
  - `Load_ReturnsCredential_WhenBlobIsReadable` (acceptance 13): `Read` returns `[9,9]`, `Unprotect` returns `[1,2,3]`; result is `DeviceCredential` with `[1,2,3]`.
  - `Load_ReturnsNotPairedWithoutLog_WhenNoRecordExists` (acceptance 14): `Read` returns null; result `DeviceNotPaired`; no log records; `Unprotect` not called.
  - `Load_ReturnsNotPairedAndWarns_WhenBlobIsUnreadable` (acceptance 15): `Unprotect` returns `CredentialUnreadableError`; result `DeviceNotPaired`; exactly one `Warning` with the exact text from Global Constraints; the record's message and values contain neither `9` sequences of the blob nor any byte array.
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Windows.UnitTests/GameOver.Windows.UnitTests.csproj`. Expected: compile failure.
- [ ] **Step 3: Implement** the types and `DeviceCredentials`; branch on the unions with `switch` expressions and a `null` arm.
- [ ] **Step 4: Run.** Expected: PASS.

### Task 7: DPAPI adapter and credential records (Infrastructure)

**Files:**
- Create: `src/windows/GameOver.Windows.Infrastructure/Credentials/DpapiCredentialProtection.cs`, `Credentials/DeviceCredentialRecords.cs`
- Modify: `src/Directory.Packages.props` (`System.Security.Cryptography.ProtectedData`, current 11.0.x), `GameOver.Windows.Infrastructure.csproj`, `Bootstrap/WindowsInfrastructureBootstrap.cs` (register `ICredentialProtection` → `DpapiCredentialProtection` and `IDeviceCredentialRecords` → `DeviceCredentialRecords`, singletons), ADR-0011 line from Task 5 (add this package)
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Credentials/DpapiCredentialProtectionTests.cs`, `Credentials/DeviceCredentialRecordsTests.cs`

**Interfaces:**
- Consumes: Task 6 ports, Task 5 `LocalDbContext`, `DeviceCredentialRecord.SingleRowId`, `TimeProvider` (already registered).
- `DpapiCredentialProtection.Unprotect` catches only `CryptographicException` and returns `CredentialUnreadableError` (comment: an unreadable blob means not paired, spec D6).
- `DeviceCredentialRecords` creates one context per call from `IDbContextFactory<LocalDbContext>`; `Write` inserts or updates row `SingleRowId` and sets `WrittenAt` from `TimeProvider`.

- [ ] **Step 1: Write the failing tests:**
  - `Protect_ReturnsBlobThatUnprotectsToSecret_WhenCalled` (acceptance 16): round trip returns the secret; the blob does not contain the secret as a subsequence.
  - `Unprotect_ReturnsUnreadable_WhenBlobIsTampered` (acceptance 16, Review Focus 5): flip one byte in the middle of a real blob → `CredentialUnreadableError`; a random 64-byte array and an empty array → `CredentialUnreadableError`; no exception.
  - `Write_OverwritesSingleRow_WhenCalledTwice` (acceptance 17): temp data root, migrated through `LocalDatabaseMigration`; write `[1]`, write `[2]`; `Read` from a new records instance returns `[2]`; table has one row.
  - `Read_ReturnsNull_WhenNothingIsStored`.
- [ ] **Step 2: Run** the integration test project. Expected: compile failure.
- [ ] **Step 3: Implement** both adapters and registrations.
- [ ] **Step 4: Run.** Expected: PASS. Also add a test `CreateBuilder_ResolvesDeviceCredentials_WhenHostIsBuilt` in `ServiceHostFactoryTests` that resolves `IDeviceCredentials` from the built host.

### Task 8: Developer install script

**Files:**
- Modify: `deploy/windows/dev-install.cs`

**Interfaces:**
- Consumes: `DataRootProtections.Create()`, `IDataRootProtection.Protect` and `Remove`, `DataRootOutcome` cases.

- [ ] **Step 1: Reference the infrastructure project.** Add `#:project ../../src/windows/GameOver.Windows.Infrastructure/GameOver.Windows.Infrastructure.csproj` and build the script (`dotnet build ../deploy/windows/dev-install.cs` from `src/`). If it does not build (props, central package versions, target framework), stop and report through the channel; do not copy the code (spec D2).
- [ ] **Step 2: Prepare the data root in `Installer.Install`** after `StopIfRunning` and before `Publish`: call `Protect(Installation.DataRoot)` and print the outcome (`Data root created`, `recreated (<reason>)`, `repaired`, `unchanged`). Replace `Folders.Delete(Installation.DataRoot)` in `Uninstaller` with `Remove(Installation.DataRoot)`.
- [ ] **Step 3: Check formatting and build** as `deploy.md` requires: `dotnet csharpier check --config-path .csharpierrc ../deploy/windows` from `src/`, and the script builds without warnings.
- [ ] **Step 4: Manual check (acceptance 18)** on a Windows machine with a standard user: as that user create `%ProgramData%\GameOver\appsettings.machine.json`; elevated, run `dotnet run ../deploy/windows/dev-install.cs -- install`; the output says recreated (ForeignOwner); `icacls %ProgramData%\GameOver` shows only SYSTEM and Administrators with `(OI)(CI)(F)` and owner Administrators; the file is gone. Report the result in the PR description.

### Task 9: Documentation and final checks

**Files:**
- Create: `docs/architecture/decisions/0030-windows-client-local-storage.md` (Status: Proposed; Context, Decision with D1, D3, D5, D6, Alternatives from the spec's Approaches considered, Consequences including the migration restart-loop risk and the console-mode credential binding)
- Modify: `docs/architecture/decisions/README.md` (index row 0030), `docs/architecture/overview.md` section 6.5 (local storage paragraph: DPAPI under LocalSystem, data root rule, RedirectionGuard, link to ADR-0030), `docs/architecture/security-and-privacy.md` (anti-tamper row for pre-created folders, line 70 DPAPI scope, line 73 residual risk: an administrator or any process running as SYSTEM can extract the key), `docs/architecture/decisions/0024-external-identity-provider.md` (DPAPI scope line with link to ADR-0030), `.agents/rules/windows-client.md` (local state bullet: DPAPI under LocalSystem, user scope, behind `ICredentialProtection`; data root rule applied before the host is built), `docs/backlog/epics/E06-windows-service.md` (criterion "DPAPI user scope under LocalSystem, no additional entropy"; notes: decisions with links to ADR-0030, HMAC key (M2) uses the same protection, MSI (E12) applies the same data root rule, known migration restart-loop risk; status Done), `docs/operations/local-development.md` (console mode needs an elevated terminal; credential bound to the developer's account in console mode; `install` resets a foreign data root; `uninstall --purge` does not follow links), `.agents/rules/tests.md` (Other test projects: `Support/Elevation`, `Support/Junctions`, `Support/TempFolder`, and the changed `ServiceHostFolders` behavior)

- [ ] **Step 1: Write the documents above.** Nothing outside `docs/superpowers/` links to or mentions the spec or this plan.
- [ ] **Step 2: Manual check (acceptance 19):** install with `dev-install.cs`; service starts; `%ProgramData%\GameOver\gameover.db` exists; service log has `Data root unchanged.` or `Data root created.`; then make the rule fail on purpose (for example run `GameOver.Windows.Service.exe --console` from a non-elevated terminal) and record whether the .NET runtime wrote an Application Event Log entry; record the finding in ADR-0030 (the spec marks it a hypothesis).
- [ ] **Step 3: Format** `dotnet csharpier format .` from `src/`; then `dotnet csharpier check .`. Expected: no changes reported.
- [ ] **Step 4: Build and test** from an elevated terminal: `dotnet build GameOver.slnx`, `dotnet test --solution windows.slnf`, `dotnet test --solution linux.slnf`, `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: all pass, no warnings in touched projects.
- [ ] **Step 5: Inspection gate** `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings or errors.

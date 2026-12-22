# Data Root in Program Files Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Keep the service's data in `%ProgramFiles%\GameOver\data` and replace the take-over and clean-up code with one create-or-verify rule.

**Architecture:** A pure policy in `GameOver.Windows.Application` decides from facts: create, use, or reject. `DataRootProtection` in `.Infrastructure` reads the facts and creates the folder with managed .NET APIs. The service refuses to start and `dev-install.cs` refuses to install on a rejected root.

**Tech Stack:** .NET 11, NUnit, Shouldly, NSubstitute.

**Spec:** `docs/superpowers/specs/2026-12-22-data-root-in-program-files-design.md`

## Global Constraints

- Data root: `Environment.SpecialFolder.ProgramFiles` + `GameOver\data`, never configurable.
- Protected ACL: owner `S-1-5-32-544`; exactly two allow entries, full control, container and object inherit, for `S-1-5-18` and `S-1-5-32-544`; inheritance disabled.
- An existing root is never repaired, deleted, or searched. Trusted owners: `S-1-5-18`, `S-1-5-32-544`.
- `GameOver.Windows.Application` calls no Windows APIs.
- Tests that apply the protected ACL carry `[Category("Elevated")]` and call `Elevation.Require()`.
- No em-dashes. Rules: `.agents/rules/csharp.md`, `csharp-style.md`, `tests.md`, `windows-client.md`, `deploy.md`.
- Database, migrations, device credential, `SingleInstanceLock`, and the `DataProtectionScope` fitness rule do not change.

## Review Focus

1. `%ProgramFiles%\GameOver` does not exist yet: creating `data` must not put the protected ACL on the parent, or users cannot read the agent. Task 1, `Ensure_KeepsParentInheritance_WhenParentIsMissing`.
2. The root is a junction whose target is gone: rejected as a reparse point, not treated as missing. Task 1, `Ensure_RejectsReparsePoint_WhenJunctionTargetIsMissing`.
3. Files already in a correct root (after `uninstall` and `install`) stay untouched. Task 1, `Ensure_KeepsContents_WhenRootIsProtected`.
4. `uninstall` without a data folder leaves no empty `%ProgramFiles%\GameOver`. Task 2, manual check.
5. A rejected root names its reason in the exception that reaches the Event Log. Task 1, `CreateHost_ThrowsWithReason_WhenDataRootIsRejected`.

---

### Task 1: Create-or-verify rule

**Files:**
- Modify: `src/windows/GameOver.Windows.Application/Storage/DataRootAction.cs`, `DataRootFacts.cs`, `DataRootPolicy.cs`, `IDataRootProtection.cs`
- Create: `src/windows/GameOver.Windows.Application/Storage/DataRootDefect.cs`, `EnsureDataRootResult.cs`
- Delete: `DataRootOutcome.cs`, `DataRootOutcomeText.cs` in the same folder
- Modify: `src/windows/GameOver.Windows.Infrastructure/Storage/DataRootProtection.cs`, `ProtectedAcl.cs`
- Delete in `.Infrastructure`: `Storage/DataRootSanitizer.cs`, `Storage/LinkSafeDeletion.cs`, `Storage/EntryHandle.cs`, `Storage/Native/FileHandles.cs`, `Security/TokenPrivileges.cs`, `Security/DeveloperMode.cs`
- Modify: `src/windows/GameOver.Windows.Service/Hosting/ServiceStartup.cs`, `StartupReport.cs`
- Test: `DataRootPolicyTests`, new `DataRootDefectTextTests` (replaces `DataRootOutcomeTextTests`), `DataRootProtectionTests`, `ServiceStartupTests`, `StartupReportTests`, `RedirectionGuardTests`; delete `TokenPrivilegesTests`
- Test support: `Links` (drop `CreateHardLink`), `Owners` (keep `SetForeign`, `Sddl`), `TempFolder` (drop `Asides`, dispose with `Directory.Delete(Path, true)`, which removes a junction without following it)

**Interfaces (produces):**

```csharp
public enum DataRootDefect { NotDirectory, ReparsePoint, ForeignOwner, PermissionsChanged }
public sealed record DataRootFacts(bool Exists, bool IsDirectory, bool IsReparsePoint, bool OwnerIsTrusted, bool HasProtectedAcl);
public closed record DataRootAction; // CreateDataRoot, UseDataRoot, RejectDataRoot(DataRootDefect Defect)
public sealed record DataRootCreated;
public sealed record DataRootVerified;
public sealed record DataRootRejectedError(DataRootDefect Defect);
public union EnsureDataRootResult(DataRootCreated, DataRootVerified, DataRootRejectedError);
public interface IDataRootProtection { EnsureDataRootResult Ensure(string dataRoot); }
// extension(DataRootDefect defect): string Describe()
internal sealed record StartupFacts(RedirectionGuardResult RedirectionGuard, EnsureDataRootResult DataRoot);
```

`Describe` texts: `not a directory`, `reparse point`, `foreign owner`, `permissions changed`.

- [ ] **Step 1: Write the unit tests.** `DataRootPolicyTests`, one per row, first match wins: missing gives `CreateDataRoot`; reparse point, not a directory, untrusted owner, and unprotected ACL give `RejectDataRoot` with the matching defect; all correct gives `UseDataRoot`. `DataRootDefectTextTests`: one case per text above.
- [ ] **Step 2: Write the integration tests** in `DataRootProtectionTests`:
  - Elevated: `Ensure_CreatesRootWithProtectedAcl_WhenRootIsMissing` (keep `AssertProtected`), `Ensure_KeepsParentInheritance_WhenParentIsMissing` (root `parent\data`; `AreAccessRulesProtected` of `parent` is false), `Ensure_KeepsContents_WhenRootIsProtected` (`DataRootVerified`, file text and root SDDL unchanged), `Ensure_RejectsChangedPermissions_WhenRootHasUsersEntry` and `Ensure_RejectsChangedPermissions_WhenInheritanceIsEnabled` (SDDL and file unchanged).
  - Not elevated: `Ensure_RejectsForeignOwner_WhenOwnerIsNotTrusted` (owner set to the current user's SID, which needs no privilege), `Ensure_RejectsNotDirectory_WhenRootIsFile` (file text unchanged), `Ensure_RejectsReparsePoint_WhenRootIsJunction` (target file unchanged), `Ensure_RejectsReparsePoint_WhenJunctionTargetIsMissing`.
- [ ] **Step 3: Update the host tests.** `ServiceStartupTests`: `CreateHost_ThrowsWithReason_WhenDataRootIsRejected` (message `Data root rejected: foreign owner.`; neither `service.lock` nor the logs folder exists), the order test with `DataRootVerified`, and the lock test. `StartupReportTests`: `DataRootCreated` logs Information `Data root created.`; `DataRootVerified` logs nothing; unavailable guard logs its warning. `RedirectionGuardTests`: delete the `Protect_...` cases.
- [ ] **Step 4: Run the new unit tests.** From `src/`: `dotnet test --project tests/unit/GameOver.Windows.UnitTests/GameOver.Windows.UnitTests.csproj`. Expected: the build fails on the missing types.
- [ ] **Step 5: Implement.** Facts: `File.GetAttributes` (does not follow a link; `FileNotFoundException` and `DirectoryNotFoundException` mean missing); read owner and ACL only for a real directory. Create: first the parent with `Directory.CreateDirectory`, then the root with `ProtectedAcl.CreateRootSecurity()`. `ServiceStartup` throws `InvalidOperationException` on a rejected root, before the lock. Delete the files listed above.
- [ ] **Step 6: Run** the unit project and `tests/integration/GameOver.Windows.IntegrationTests/GameOver.Windows.IntegrationTests.csproj`. Expected: no failures; Elevated tests are inconclusive without elevation and must pass in CI.

### Task 2: New path and install script

**Files:**
- Modify: `src/windows/GameOver.Windows.Service/Hosting/ServiceHostPaths.cs`, `deploy/windows/dev-install.cs`
- Test: `src/tests/integration/GameOver.Windows.IntegrationTests/Hosting/ServiceHostPathsTests.cs`

**Interfaces:** consumes `DataRootProtections.Create().Ensure(string)` and `DataRootDefect.Describe()` from Task 1.

- [ ] **Step 1: Write the failing test** `ForMachine_ReturnsDataFolderInProgramFiles_WhenCalledOnWindows`: `DataRoot` equals `Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432")!, "GameOver", "data")`. Run it; expected: it fails with the ProgramData path.
- [ ] **Step 2: Change `ForMachine`** and run the test. Expected: pass.
- [ ] **Step 3: Change `dev-install.cs`.** `DataRoot` is `Root\data`. Remove the RedirectionGuard refusal. `install` prints `Data root created: <path>` or `Data root verified: <path>`; on rejection it throws `ScriptFailure` with `Data root rejected (<reason>): <path>. Check the folder and restore its permissions, or run uninstall --purge and install again.` `uninstall` deletes `service\` and `agent\`, then `Root` only when it is empty; `--purge` deletes `Root`.
- [ ] **Step 4: Check that the script compiles.** From `src/`: `dotnet build ../deploy/windows/dev-install.cs`. Expected: no errors.

### Task 3: Documentation and final checks

**Files:** `docs/architecture/decisions/0030-windows-client-local-storage.md`, `0026-client-update-rollback.md`, `docs/architecture/overview.md` (6.5 and the update section), `docs/architecture/security-and-privacy.md`, `docs/operations/local-development.md`, `docs/backlog/epics/E06-windows-service.md`, `E12-distribution.md`, `docs/backlog/README.md`, `.agents/rules/windows-client.md`, `.agents/rules/tests.md`

- [ ] **Step 1: Rewrite ADR-0030** as the spec's Documentation section says. Alternatives gain the four locations from the spec with their reasons and the Elastic Agent and osquery links. Do not mention files under `docs/superpowers/`.
- [ ] **Step 2: Update the other files** to the new path and rule. In E12: the MSI keeps `data` on upgrade and uninstall, and checks that a Windows feature update keeps it. In E06: story criterion and notes, and new story `E06-F01-S04 Connect to the service control manager before initialization` (Todo, M1, depends on E06-F05-S01) with the criteria: the service reports to the SCM before the data root rule, lock, and host build run; a failure in any of them ends with a non-zero exit code and is restarted by the recovery actions (manual check). Add it to the order in `README.md`.
- [ ] **Step 3: Search for leftovers.** `git grep -n -E "ProgramData|GameOver\.removed|DeveloperMode|LinkSafeDeletion|TokenPrivileges" -- . ":!docs/superpowers"`. Expected: only text that explains why `%ProgramData%` was rejected.
- [ ] **Step 4: Run the checks** from `src/`: `dotnet build windows.slnf`, `dotnet build linux.slnf`, `dotnet test --solution windows.slnf`, the ArchitectureTests and QualityTests projects, `dotnet csharpier check .`. Expected: no warnings or failures.
- [ ] **Step 5: Manual checks 10 and 11 of the spec** need an elevated terminal and a standard account; the owner runs them. Report them as open until then.

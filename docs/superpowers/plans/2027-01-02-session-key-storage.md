# Session Key Storage in Files or Key Vault Implementation Plan

Story: E01-F05-S08

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

Communication: branch `comm/e01-f05-s08` (local channel, never pushed; found by every session in this clone or its worktrees), file `communication.md`, script `.agents/scripts/story-comm.sh`

**Goal:** The panel host stores its session keys in files or in Azure Key Vault, chosen with `SessionKeys:Storage`.

**Architecture:** One `IXmlRepository` registration creates the repository of the configured storage: the existing `KeyVaultKeyRepository` or the new `FileKeyRepository`, which derives from the framework's `FileSystemXmlRepository`. A hosted service checks at the start that the folder can be written.

**Tech Stack:** .NET 11, C# 15, ASP.NET Core Data Protection, NUnit, Shouldly, NSubstitute, Docker Compose.

**Spec:** `docs/superpowers/specs/2027-01-02-session-key-storage-design.md`

## Global Constraints

- The branch `feat/e01-f05-s08-session-keys-without-key-vault` is checked out in the worktree `E:\Repository\game-over-worktrees\E01-F05-S08`. Work there: git does not allow the same branch in a second worktree.
- Run every `dotnet` command from `src/`. `SessionKeyStorageTests` needs Docker.
- Read `.agents/rules/csharp.md`, `csharp-style.md`, `tests.md`, `web.md`, and `deploy.md` (Task 3) before editing.
- No new package, and no Azure package is removed.
- `KeyVaultKeyRepository`, `SessionKeyStartup`, `SessionKeyProbe`, `SessionKeysHealthCheck`, and `RetryingTicketFormat` do not change.
- An empty setting counts as unset.
- Only `HOST/SessionKeys/KeyFolder.cs` calls the file system. `Brushka.ArchitectureTests` searches the source text, so `new DirectoryInfo(...)`, `Directory.Exists`, and also the inherited property in `Directory.FullName` fail it in every other file of the host.
- No key material in any log.
- No em-dashes; Markdown paragraphs are not hard-wrapped.

Short names: `HOST` = `src/web/host/Brushka.Web.Host`, `UNIT` = `src/tests/unit/Brushka.Web.Host.UnitTests`, `INT` = `src/tests/integration/Brushka.Web.Host.IntegrationTests`.

Test commands, `<Class>` narrows to one class:

- Unit: `dotnet test --project tests/unit/Brushka.Web.Host.UnitTests/Brushka.Web.Host.UnitTests.csproj --filter "FullyQualifiedName~<Class>"`
- Integration: `dotnet test --project tests/integration/Brushka.Web.Host.IntegrationTests/Brushka.Web.Host.IntegrationTests.csproj --filter "FullyQualifiedName~<Class>"`

## Review Focus

- The value of `SessionKeys:Storage` is mistyped (`Fils`): the host does not start, and the message names the setting (Task 1).
- The folder disappears while the host runs: the next read is an error and the folder is not created again. `DirectoryInfo.Exists` is cached, so a check through it can miss this (Task 2, `GetAllElements_Throws_WhenFolderDisappears`).
- Two hosts use the same folder, as during a deployment: a session of the first works on the second (Task 2).
- A file of a write check is left behind after a crash: it is not read as a key (Task 2).
- Compose passes an unset variable as an empty string: it counts as unset (Task 1).

---

### Task 1: Choose the storage by a setting

**Files:**
- Create: `HOST/Configuration/SessionKeyStorage.cs`
- Modify: `HOST/Configuration/SessionKeysOptions.cs`, `HOST/Configuration/SessionKeysOptionsValidator.cs`, `HOST/Bootstrap/SessionKeysBootstrap.cs`
- Test: `UNIT/Configuration/SessionKeysOptionsValidatorTests.cs`, `INT/ConfigurationTests.cs`, `INT/PanelHostFactory.cs`

**Interfaces:**
- Produces: `internal enum SessionKeyStorage { Files, KeyVault }`; `SessionKeysOptions` with `SessionKeyStorage? Storage`, `string? Directory`, `string? VaultUri`, `string? ManagedIdentityClientId` (all `init`; `UsesKeyVault` is removed).

- [ ] **Step 1: Write the failing validator tests.** Rewrite `SessionKeysOptionsValidatorTests`. The helper becomes `Validate(string environmentName, SessionKeysOptions options)`. Keep `AssertFails`: exactly one failure, which starts with the key. `Folder` is `Path.GetTempPath()`, because an absolute path differs per platform. Every case runs in `Production` and `Development` unless the table says otherwise:

| Test | Options | Result |
|---|---|---|
| `Validate_Succeeds_WhenFilesHaveAbsoluteFolder` | `Files`, `Folder`; vault settings `null` and `""` | success |
| `Validate_Succeeds_WhenKeyVaultIsComplete` | `KeyVault`, vault, client ID; directory `null` and `""` | success |
| `Validate_Succeeds_WhenNothingIsSetInDevelopment` | no storage, the others `null` and `""`, `Development` only | success |
| `Validate_Fails_WhenStorageIsMissingOutsideDevelopment` | the same in `Production` and `Testing` | `SessionKeys:Storage` |
| `Validate_Fails_WhenOtherSettingHasNoStorage` | no storage and one of directory, vault, client ID | `SessionKeys:Storage` |
| `Validate_Fails_WhenStorageIsUndefined` | `(SessionKeyStorage)5` | `SessionKeys:Storage` |
| `Validate_Fails_WhenFolderIsNotAbsolute` | `Files`; directory `null`, `""`, `" "`, `keys`, `./keys` | `SessionKeys:Directory` |
| `Validate_Fails_WhenFilesHaveVaultUri` | `Files`, `Folder`, vault | `SessionKeys:VaultUri` |
| `Validate_Fails_WhenFilesHaveClientId` | `Files`, `Folder`, client ID | `SessionKeys:ManagedIdentityClientId` |
| `Validate_Fails_WhenKeyVaultHasFolder` | `KeyVault`, vault, client ID, `Folder` | `SessionKeys:Directory` |
| `Validate_Fails_WhenVaultUriIsNotAnHttpsOrigin` | as today plus vault `null` and `""`, with `KeyVault` | `SessionKeys:VaultUri` |
| `Validate_Fails_WhenClientIdIsNotAGuid` | as today, with `KeyVault` | `SessionKeys:ManagedIdentityClientId` |

- [ ] **Step 2: Write the failing startup tests.** In `ConfigurationTests`, the case `SessionKeys:VaultUri` of `Start_Throws_WhenSettingIsMissing` becomes `SessionKeys:Storage`. In the default settings of `PanelHostFactory`, add `["SessionKeys:Storage"] = "KeyVault"`. `omit: "SessionKeys:Storage"` leaves the vault settings in place, and the message names `SessionKeys:Storage` in both cases. Add:

```csharp
[Test]
public async Task Start_Throws_WhenStorageIsUnknown()
{
    // Arrange
    var settings = new Dictionary<string, string?> { ["SessionKeys:Storage"] = "Fils" };
    await using var factory = new PanelHostFactory(settings);

    // Act and Assert
    var exception = Should.Throw<InvalidOperationException>(() => factory.CreateClient());
    exception.Message.ShouldContain("SessionKeys:Storage");
}
```

- [ ] **Step 3: Run both classes.** Expected: the build fails because `SessionKeyStorage` does not exist.

- [ ] **Step 4: Implement the enum, options, and validator.** One failure per call, the first rule that applies in this order: storage missing, storage undefined, settings of the other storage, settings of the chosen storage. Use `Path.IsPathFullyQualified` for the folder. Split by storage into private methods.

- [ ] **Step 5: Switch the registration.** In `SessionKeysBootstrap`, `KeyManagementOptions.XmlRepository` is set from `IXmlRepository` when `Storage` is not `null`. `IXmlRepository` is registered with a factory method `CreateRepository(IServiceProvider)` that switches over `Storage`; in this task only `KeyVault` has an arm of its own, and the default arm throws `UnreachableException`. Resolve `SecretClient` only inside the `KeyVault` arm, because it cannot be created without a vault.

- [ ] **Step 6: Run** `SessionKeysOptionsValidatorTests`, `ConfigurationTests`, `SessionKeyStorageTests`, `UnavailableVaultTests`. Expected: PASS.

### Task 2: Keys in files

**Files:**
- Create: `HOST/SessionKeys/FileKeyRepository.cs`, `HOST/SessionKeys/IKeyFolder.cs`, `HOST/SessionKeys/KeyFolder.cs`, `HOST/SessionKeys/KeyFolderStartup.cs`
- Modify: `HOST/Bootstrap/SessionKeysBootstrap.cs`, `INT/PanelHostFactory.cs`, `INT/PanelTestHost.cs`, `.agents/rules/tests.md`, `src/tests/fitness/Brushka.ArchitectureTests/Code/CodeRules.InfrastructureCalls.cs`, `docs/architecture/decisions/0014-clean-architecture-modules.md`
- Test: `UNIT/SessionKeys/FileKeyRepositoryTests.cs`, `UNIT/SessionKeys/KeyFolderTests.cs`, `UNIT/SessionKeys/KeyFolderStartupTests.cs`, `INT/SessionKeys/FileKeyStorageTests.cs`, `src/tests/fitness/Brushka.ArchitectureTests/Code/InfrastructureCallRulesTests.cs`

**Interfaces:**
- Consumes: `SessionKeysOptions`, `SessionKeyStorage` (Task 1).
- Produces:
  - `internal sealed class FileKeyRepository : FileSystemXmlRepository`, constructor `(IKeyFolder folder, ILoggerFactory loggerFactory)`, which passes `folder.Location` to the base class.
  - `internal interface IKeyFolder { DirectoryInfo Location { get; } bool Exists(); Task CheckWritable(CancellationToken cancellationToken); }`, implemented by `KeyFolder(IOptions<SessionKeysOptions> options)`. The constructor does not fail without a folder, because `KeyFolderStartup` gets the port with every storage.
  - `internal sealed class KeyFolderStartup : IHostedService`, constructor `(IKeyFolder folder, IOptions<SessionKeysOptions> options)`.
  - `PanelHostFactory(..., string? keyFolder = null)` and `PanelTestHost.Start(..., string? keyFolder = null)`.

- [ ] **Step 1: Write the failing repository tests.** `FileKeyRepositoryTests` uses a temporary folder per test (`Directory.CreateTempSubdirectory("brushka-session-keys-")`, deleted in `TearDown`), the real `KeyFolder` (`Options.Create`), and a `LoggerFactory` with a `FakeLoggerProvider`. "Warning" means a Warning record of the category of `FileKeyRepository`:

| Test | Assertion |
|---|---|
| `GetAllElements_ReturnsStoredKey_WhenFolderHasKey` | `StoreElement(key, "key-1")`, then one element equal to `key` (`XNode.DeepEquals`), no Warning |
| `GetAllElements_LogsWarning_WhenFolderIsEmpty` | no elements, exactly one Warning, whose message contains the folder's path |
| `GetAllElements_ReturnsNothing_WhenOnlyOtherFilesExist` | a file `write-check-1.tmp` exists; no elements |
| `GetAllElements_Throws_WhenFolderIsMissing` | `DirectoryNotFoundException` whose message contains the path; the folder still does not exist |
| `GetAllElements_Throws_WhenFolderDisappears` | read once, delete the folder, read again: `DirectoryNotFoundException`; the folder still does not exist |
| `GetAllElements_Throws_WhenKeyFileIsLocked` | `key-1.xml` is held open with `FileShare.None`: `IOException` |
| `GetAllElements_Throws_WhenKeyFileIsCutOff` | `key-1.xml` holds `<key id="1"><value>`: `XmlException` |

- [ ] **Step 2: Run `FileKeyRepositoryTests`.** Expected: the build fails because the types do not exist.

- [ ] **Step 3: Implement `IKeyFolder`, `KeyFolder`, and `FileKeyRepository`.** `Exists` asks the file system at every call (static `Directory.Exists`). `CheckWritable` follows in Step 7 and throws `NotImplementedException` until then. `FileKeyRepository` overrides only `GetAllElements` and calls `Exists` before the base method, which would create the folder. Warning text: `"The session key folder {Folder} has no keys. The host creates a new key, and every parent has to sign in again."`

- [ ] **Step 4: Run `FileKeyRepositoryTests`.** Expected: PASS.

- [ ] **Step 5: Write the failing tests of the write check.**

`KeyFolderTests`, with a temporary folder:

| Test | Assertion |
|---|---|
| `CheckWritable_LeavesNoFile_WhenFolderIsWritable` | the folder is empty afterwards |
| `CheckWritable_Throws_WhenFolderIsMissing` | `DirectoryNotFoundException`; the folder still does not exist |
| `CheckWritable_Throws_WhenFolderIsReadOnly` | folder mode `UserRead` and `UserExecute`: `UnauthorizedAccessException`. The test has `[Platform(Exclude = "Win")]` and `[UnsupportedOSPlatform("windows")]` (for CA1416). `TearDown` must be able to delete the folder, so the test restores the mode in a `finally` |

`KeyFolderStartupTests`, with a substituted `IKeyFolder`:

| Test | Assertion |
|---|---|
| `StartAsync_ChecksFolder_WhenKeysAreInFiles` | one call of `CheckWritable` |
| `StartAsync_SkipsFolder_WhenKeysAreNotInFiles` | cases `KeyVault` and `null`: no call |
| `StartAsync_Throws_WhenFolderIsNotWritable` | the `UnauthorizedAccessException` of `CheckWritable` reaches the caller |

- [ ] **Step 6: Run both classes.** Expected: the build fails because `KeyFolderStartup` does not exist.

- [ ] **Step 7: Implement `KeyFolder.CheckWritable` and `KeyFolderStartup`.** `CheckWritable` creates `write-check-<new GUID>.tmp` in `SessionKeys:Directory` with `FileMode.CreateNew` and `FileOptions.DeleteOnClose | FileOptions.Asynchronous`, writes one byte (an empty file would not notice a full disk), and flushes it. It catches nothing.

- [ ] **Step 8: Run both classes.** Expected: PASS (on Windows the read-only case is skipped).

- [ ] **Step 9: Write the failing integration tests.** First extend the test hosts. With `keyFolder`, `PanelHostFactory` adds these settings after all others and does not replace the key storage in `ConfigureSessionKeys`: `SessionKeys:Storage=Files`, `SessionKeys:Directory=<keyFolder>`, `SessionKeys:VaultUri` and `SessionKeys:ManagedIdentityClientId` empty. `PanelTestHost.Start` passes `keyFolder` on.

`FileKeyStorageTests`, with a temporary folder per test. Tests with a failed start use `PanelHostFactory` with a `FakeLogCollector` of their own, as `UnavailableVaultTests` does. "Key files" are the `*.xml` files in the folder:

| Test | Assertion |
|---|---|
| `Start_StoresKey_WhenFolderIsEmpty` | one key file |
| `Start_Throws_WhenFolderIsMissing` | `DirectoryNotFoundException`; the folder still does not exist |
| `Start_Throws_WhenKeyCannotBeRead` | start, stop, lock the key file with `FileShare.None`, start again: `CryptographicException`; still one key file |
| `GetUser_KeepsSession_WhenHostRestarts` | `AssertSignedIn` with the cookies of the first host; one key file |
| `GetUser_KeepsSession_WhenSecondHostUsesFolder` | the first host still runs; its cookies pass `AssertSignedIn` on the second; one key file |
| `GetUser_EndsSession_WhenKeysWereDeleted` | sign in, stop, delete the key files, start: `GET /auth/user` answers `401`; one key file |
| `SignIn_LogsNoKeyMaterial_WhenKeysAreInFiles` | `LogCapture.AssertContainsNone` with `KeyXml.SecretValues` of every key file, and `AssertLogsArePrivate(browser)` |
| `Start_LogsNoKeyMaterial_WhenKeyFileIsCutOff` | the file holds `<key id="<GUID>" version="1"><value>YnJva2VuLWtleS1tYXRlcmlhbA==`: `CryptographicException`, and no log record contains the value |

- [ ] **Step 10: Run `FileKeyStorageTests`.** Expected: FAIL, because `Files` has no arm in `CreateRepository` yet.

- [ ] **Step 11: Register.** Add the `Files` arm to `CreateRepository`, `IKeyFolder` as a singleton, and `KeyFolderStartup` as a hosted service before `SessionKeyStartup`.

- [ ] **Step 12: Exempt the adapter.** In `InfrastructureCallRulesTests`, add `web/host/Brushka.Web.Host/SessionKeys/KeyFolder.cs` with `File.Delete(path);` to the allowed cases, and a test that the same line in `web/host/Brushka.Web.Host/SessionKeys/FileKeyRepository.cs` is reported. Run `dotnet test --project tests/fitness/Brushka.ArchitectureTests/Brushka.ArchitectureTests.csproj`: the allowed case and the scan of the real code fail, and the scan names only `KeyFolder.cs`. Then add the path as a third named adapter to `CodeRules.InfrastructureCalls.cs`, with the reason in a comment like the other two, and to the Enforcement list of ADR-0014 (owner decision of 2027-01-02: the panel host has no `Infrastructure` project, and a new project for one class would be too much; every other file of the host stays under the rule). Run it again. Expected: PASS.

- [ ] **Step 13: Run all unit and integration tests of the host** (the commands above without `--filter`), then `dotnet test --project tests/fitness/Brushka.Web.ArchitectureTests/Brushka.Web.ArchitectureTests.csproj`. Expected: PASS.

- [ ] **Step 14: Update `.agents/rules/tests.md`,** section "Panel host tests": the parameter `keyFolder` of both hosts (stores the keys in files there). The sentence "Without `vault` ... both hosts replace the key storage" becomes "Without `vault` or `keyFolder`".

### Task 3: Dev stack, documentation, and manual check

**Files:**
- Modify: `deploy/compose/docker-compose.dev.yml`, `docs/operations/server-development.md`, `docs/architecture/decisions/0016-web-panel-bff.md`, `docs/architecture/decisions/0035-docker-compose-servers.md`, `docs/architecture/overview.md`, `docs/architecture/security-and-privacy.md`, `docs/architecture/deployment.md`, `.agents/rules/deploy.md`, `docs/backlog/README.md`, `docs/backlog/epics/E01-platform.md`, `docs/backlog/epics/E09-web-panel.md`

**Interfaces:**
- Consumes: the settings of Task 1 and the behavior of Task 2.

- [ ] **Step 1: Compose.** The service `web` gets `SessionKeys__Storage: Files` and `SessionKeys__Directory: /home/app/.aspnet/DataProtection-Keys`. The volume and the Dockerfile do not change.

- [ ] **Step 2: `server-development.md`.** Settings table: rows for `SessionKeys__Storage` (`Files` or `KeyVault`, required outside `Development`; unset in `Development` means the user profile) and `SessionKeys__Directory` (absolute path of an existing folder, required with `Files`, refused otherwise). The two vault rows say "only with `KeyVault`". The row of the service `web` in the table of the dev environment says that it keeps its session keys as files in the volume `web-session-keys` (`SessionKeys__Storage=Files`, as on a server). The emergency step has one list per storage. For files:
  1. Stop and remove every `web` container of the environment, because a running one keeps the keys in memory. In the dev stack: `docker compose -f deploy/compose/docker-compose.dev.yml --profile web rm --stop --force web`.
  2. Delete the volume with the keys: `docker volume rm brushka-dev_web-session-keys`. On a server the name starts with the name of its compose project.
  3. Start `web` again: `docker compose -f deploy/compose/docker-compose.dev.yml --profile web up -d --wait web`. It creates a new key and logs a Warning.

  For Key Vault: the two steps of today. The closing paragraph about the refresh tokens stays for both.

- [ ] **Step 3: ADR-0016,** as listed in the spec, "Documentation to change". Write the new state only, and delete the section "Update 2027-01-02". Record: both storages and the setting, the owner's decision and its reason (an expected return to Azure), keys not encrypted with the reason and the link from the spec, the missing folder, the empty folder, the write check, that changing the storage ends all sessions, that the volume is not in the backups, and the rejected options (files only; a certificate on the same server; a Key Vault used from a server outside Azure, with the reason of today). The exception for Azure code in the folder `SessionKeys` stays; its reason now names the expected return. Point every link to the removed section to `#session-keys`; `git grep update-2027-01-02-session-keys` outside `docs/superpowers` finds nothing.

- [ ] **Step 4: The other architecture documents and `deploy.md`.** ADR-0035, `overview.md` section 2, `security-and-privacy.md` section 6, `deployment.md` section 1, and `deploy.md` describe this state: the servers keep the keys in files in a volume that only `web` mounts, not encrypted; Key Vault is an optional storage that no environment uses, so nothing requires Azure. `security-and-privacy.md` also says who can read the files and that the keys alone open no account. No sentence with "until E01-F05-S08" is left: `git grep -n "E01-F05-S08" -- docs/architecture .agents` finds no such sentence.

- [ ] **Step 5: Check by hand.** The stack is shared by all worktrees: tell the owner when it is in use, and never delete another volume. Every compose command needs `--env-file E:\Repository\brushka\deploy\compose\.env`.
  1. `docker compose -f deploy/compose/docker-compose.dev.yml --profile web up -d --wait --build`, then sign in to the panel at `http://localhost:5090`.
  2. `docker run --rm -v brushka-dev_web-session-keys:/keys:ro postgres:18-alpine@sha256:0115267ab5a509022df9319c77be365cef335adb71556c75f60f5360ee247e71 ls -ln /keys`. Expected: every `key-*.xml` has the mode `-rw-------` and the owner `1654`. Files that an earlier image wrote count too.
  3. `docker compose ... --profile web restart web`. Expected: reloading the panel keeps the session.
  4. The emergency step as documented. Expected: the panel shows the welcome page, and the log of `web` has the Warning once.

- [ ] **Step 6: Backlog.** E01-F05-S08: title "Session keys in files or Key Vault", the criterion about the Azure packages replaced by "The storage is chosen with `SessionKeys:Storage` (`Files` or `KeyVault`), required outside `Development`, and Key Vault keeps working (tests)", the first criterion replaced by "With `Files` the keys are files in the folder `SessionKeys:Directory`. The host does not start without this setting or when the folder is missing or cannot be read or written (tests)", status `Done`, notes with the decisions that are not in ADR-0016 and the results of Step 5. Its sentence about the encryption decision is replaced by the result. `docs/backlog/README.md`: the same title. E09-F11-S02: a real Key Vault is not verified, and that matters only when an environment uses it. E01-F05-S04, notes: set `SessionKeys__Storage` and `SessionKeys__Directory` and mount the volume; a container with a read-only file system needs a writable `/tmp`, because ASP.NET Core creates a key file there first; with a read-only file system a forgotten volume stops the start, otherwise the host starts with an empty folder and a Warning.

- [ ] **Step 7: Definition of done** (`.agents/workflow.md`), from `src/`: `dotnet csharpier check .`, `dotnet build web.slnf`, `dotnet test --solution web.slnf`, `dotnet test --project tests/fitness/Brushka.ArchitectureTests/Brushka.ArchitectureTests.csproj` (not part of `web.slnf`), and `dotnet test --project tests/fitness/Brushka.QualityTests/Brushka.QualityTests.csproj`. Expected: all pass, without warnings.

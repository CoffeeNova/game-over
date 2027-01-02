# Session key storage in files or Key Vault: design

Story: E01-F05-S08
Communication: comm/e01-f05-s08 (local channel in this clone: the developer works on the same PC, in this clone or one of its worktrees)

## Intent

The panel host encrypts the session cookie of a parent with its session keys. Outside `Development` it starts only with Azure Key Vault, which the servers of ADR-0035 do not have. The host gets a second storage, files in a folder, and a setting chooses between the two. Key Vault stays in the code, because the owner expects to return to Azure and wants the keys to be there then.

Goals:
- The host runs on a plain Linux server with Docker, and a restart signs nobody out.
- A problem with the storage is visible at the start. It never looks like parents who were signed out for no reason.
- Moving to Azure changes settings, not code.

Non-goals: moving keys from one storage to the other (after a switch every parent signs in again), encryption of the key files, the server's compose file (E01-F05-S03, E01-F05-S04), a check against a real Key Vault.

## Current state

- `Bootstrap/SessionKeysBootstrap` registers `KeyVaultKeyRepository` as the `IXmlRepository` of ASP.NET Core Data Protection when `SessionKeys:VaultUri` is set. Without it the framework's default applies (user profile), allowed only in `Development`.
- `SessionKeyStartup` encrypts a test value at the start, and a failure stops the host. `SessionKeysHealthCheck` does the same for `/health/ready`.
- The dev compose mounts the volume `web-session-keys` at `/home/app/.aspnet/DataProtection-Keys`. The image creates that folder with the app user as owner.

Facts about the framework, read in the [source of release 11.0](https://github.com/dotnet/aspnetcore/tree/release/11.0/src/DataProtection/DataProtection/src):

- `FileSystemXmlRepository` stores one XML file per key. Any file that cannot be read or parsed fails the whole read. `GetAllElements` and `StoreElement` are virtual.
- It creates a missing folder without an error. An empty result makes the framework create a new key.
- On Linux it creates a file with `Path.GetTempFileName()` first, so storing a key needs a writable temp folder.
- The framework loads the keys in a hosted service of its own, which runs before ours and only logs a failure.
- The existing test value shows only that a usable key exists. With a valid key in a read-only folder the host starts, and the error appears when the next key is due, after almost three months.

## Approaches

| Approach | Trade-off | Outcome |
|---|---|---|
| A. Two storages, chosen with the setting `SessionKeys:Storage` | A return to Azure is a change of settings. The Azure packages stay in the image and need updates, and the emulator stays in the tests | Chosen by the owner |
| B. Files only, the Key Vault code is removed (the original story) | Less code and fewer packages. A return to Azure means restoring the code from git history | Rejected by the owner |
| C. The storage follows from which settings are present | One setting less, but a mistyped name could choose another storage without a message | Rejected (designer) |

## Decisions

Owner decisions of 2027-01-02:

| Decision | Reason |
|---|---|
| Both storages stay, chosen by configuration | The owner expects to return to Azure and wants the keys in Key Vault then |
| The key files are not encrypted. Protection is the access rights: only `web` mounts the volume, and only the app user and root can read the files | The keys alone open no account: the tokens are in the cookies, and the API refuses forged tokens. Root on the server gets every secret anyway, and a certificate would be on the same disk. Microsoft [recommends encryption at rest](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/implementation/key-encryption-at-rest) for production, so the ADR gives this reason. Encryption of the whole disk is decided in E01-F05-S10 and would protect the database too |
| `KeyFolder.cs` is exempt from the architecture test against direct infrastructure calls, by its exact path | The panel host has no `Infrastructure` project, and a new project for one class would be too much. ADR-0014 already has two such exemptions. All file calls of this story are in that one adapter |

Designer decisions, for the owner to check:

| Decision | Reason |
|---|---|
| `SessionKeys:Storage` is `Files` or `KeyVault`, required outside `Development`. Unset in `Development` keeps the framework's default | No hidden choice on a server, no setup on a developer machine |
| Settings of the other storage are refused: `Directory` with `KeyVault`, `VaultUri` or `ManagedIdentityClientId` with `Files`, any of them without `Storage`. An empty value counts as unset | A leftover setting would otherwise hide a mistake |
| `SessionKeys:Directory` must be an absolute path | A relative one depends on the working directory |
| A missing folder is an error, at the start and at every later read. The host never creates it | A typing error would create an empty folder, a new key, and a sign-out of every parent |
| At the start the host writes a small file into the folder and deletes it. A failure stops the host | Finds a read-only folder or a full disk now instead of at the next rotation |
| An empty folder is allowed and logged as a Warning that names the folder and says that every parent has to sign in again | It is the normal first start and the state after the emergency step. The host cannot tell it from a forgotten volume |
| A file that is well-formed XML but not a usable key behaves as today with Key Vault: the framework logs an error and uses another key or creates one | It is logged, so not silent. The story asks for the behavior of Key Vault |
| The dev compose uses `Files` with the path of today | The image runs the code that the servers run, and existing local sessions survive |

No new dependency, no new kind of data about children, no hosting cost. ADR-0016 and ADR-0014 change (approved by the owner with the decisions above).

## Design

All in `src/web/host/Brushka.Web.Host`:

- `Configuration/SessionKeyStorage`: enum `Files`, `KeyVault`.
- `Configuration/SessionKeysOptions`: `Storage` (nullable), `Directory`, `VaultUri`, `ManagedIdentityClientId`. `UsesKeyVault` goes away. The validator checks the rules above and names the wrong key. A number that is not a member of the enum is refused.
- `SessionKeys/FileKeyRepository`: derives from `FileSystemXmlRepository` and overrides `GetAllElements`: throws `DirectoryNotFoundException` for a missing folder, logs the Warning for an empty result, otherwise returns what the base class read.
- `SessionKeys/IKeyFolder`, `KeyFolder`: port and adapter for every file call: the location of the folder, whether it exists, and the write check. The file of the write check does not end with `.xml`, so the framework never reads it.
- `SessionKeys/KeyFolderStartup`: hosted service that runs the write check, only with `Files`. It is registered before `SessionKeyStartup`, so a missing folder is reported by its path.
- `Bootstrap/SessionKeysBootstrap`: one `IXmlRepository` registration that creates the repository for the configured storage. `KeyManagementOptions.XmlRepository` is set when `Storage` is set.
- `KeyVaultKeyRepository`, `SessionKeyStartup`, `SessionKeyProbe`, `SessionKeysHealthCheck`, and `RetryingTicketFormat` do not change.

## Acceptance criteria and tests

The criterion "the Azure packages, settings, and emulator are removed" is replaced by "the storage is chosen with `SessionKeys:Storage`, and Key Vault keeps working".

| # | Criterion | Test | Level |
|---|---|---|---|
| 1 | The setting is required outside `Development`; every rule for combinations, the absolute path, and an undefined enum value | `SessionKeysOptionsValidatorTests` | Unit |
| 2 | The host does not start without `SessionKeys:Storage` | `ConfigurationTests` (case replaces `SessionKeys:VaultUri`) | Integration, wiring of the startup validation |
| 3 | A missing folder is an error and is not created | `FileKeyRepositoryTests` | Unit |
| 4 | An empty folder gives no keys and one Warning; a folder with a key gives the key and no Warning | `FileKeyRepositoryTests` | Unit |
| 5 | A file that cannot be read (locked) or parsed (cut off) is an error | `FileKeyRepositoryTests` | Unit |
| 6 | The write check leaves no file behind, fails for a folder that cannot be written, and does nothing with `KeyVault` or without a storage | `KeyFolderTests`, `KeyFolderStartupTests`. The read-only folder uses Unix file modes, so that case is skipped on Windows and runs in CI | Unit |
| 7 | The host does not start with a missing folder, and the folder still does not exist | `FileKeyStorageTests` | Integration, order of the hosted services |
| 8 | The host does not start when a stored key cannot be read, and no new key file appears | `FileKeyStorageTests` | Integration |
| 9 | The first start stores one key; a restart keeps the session and the number of keys | `FileKeyStorageTests` | Integration |
| 10 | After the emergency step (empty folder, new start) the old cookie answers `401` | `FileKeyStorageTests` | Integration |
| 11 | No key material in the logs: normal sign-in, cut-off key file | `FileKeyStorageTests` | Integration |
| 12 | Key Vault keeps working | Existing `SessionKeyStorageTests`, `UnavailableVaultTests`, `KeyVaultKeyRepositoryTests` stay green with `Storage` set | Existing |

Cross-family tests do not apply: the keys belong to the host and not to a family.

Checked by hand with the dev compose, because only the image shows it: the stored file belongs to the app user and only that user can read it, a restart keeps the session, and the emergency step works as written. The result goes into the story's notes.

## Documentation to change

- ADR-0016: libraries, section "Session keys" (both storages, the settings, no encryption and why, missing and empty folder, the write check), "When Key Vault is unavailable" becomes "When the storage is unavailable", the update section of 2027-01-02 is merged into it and removed, last consequence about Key Vault. Key Vault stays an optional storage and the exception for Azure code in the folder `SessionKeys` stays. Every link to the removed section points to `#session-keys`.
- ADR-0014, Enforcement: the third exempt adapter.
- ADR-0035, `overview.md` section 2, `security-and-privacy.md` section 6, `deployment.md` section 1: the state after this story.
- `server-development.md`: the settings table, the service `web`, and the emergency step for both storages. With files: stop and remove every `web` container, because a running one keeps the keys in memory, delete the volume, start `web`. With Key Vault: as today.
- `.agents/rules/deploy.md` (the sentence "Until E01-F05-S08"), `.agents/rules/tests.md` (test helpers).
- Backlog: E01-F05-S08 (title, criteria, status, notes), `docs/backlog/README.md`, E09-F11-S02 note about a real Key Vault. Notes for E01-F05-S04: set `SessionKeys__Storage` and `SessionKeys__Directory`, mount the volume, and give a container with a read-only file system a writable `/tmp`, because storing a key needs it. A read-only file system also turns a forgotten volume into a failed start.

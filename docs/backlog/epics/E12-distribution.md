# E12 Client distribution and updates

Goal: parents install the client easily, and it updates itself safely from the first release.

Architecture: [overview](../../architecture/overview.md) section 8.6, [cost model](../../architecture/cost-model.md) section 5.

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E12-F01 | MSI installer | WiX installer for service and agent, admin-only install, uninstall reporting, upgrade support, license text included. Only standard MSI tables; no WiX custom action DLLs or runtime binaries in the MSI (ADR-0011) | MVP | Must | E06-F01, E07-F01 |
| E12-F02 | Code signing | Self-signed publisher certificate, signing in CI, list of trusted signer identities in the service and updater (not a single pinned thumbprint), key handling procedure | MVP | Must | E12-F01, E01-F04 |
| E12-F03 | Signed update manifest | Ed25519 release key, manifest generation and signing in CI, publish on our own domain (host decided in this feature, ADR-0018) | MVP | Must | E12-F02 |
| E12-F04 | Updater | Poll and nudge, verify manifest, hash and signer, silent MSI install as SYSTEM, no downgrade by manifest, keep the previous MSI and a database copy, health check after install, automatic local rollback and no retry of the failed version, `ClientUpdateRolledBack` event ([ADR-0026](../../architecture/decisions/0026-client-update-rollback.md)) | MVP | Must | E12-F03, E06-F06 |
| E12-F05 | Download page and onboarding guide | Download page, install guide including the SmartScreen warning, setting children up as standard Windows users, firmware password and BitLocker advice | MVP | Must | E12-F01 |
| E12-F06 | Public code signing | Trusted certificate before public launch. Candidate: SignPath Foundation, requires an open-source decision by the owner (see cost model section 5) | Public | Must | E12-F02 |

Notes: the MSI (E12-F01) creates or checks the data root `%ProgramFiles%\GameOver\data\` with the same code the service uses (`GameOver.Windows.Infrastructure`, [ADR-0030](../../architecture/decisions/0030-windows-client-local-storage.md)), keeps it on upgrade and uninstall, and checks on a test PC that a Windows feature update keeps it.

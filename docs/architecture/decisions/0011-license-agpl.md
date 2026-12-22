# ADR-0011: License AGPL-3.0

Status: Accepted

## Context

The repository is public. The owner wants to prevent closed commercial clones. The project must stay OSI-licensed to remain eligible for free code signing (SignPath Foundation, see [cost-model.md](../cost-model.md) section 5), which also forbids commercial dual licensing.

## Decision

- The project is licensed under **AGPL-3.0-or-later** (OSI-approved: [opensource.org](https://opensource.org/license/agpl-v3)).
- Contributions are accepted under the same license (inbound = outbound) with a Developer Certificate of Origin sign-off. No CLA.
- The web panel and the Windows agent show a "Source code" link to the exact commit that is deployed or installed, satisfying section 13 of the [AGPL](https://www.gnu.org/licenses/agpl-3.0.html) (users interacting over a network must be offered the corresponding source).
- The installer includes the license text; every release has a Git tag.

## What AGPL does and does not do

- It does not forbid commercial use. Anyone may sell or host a clone, but must publish their modified source under AGPL to its users, including server-side changes. A closed clone is forbidden.
- Forbidding commercial use entirely would need a non-commercial license, which is not open source (OSI) and would lose SignPath eligibility.
- The name and logo are protected by trademark, not by the license. Registering a trademark is a separate owner decision with its own cost.

## Dependency compatibility

Allowed licenses (compatible with AGPL-3.0 when combined): MIT, BSD-2-Clause, BSD-3-Clause, ISC, blessing, zlib, PostgreSQL, Apache-2.0, MPL-2.0, LGPL-2.1-or-later, LGPL-3.0, GPL-3.0, AGPL-3.0. Per the [FSF license list](https://www.gnu.org/licenses/license-list.html), Apache-2.0 is compatible with GPLv3 (not GPLv2), MPL-2.0 with AGPLv3; the PostgreSQL license is not listed there, it is a permissive BSD-like license ([postgresql.org](https://www.postgresql.org/about/licence/)) and treated as compatible. `blessing` is the SPDX id of the SQLite Blessing ([spdx.org](https://spdx.org/licenses/blessing.html)), a public domain dedication without conditions, compatible with AGPL.

Forbidden in shipped artifacts: GPL-2.0-only, MS-RL, EPL-1.0, SSPL, BSL, Commons Clause, any non-commercial or source-available license. The FSF lists MS-RL as GPL-incompatible.

Core stack (verified 2026-11-29): .NET runtime, ASP.NET Core, EF Core, Avalonia, Mailpit, Testcontainers (MIT); OpenIddict, Caddy (Apache-2.0); Npgsql, Npgsql EF Core provider, PostgreSQL (PostgreSQL license). Avalonia's commercial products (XPF, Plus, Pro, Enterprise) must not be used; the framework itself is MIT ([pricing](https://avaloniaui.net/pricing)).

Code style and test stack (verified 2026-11-30 from NuGet license metadata): NUnit, NUnit3TestAdapter, AutoFixture, AutoFixture.AutoNSubstitute, CSharpier (MIT); Shouldly, NSubstitute (BSD-3-Clause); Riok.Mapperly (Apache-2.0).

Module architecture ([ADR-0014](0014-clean-architecture-modules.md), verified 2026-11-30 from NuGet metadata): Ardalis.Specification, Ardalis.Specification.EntityFrameworkCore, Mediator.Abstractions, Mediator.SourceGenerator (MIT). MediatR 13 and later is not allowed (RPL-1.5 or commercial, [Lucky Penny FAQ](https://luckypennysoftware.com/faq)).

Server skeleton (E01-F01-S02, verified 2026-11-30 from NuGet license metadata): Microsoft.EntityFrameworkCore, Microsoft.Extensions.DependencyInjection, Microsoft.Extensions.Diagnostics.Testing, Microsoft.Extensions.TimeProvider.Testing, Microsoft.AspNetCore.Mvc.Testing, Microsoft.Testing.Platform (via NUnit3TestAdapter), NUnit.Analyzers, Testcontainers.PostgreSql (MIT); Npgsql.EntityFrameworkCore.PostgreSQL (PostgreSQL license). NSubstitute is pinned to 5.3.0 because AutoFixture.AutoNSubstitute 4.18.1 requires a version below 6.

License check (E01-F04-S04, verified 2026-12-03 from NuGet license metadata): nuget-license 4.0.19 (Apache-2.0).

Email sending (E02-F01-S02, verified 2026-12-08 with the CI `nuget-license` command): MailKit 5.0.0 and MimeKit.Core 5.0.0 (MIT).

E2E tests (E02-F02-S01, verified 2026-12-16 with the CI `nuget-license` command): Microsoft.Playwright 1.66.0, Microsoft.Extensions.Configuration.EnvironmentVariables 11.0.0, and Microsoft.Extensions.Configuration.UserSecrets 11.0.0 (MIT).

HTTP resilience (E01-F01-S08, verified 2026-12-23 from NuGet license metadata): Microsoft.Extensions.Http.Resilience and Microsoft.Extensions.Resilience 11.1.0 (MIT); Polly.Core, Polly.Extensions, and Polly.RateLimiting 8.7.0 (BSD-3-Clause), transitive only ([ADR-0025](0025-outbound-http-api-client.md), Package and licenses).

Parent identity provider ([ADR-0024](0024-external-identity-provider.md), verified 2026-12-09 from the `LICENSE` files on GitHub): Zitadel server images (AGPL-3.0), Zitadel Login V2 (`apps/login`, MIT), Traefik as its reverse proxy (MIT). They run as separate containers from upstream images and are not part of our artifacts.

Container images (E01-F04-S05, verified 2026-12-03 from GitHub license metadata): Grype (Apache-2.0), `anchore/scan-action` (MIT), `docker/setup-buildx-action`, `docker/build-push-action`, `docker/login-action` (Apache-2.0); base images `mcr.microsoft.com/dotnet/sdk` and `mcr.microsoft.com/dotnet/aspnet` (.NET under MIT, on Ubuntu packages under their own open-source licenses).

## Shipped data files

Third-party data shipped in an artifact follows the same allowlist. The CI license check reads only NuGet packages, so these files are checked by hand when added or updated.

| File | Source | License |
|---|---|---|
| [`common-passwords.txt`](../../../src/server/modules/identity/GameOver.Identity.Application/Accounts/Passwords/common-passwords.txt), embedded in `GameOver.Identity.Application` | SecLists [`xato-net-10-million-passwords-100000.txt`](https://github.com/danielmiessler/SecLists/blob/66fffe1c4a2cd5318d6dd33259762717e9e2a09a/Passwords/Common-Credentials/xato-net-10-million-passwords-100000.txt) at commit `66fffe1`, filtered to 10,000 entries (E02-F01-S01, verified 2026-12-05) | [MIT](https://github.com/danielmiessler/SecLists/blob/66fffe1c4a2cd5318d6dd33259762717e9e2a09a/LICENSE), Copyright (c) 2018 Daniel Miessler; the notice is in the file header |

## License check

- The CI job `Licenses` (`.github/workflows/ci.yml`) runs the .NET local tool [nuget-license](https://github.com/sensslen/nuget-license) on every NuGet package of `GameOver.slnx`, including transitive packages, test-only packages, analyzers, and source generators (owner decision: every package, so nobody has to judge what ships). A license outside the allowlist fails the pull request. The job summary lists all packages with their licenses. Local command: [local development](../../operations/local-development.md#check-dependency-licenses).
- [`build/license-allowlist.json`](../../../build/license-allowlist.json) holds the allowed licenses above as SPDX identifiers (LGPL-3.0, GPL-3.0, and AGPL-3.0 in their `-only` and `-or-later` forms).
- [`build/license-overrides.json`](../../../build/license-overrides.json) holds exceptions: packages whose license the tool cannot read (no SPDX expression and no readable license file). Each entry pins the exact version, states the license verified by a person, and gives the reason. An upgrade fails the check until the license is verified again. Packages that ship a license file are classified from the file text and need no entry.
- The tool reads only package references (direct and transitive), not the .NET local tools in `.config/dotnet-tools.json`. The license of a new tool is checked by hand when it is added; a tool outside the allowlist goes into Build-only tools below.
- Runtime packs that the SDK fetches as `PackageDownload` are not checked either. Today this is `Microsoft.NETCore.App.Runtime.Mono.browser-wasm` of the web panel, part of the .NET runtime (MIT, see Core stack above). Self-contained publishing of the Windows client may add more .NET runtime packs. Any other `PackageDownload` is checked by hand when added.
- npm packages are added to the check with the first `package.json`.
- CI tools fetched outside NuGet are checked by hand when added or upgraded. Today this is [oasdiff](https://github.com/oasdiff/oasdiff) 1.41.0 (Apache-2.0, `LICENSE` at the tag), downloaded as a release binary pinned by SHA-256 in `.github/workflows/api-contract.yml` for the API contract check (E01-F04-S07, [ADR-0017](0017-independent-web-panel.md)); never shipped.

## Build-only tools

Tools under a license outside the allowlist, used only to build or check the code and never shipped in an artifact:

| Tool | License | Reason |
|---|---|---|
| `JetBrains.ReSharper.GlobalTools` | Proprietary ([ReSharper Command Line Tools license](https://jetbrains.com/resharper/buy/command_line_license.html)) | Code inspection gate, run in tests and CI only; fetched from NuGet, never committed or shipped ([ADR-0015](0015-code-inspection.md)) |

WiX (MS-RL, see below) joins this table with the installer story.

## WiX Toolset

WiX is licensed under MS-RL ([license](https://github.com/wixtoolset/wix/blob/main/LICENSE.TXT)), which is GPL-incompatible. It is used only as a build tool. The MSI must contain only our files and standard MSI tables (`ServiceInstall`, `ServiceControl`, registry, files), with no WiX extension custom action DLLs or other WiX runtime binaries. Whether the output of WiX carries any MS-RL obligation was not verified; avoiding WiX binaries in the MSI makes the question irrelevant.

WiX binary releases are subject to the Open Source Maintenance Fee for users with revenue from the project and annual gross revenue of at least US$10,000 ([OSMF EULA](https://raw.githubusercontent.com/wixtoolset/wix/main/OSMFEULA.txt)). The project is free and below that threshold. If this changes, build WiX from source or pay the fee.

## Consequences

- Closed forks are legally excluded; open commercial forks remain possible.
- Relicensing later requires consent of all contributors (no CLA). DCO versus CLA is revisited at the first external contribution, or earlier if a future monetization model needs it. Until then the sign-off is not checked by CI (owner decision in E01-F04-S04: only the owner commits, so an automated check adds nothing); external pull requests are checked for it in review. Monetization is undecided; AGPL does not restrict the owner from monetizing.
- Hypothesis to check before the iOS epic: Apple App Store terms may conflict with GPL-family licenses. Confirm with current App Store terms before E21.

Windows client local storage (E06-F05-S01, verified 2026-12-21 with the CI `nuget-license` command): Microsoft.EntityFrameworkCore.Sqlite, EFCore.NamingConventions, Microsoft.EntityFrameworkCore.Design, System.Security.Cryptography.ProtectedData (MIT). The native SQLite package 3.53.4 (transitive) declares no SPDX license; it is public domain per [sqlite.org](https://sqlite.org/copyright.html) and the package `LICENSE.txt`, recorded as `blessing` through an entry in `build/license-overrides.json` (pinned, verify again before updating).

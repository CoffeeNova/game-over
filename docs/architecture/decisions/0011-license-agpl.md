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

Allowed licenses (compatible with AGPL-3.0 when combined): MIT, BSD-2-Clause, BSD-3-Clause, ISC, zlib, PostgreSQL, Apache-2.0, MPL-2.0, LGPL-2.1-or-later, LGPL-3.0, GPL-3.0, AGPL-3.0. Per the [FSF license list](https://www.gnu.org/licenses/license-list.html), Apache-2.0 is compatible with GPLv3 (not GPLv2), MPL-2.0 with AGPLv3; the PostgreSQL license is not listed there, it is a permissive BSD-like license ([postgresql.org](https://www.postgresql.org/about/licence/)) and treated as compatible.

Forbidden in shipped artifacts: GPL-2.0-only, MS-RL, EPL-1.0, SSPL, BSL, Commons Clause, any non-commercial or source-available license. The FSF lists MS-RL as GPL-incompatible.

Core stack (verified 2026-11-29): .NET runtime, ASP.NET Core, EF Core, Avalonia, Mailpit, Testcontainers (MIT); OpenIddict, Caddy (Apache-2.0); Npgsql, Npgsql EF Core provider, PostgreSQL (PostgreSQL license). Avalonia's commercial products (XPF, Plus, Pro, Enterprise) must not be used; the framework itself is MIT ([pricing](https://avaloniaui.net/pricing)).

Code style and test stack (verified 2026-11-30 from NuGet license metadata): NUnit, NUnit3TestAdapter, AutoFixture, AutoFixture.AutoNSubstitute, CSharpier (MIT); Shouldly, NSubstitute (BSD-3-Clause); Riok.Mapperly (Apache-2.0).

Module architecture ([ADR-0014](0014-clean-architecture-modules.md), verified 2026-11-30 from NuGet metadata): Ardalis.Specification, Ardalis.Specification.EntityFrameworkCore, Mediator.Abstractions, Mediator.SourceGenerator (MIT). MediatR 13 and later is not allowed (RPL-1.5 or commercial, [Lucky Penny FAQ](https://luckypennysoftware.com/faq)).

Server skeleton (E01-F01-S02, verified 2026-11-30 from NuGet license metadata): Microsoft.EntityFrameworkCore, Microsoft.Extensions.DependencyInjection, Microsoft.Extensions.Diagnostics.Testing, Microsoft.Extensions.TimeProvider.Testing, Microsoft.AspNetCore.Mvc.Testing, Microsoft.Testing.Platform (via NUnit3TestAdapter), NUnit.Analyzers, Testcontainers.PostgreSql (MIT); Npgsql.EntityFrameworkCore.PostgreSQL (PostgreSQL license). NSubstitute is pinned to 5.3.0 because AutoFixture.AutoNSubstitute 4.18.1 requires a version below 6.

## WiX Toolset

WiX is licensed under MS-RL ([license](https://github.com/wixtoolset/wix/blob/main/LICENSE.TXT)), which is GPL-incompatible. It is used only as a build tool. The MSI must contain only our files and standard MSI tables (`ServiceInstall`, `ServiceControl`, registry, files), with no WiX extension custom action DLLs or other WiX runtime binaries. Whether the output of WiX carries any MS-RL obligation was not verified; avoiding WiX binaries in the MSI makes the question irrelevant.

WiX binary releases are subject to the Open Source Maintenance Fee for users with revenue from the project and annual gross revenue of at least US$10,000 ([OSMF EULA](https://raw.githubusercontent.com/wixtoolset/wix/main/OSMFEULA.txt)). The project is free and below that threshold. If this changes, build WiX from source or pay the fee.

## Consequences

- Closed forks are legally excluded; open commercial forks remain possible.
- Relicensing later requires consent of all contributors (no CLA). DCO versus CLA is revisited at the first external contribution, or earlier if a future monetization model needs it. Monetization is undecided; AGPL does not restrict the owner from monetizing.
- Hypothesis to check before the iOS epic: Apple App Store terms may conflict with GPL-family licenses. Confirm with current App Store terms before E21.

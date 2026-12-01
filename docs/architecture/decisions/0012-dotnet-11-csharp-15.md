# ADR-0012: .NET 11 and C# 15

Status: Accepted

## Context

All .NET code (server, shared libraries, web panel, Windows client) was planned on .NET 10 LTS. .NET 11 was released on November 10, 2026 with C# 15 as the default language version for `net11.0`. C# 15 adds union types, closed hierarchies, collection expression arguments, extension indexers, and labeled `break` and `continue`, which fit the domain (policy rules, sync results, tamper events) and reduce boilerplate.

No C# project exists yet, so switching now costs only documentation changes.

Support dates from the [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core): .NET 11 is STS with end of support on November 14, 2028; .NET 10 is LTS with end of support on November 14, 2028. Moving to .NET 11 does not shorten the support window.

## Decision

- All .NET projects target .NET 11 (`net11.0`, `net11.0-windows` for Windows projects). `global.json` pins the .NET 11 SDK feature band.
- Use the default C# 15 language version. Do not set `LangVersion`. Preview language features, including the C# 15 memory safety preview, are not allowed.
- Agents and contributors prefer C# 15 features, then C# 14 and C# 13 features, following [`.agents/rules/csharp.md`](../../../.agents/rules/csharp.md).
- Move to .NET 12 LTS after its release (expected November 2027) and before .NET 11 end of support.

## Alternatives

- Stay on .NET 10 LTS with C# 14: same end-of-support date, but no C# 15 features until the next upgrade.
- .NET 10 with `LangVersion` set to 15: not a supported combination; each C# version is supported only on its matching .NET version ([C# language versioning](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/configure-language-version)).

## Consequences

- Third-party support for .NET 11 (Npgsql EF Core provider, OpenIddict, Avalonia, test libraries) is not yet verified. E01 checks it when adding packages; a blocker reopens this ADR.
  - Avalonia 12.2.0 (MIT) ships `net8.0` and `net10.0` builds and works from `net11.0` (verified 2026-12-01 in E01-F01-S03 from NuGet metadata and a running agent skeleton). `Avalonia.Headless.NUnit` 12.2.0 depends on NUnit 4.5.1 while the repository uses NUnit 5; check compatibility before using it.
- Container base images move to the .NET 11 tags.
- Analyzer and `.editorconfig` enforcement of the C# rules (for example IDE0410 for labeled jumps) is added with the `.editorconfig` and `Directory.Build.props` in E01-F01-S01. Until then the rules are guidance for agents and reviewers.
- .NET 12 cannot be skipped: .NET 11 support ends one year after .NET 12 ships.

# Contributing

Thank you for helping. This file explains the legal and practical rules for contributions.

## License of contributions

Contributions are accepted under the same license as the project, AGPL-3.0-or-later (inbound = outbound). There is no contributor license agreement. See [LICENSE](LICENSE) and [ADR-0011](docs/architecture/decisions/0011-license-agpl.md).

## Developer Certificate of Origin

Every commit must carry a `Signed-off-by: Name <email>` line that matches the commit author. By adding it you certify the [Developer Certificate of Origin](https://developercertificate.org/): you wrote the change or have the right to submit it under the project license. Add the line with:

```shell
git commit -s
```

The sign-off is checked in review. Whether to add an automated check, and DCO versus CLA, are revisited with the first external contributions ([ADR-0011](docs/architecture/decisions/0011-license-agpl.md), Consequences).

## Dependency licenses

Every dependency that ships in an artifact (NuGet and npm packages, container base images, anything else included in a release) must use a license on the allowlist in [ADR-0011](docs/architecture/decisions/0011-license-agpl.md). Forbidden: GPL-2.0-only, MS-RL, EPL-1.0, SSPL, BSL, Commons Clause, any non-commercial or source-available license. Check the license before adding a dependency.

CI checks every NuGet package reference, including transitive ones, against [build/license-allowlist.json](build/license-allowlist.json). Run the check locally as described in [local development](docs/operations/local-development.md#check-dependency-licenses). A package whose license the tool cannot read needs an entry with the exact version and a reason in [build/license-overrides.json](build/license-overrides.json).

## Before you open a pull request

- Read [AGENTS.md](AGENTS.md) and the [workflow](.agents/workflow.md) for the definition of done.
- In `src/`, run `dotnet build GameOver.slnx` and `dotnet csharpier check .` and fix every warning and formatting issue.

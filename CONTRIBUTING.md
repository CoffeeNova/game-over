# Contributing

Thank you for helping. This file explains the legal and practical rules for contributions.

## License of contributions

Contributions are accepted under the same license as the project, AGPL-3.0-or-later (inbound = outbound). There is no contributor license agreement. See [LICENSE](LICENSE) and [ADR-0011](docs/architecture/decisions/0011-license-agpl.md).

## Developer Certificate of Origin

Every commit must carry a `Signed-off-by: Name <email>` line that matches the commit author. By adding it you certify the [Developer Certificate of Origin](https://developercertificate.org/): you wrote the change or have the right to submit it under the project license. Add the line with:

```shell
git commit -s
```

Pull requests with commits that lack the sign-off are rejected by CI (check added with the CI pipeline in E01-F04-S04).

## Dependency licenses

Every dependency that ships in an artifact (NuGet and npm packages, container base images, anything else included in a release) must use a license on the allowlist in [ADR-0011](docs/architecture/decisions/0011-license-agpl.md). Forbidden: GPL-2.0-only, MS-RL, EPL-1.0, SSPL, BSL, Commons Clause, any non-commercial or source-available license. Check the license before adding a dependency.

## Before you open a pull request

- Read [AGENTS.md](AGENTS.md) and the [workflow](.agents/workflow.md) for the definition of done.
- Run `dotnet build GameOver.slnx` and `dotnet csharpier check .` and fix every warning and formatting issue.

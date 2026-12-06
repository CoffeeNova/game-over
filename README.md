# Game Over

Game Over is a free parental-control product that joins parents' and children's devices into a family group. The first release (MVP) controls screen time on Windows 11 per Windows user account, managed by parents through a cloud backend and a web panel.

## Status

Pre-release, under active development. Nothing is ready for use yet.

## Documentation

- [Documentation index](docs/README.md)
- [Architecture overview](docs/architecture/overview.md)
- [Backlog](docs/backlog/README.md)
- [AGENTS.md](AGENTS.md): entry point for AI agents working in this repository

## Building

Requires the .NET 11 SDK (version pinned in [src/global.json](src/global.json)). The .NET workspace is `src/`: run every `dotnet` command there.

```shell
cd src
dotnet tool restore
dotnet build GameOver.slnx
dotnet csharpier check .
```

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

Licensed under the GNU Affero General Public License v3.0 or later (AGPL-3.0-or-later). See [LICENSE](LICENSE) and [ADR-0011](docs/architecture/decisions/0011-license-agpl.md) for the reasoning and what it means for forks.

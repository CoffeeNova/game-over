---
paths: "deploy/**, build/**, .github/**, **/Dockerfile, **/docker-compose*.yml"
globs:
  - "deploy/**"
  - "build/**"
  - ".github/**"
  - "**/Dockerfile"
  - "**/docker-compose*.yml"
---

# Deploy and build rules

- Images: multi-arch (`linux/amd64`, `linux/arm64`), non-root user, pinned base image digests, minimal runtime images. Dockerfiles live in `deploy/docker/<image>.Dockerfile`, built from the repository root.
- Image scan: Grype in `.github/workflows/images.yml` fails on any critical finding. An entry in `build/vulnerability-ignores.yaml` needs the owner's explicit approval; never add one on your own. Each entry names the vulnerability ID and package, with a reason and an advisory link.
- GitHub Actions: pin every action by full commit SHA with a version comment (`uses: actions/checkout@<sha> # v7.0.1`); least-privilege `permissions`.
- Pipelines: every job and every step has an explicit `name` that says what it does in plain words (`Check out repository`, `Unit tests`), so a reader of the run log knows what is running or ran without opening it. Never rely on default names (`Run actions/checkout@<sha>`, the job ID, the command line).
- Scripts: two languages only. Bash for short glue around CLI tools (git, oasdiff, docker) with no real logic, including inline `run:` steps. A C# [file-based app](https://learn.microsoft.com/en-us/dotnet/core/sdk/file-based-apps) (`dotnet run <file>.cs`) once a script has logic: parsing JSON or YAML, comparing sets, building reports, branching beyond a few checks, or roughly 50 lines of Bash. Never Python, Node, or PowerShell for committed scripts: they add a runtime the .NET SDK already covers.
- Place C# scripts by purpose: CI and build scripts in `build/scripts/`, local compose setup scripts in `deploy/compose/scripts/`, local Windows client install scripts in `deploy/windows/`. Each script directory needs its own `Directory.Build.props` and `Directory.Packages.props` because the .NET workspace settings in `src/` do not reach it. Set `RestoreConfigFile` to `src/nuget.config` ([restore properties](https://learn.microsoft.com/en-us/nuget/reference/msbuild-targets#restore-properties)), because NuGet looks for the config from the script folder upward. Scripts build without warnings, follow `csharp.md` where it applies, pin every `#:package` version, and pass `dotnet csharpier check --config-path .csharpierrc <script-directory>` from `src/`. Pipelines and documented local commands run them from `src/` so `src/global.json` selects the SDK; `dotnet run <script-path>.cs -- <args>` also works on Windows without Git Bash.
- C# scripts also follow `csharp-style.md`, sections Methods, Asynchronous calls, Comments, Naming, and Constants. Read it before writing a script: its `paths` do not cover script folders.
- A C# script that outgrows one file keeps its entry point `<script>.cs` in the script directory and puts the other files into `<script>/`, listed with `#:include`. Code, constants, and paths that two scripts of the directory use live in `shared/`, never as a copy in each script.
- Hosting per [ADR-0018](../../docs/architecture/decisions/0018-azure-container-apps-shared-vm-postgresql.md). Only Container Apps ingress and the PostgreSQL port on the owner's VM (TLS plus client certificate, NSG limited to `AzureCloud.NorthEurope`) are public. Database clients always use `SSL Mode=VerifyFull` with the private CA certificate.
- Secrets only from Key Vault references or GitHub environment secrets. Never in images, compose files, Bicep parameter files, or the repository.
- Azure-specific items only in `deploy/azure/`, the CD workflow, and the telemetry exporter registration in the host composition.
- CI workflows have no Azure access. Only the CD workflow deploys, through one federated credential per environment bound to the matching GitHub environment.
- No pipeline gets rights in the owner's resource group `proxy_group` or access to the VM; changes there are done by runbook.
- CPU and memory sizes on every container app and job; a memory limit on every compose container.
- Any change that affects monthly cost updates `docs/architecture/cost-model.md`.

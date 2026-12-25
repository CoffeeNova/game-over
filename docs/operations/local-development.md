# Local development

How to run the system on a development machine. Open only the guide you need:

| Guide | Covers |
|---|---|
| [Server development](server-development.md) | Dev stack, identity provider, API, web panel host, migrations, cleanup job, test environment, server e2e tests, local secrets, OpenAPI document |
| [Windows service](windows-service.md) | Running the service in console mode and installing it as a service |
| [Windows test VM](windows-test-vm.md) | Hyper-V VM for checks that need a real Windows with several accounts |
| [API requests](api-requests.md) | Calling the API by hand or from an agent |

Build, test, and format commands are in [AGENTS.md](../../AGENTS.md#commands). This page holds only what the guides share.

## Prerequisites

- The .NET SDK pinned in [src/global.json](../../src/global.json).
- For the server and the integration tests, a Linux Docker engine with Docker Compose (on Windows see [Windows: reaching the Docker engine](#windows-reaching-the-docker-engine)).
- Run `dotnet` commands from `src/`, the .NET workspace ([ADR-0021](../architecture/decisions/0021-repository-layout.md)), and `docker compose` and `bash build/...` commands from the repository root.

## Check dependency licenses

The `Licenses` CI job checks every NuGet package of `GameOver.slnx`, including transitive ones, against [build/license-allowlist.json](../../build/license-allowlist.json) ([ADR-0011](../architecture/decisions/0011-license-agpl.md)). Run the same check locally after adding or updating a package:

```
dotnet tool restore
dotnet restore GameOver.slnx
dotnet nuget-license -i GameOver.slnx -t -a ../build/license-allowlist.json -override ../build/license-overrides.json -o Markdown -err
```

No rows and exit code 0 mean the check passed. On a failure, choose another package. If the tool cannot read the license (for example only a dead license URL), read the license yourself and add an entry with the exact version and a reason to [build/license-overrides.json](../../build/license-overrides.json). Drop `-a ...` and `-err` to list all packages with their licenses.

## Windows: reaching the Docker engine

The dev stack and the integration tests (Testcontainers) need a Linux Docker engine. Two options on Windows; Docker Engine in WSL2 is the default.

### Docker Engine in WSL2 (default, verified)

1. Install Docker Engine and the Compose plugin inside a WSL2 distribution (for example Ubuntu) following the [Docker Engine install guide](https://docs.docker.com/engine/install/ubuntu/).
2. Let dockerd also listen on TCP on the loopback address. Create `/etc/systemd/system/docker.service.d/override.conf` in WSL:
   ```
   [Service]
   ExecStart=
   ExecStart=/usr/bin/dockerd -H fd:// -H tcp://127.0.0.1:2375 --tls=false --containerd=/run/containerd/containerd.sock
   ```
   Then run `sudo systemctl daemon-reload && sudo systemctl restart docker`. WSL2 forwards `localhost` ports to Windows.
3. Install a Windows `docker` CLI with the Compose plugin (static binaries from [download.docker.com](https://download.docker.com/win/static/stable/x86_64/) or a package manager).
4. Point Windows tools at the engine with a user environment variable, then open a new terminal:
   ```powershell
   [Environment]::SetEnvironmentVariable("DOCKER_HOST", "tcp://localhost:2375", "User")
   ```
   `DOCKER_HOST` is required. A docker context (`docker context create wsl --docker host=tcp://localhost:2375`) is enough for the `docker` CLI, but Testcontainers ignores it, tries `npipe://./pipe/docker_engine`, and every integration test fails with `Failed to connect to Docker endpoint`.

Warning: this TCP endpoint has no TLS and no authentication. Every process on this machine can control Docker, which is equivalent to root in the WSL distribution. Bind it to `127.0.0.1` only, never to `0.0.0.0` or a network address.

Troubleshooting: `error getting credentials - err: exec: "docker-credential-wincred": executable file not found` on `docker compose up` or `docker pull` means `%USERPROFILE%\.docker\config.json` sets `"credsStore": "wincred"` (often left by an uninstalled Docker Desktop or Rancher Desktop) but the helper is not installed. Remove that line, or install `docker-credential-wincred`.

### Docker Desktop (not verified)

Install Docker Desktop with the WSL2 backend. The `docker` CLI and Testcontainers use its default named pipe; do not set `DOCKER_HOST`. Check its [license terms](https://docs.docker.com/subscription/desktop-license/) for your use.

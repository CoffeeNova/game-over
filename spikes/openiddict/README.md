# OpenIddict flows spike (E02-F05-S01)

Throwaway prototype, not production code. It confirms that OpenIddict supports every flow [ADR-0008](../../docs/architecture/decisions/0008-identity-openiddict.md) needs. Findings are in the ADR.

Not part of `GameOver.slnx`, so CI, the architecture tests, the inspection gate, and the license check ignore it. It has its own `Directory.Packages.props`; the repository `Directory.Build.props` (analyzers, warnings as errors) and `.editorconfig` still apply, and `dotnet csharpier check .` covers it.

## Projects

| Project | What it shows |
|---|---|
| `Server` | ASP.NET Core Identity and OpenIddict 7.10.1 server and validation, EF Core stores on PostgreSQL in the `identity` schema. Passthrough endpoints for authorize, token, device verification, end session, userinfo. `/api/me` is protected by OpenIddict validation. Seeds the clients `web-panel` (public, code + PKCE) and `windows-device` (public, device grant) and the parent `parent@example.test` / `correct horse battery staple`. |
| `WebClient` | Blazor WebAssembly with `Microsoft.AspNetCore.Components.WebAssembly.Authentication`: authorization code with PKCE on its own origin, refresh token renewal, sign-out. |
| `DeviceClient` | Console app with `OpenIddict.Client`: device authorization grant (RFC 8628), then refresh token rotation and a replay of the old refresh token. |
| `FlowTests` | NUnit tests against PostgreSQL in Testcontainers that drive all flows over HTTP, including negative cases. |

## Run

Prerequisites: the SDK from `global.json`, Docker. Commands run from `spikes/openiddict` (bash).

```
dotnet test --project FlowTests/OpenIddictSpike.FlowTests.csproj
```

Manual run:

```
docker run -d --name openiddict-spike-db -e POSTGRES_HOST_AUTH_METHOD=trust -p 127.0.0.1:5439:5432 postgres:18-alpine
ConnectionStrings__Spike="Host=localhost;Port=5439;Username=postgres;Database=spike" ASPNETCORE_URLS=http://localhost:5200 dotnet run --project Server/OpenIddictSpike.Server.csproj --no-launch-profile
dotnet run --project WebClient/OpenIddictSpike.WebClient.csproj    # http://localhost:5210
dotnet run --project DeviceClient/OpenIddictSpike.DeviceClient.csproj    # prints a code to confirm at http://localhost:5200/connect/verify
docker rm -f openiddict-spike-db
```

Optional server settings: `Spike__WebAccessTokenLifetimeSeconds` (short web panel access tokens, to watch the panel renew), `Spike__RefreshTokenReuseLeewaySeconds` (OpenIddict default 30), `Spike__SigningKeyPem` with `Spike__EncryptionKey` (base64, 32 bytes) for keys that survive restarts; without them the server uses ephemeral keys. The web panel settings are created on first start, so use a new database name after changing them.

Plain HTTP on localhost only (`DisableTransportSecurityRequirement`); production runs behind Caddy with TLS.

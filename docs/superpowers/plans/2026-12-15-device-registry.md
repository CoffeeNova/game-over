# Device registry (base and PR 1) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Shared base for E04-F01-S01 (client text rules, rate limiter skeleton, trusted proxies), then the device registry and the device endpoints `GET /api/v1/devices/me` and `PUT /api/v1/devices/me/client`.

**Architecture:** `ClientText` and `Device` in `GameOver.Devices.Domain`; rate limiter registration and the client network partition key in `GameOver.Devices.Api`; `Proxy:TrustedNetworks` in the host. Device slices with Mediator in `Devices.Application`, EF Core in `Devices.Infrastructure`. The pairing part (PR 2) has its own plan: `2026-12-15-pairing-requests.md`.

**Tech Stack:** .NET 11, C# 15, ASP.NET Core minimal APIs, `Microsoft.AspNetCore.RateLimiting`, forwarded headers middleware, EF Core + Npgsql, Mediator, Mapperly, NUnit, Shouldly, NSubstitute, Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-15-device-registry-pairing-codes-design.md` (sections Domain `Device`, Rate limits, Trusted proxies, API rows for `/me`, Delivery).

**Branch and worktree:** `feat/e04-f01-s01-device-registry`. The branch already exists and holds the spec and both plans; work on it in its own worktree. Commits are allowed; never push. Tasks B1 to B3 form the base: commit it with the subject `feat: Add client text rules, rate limiter base, and trusted proxies` and report the commit hash, because PR 2 branches from it.

## Global Constraints

- All `dotnet` commands run from `src/` of the worktree. Follow `.editorconfig`, `.agents/rules/csharp.md`, `csharp-style.md`, `backend.md`, `tests.md`.
- No new NuGet package. Commit messages: Conventional Commits, imperative subject, optional past-tense bullets, no test counts.
- Expected errors are `union` values; endpoint `switch` has a `null` arm, never `_`.
- Never log the client IP, device name, OS version, or client version. Log the device ID only.
- Client text pattern `^[0-9A-Za-z .()_+-]+$` with at least one non-space character; `OsVersion` 1 to 100, `ClientVersion` 1 to 50. Device name 1 to 60 trimmed, no `Cc` characters and none of U+200E, U+200F, U+202A to U+202E, U+2066 to U+2069.
- Rate limits: fixed window, `QueueLimit = 0`, `429` with `Retry-After`. `DeviceReport` 6 per minute per device ID.
- Client network: IPv4 as is; IPv4-mapped IPv6 as IPv4; other IPv6 as its /64; no address as `"none"`.
- `Proxy:TrustedNetworks` CIDR list, default empty (middleware not added). Non-empty: `XForwardedFor`, `ForwardLimit = 1`, defaults cleared, Warning at start for `0.0.0.0/0` or `::/0`.
- Do not touch `GameOver.ArchitectureTests`. Keep the `Ping` sample.

## Review Focus

- `X-Forwarded-For` with an IPv6 value with port (`[2001:db8::1]:443`) from a trusted proxy: the partition uses the parsed address. Test in Task B3.
- A device whose token is valid but whose device row is missing gets `404` on `/me`, not `500`. Test in Task R3.
- A report with only spaces (`" "`) is refused. Test in Task B1.
- Two devices of one family: one device's report never changes the other. Test in Task R3.
- The rate limiter runs after `UseFamilyScope`, so `DeviceReport` sees the caller; a request refused by authorization is not counted against a device. Test in Task R3 (`401` requests do not use the device's quota).

---

### Task B1: Client text rules

**Files:**
- Create: `src/server/modules/devices/GameOver.Devices.Domain/ClientText.cs`
- Test: `src/tests/unit/GameOver.Devices.UnitTests/ClientTextTests.cs` (add test packages to the csproj only if missing; compare with `GameOver.Families.UnitTests.csproj`)

**Interfaces:**
- Produces: `public static class ClientText` with `public const int OsVersionMaxLength = 100;`, `public const int ClientVersionMaxLength = 50;`, `public const string Pattern = "^[0-9A-Za-z .()_+-]+$";`, `public static ValidationError? Validate(string? osVersion, string? clientVersion)`. PR 2 uses it for `Pairing.Start`; the shared contracts reuse `Pattern` and the lengths in DataAnnotations.

- [ ] **Step 1: Write failing tests** `Validate_ReturnsNull_WhenValuesAreValid` (`"Microsoft Windows NT 10.0.26100.0"`, `"1.2.3-beta.1+abc"`); `Validate_ReturnsError_WhenOsVersionIsEmpty`/`OnlySpaces`/`HasCyrillic` (`"Windows 11 (Ноутбук)"`)/`HasBidiCharacter` (`"Windows‮11"`)/`HasControlCharacter` (`"Win\u0007dows"`)/`IsTooLong` (101); `Validate_ReturnsError_WhenClientVersionIsTooLong` (51).
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Devices.UnitTests/GameOver.Devices.UnitTests.csproj --filter ClientTextTests`. Expected: build fails.
- [ ] **Step 3: Implement** with a source-generated regex; messages from small factory methods with the constants interpolated.
- [ ] **Step 4: Run** the same command. Expected: PASS.

### Task B2: Rate limiter skeleton

**Files:**
- Create: `src/server/modules/devices/GameOver.Devices.Api/RateLimiting/ClientNetwork.cs`, `RateLimiting/DeviceRateLimits.cs`
- Modify: `src/server/modules/devices/GameOver.Devices.Api/Bootstrap/DevicesModuleBootstrap.cs` (call `AddDeviceRateLimits()`), `src/server/host/GameOver.Host/Program.cs` (`app.UseRateLimiter();` right after `app.UseFamilyScope();`), `.agents/rules/backend.md` (one bullet: rate limit policies are registered by the owning module's `Api` bootstrap with `QueueLimit = 0` and `Retry-After`; `UseRateLimiter` runs after the family scope middleware; partitions use the client network rule)
- Modify: `src/tests/unit/GameOver.Devices.UnitTests/GameOver.Devices.UnitTests.csproj` (reference `GameOver.Devices.Api` if needed)
- Test: `src/tests/unit/GameOver.Devices.UnitTests/RateLimiting/ClientNetworkTests.cs`, `src/tests/integration/GameOver.Host.IntegrationTests/RateLimiting/RateLimitTestHost.cs` (test host with a probe endpoint `/test/limited` under a test policy of 3 per minute partitioned by `ClientNetwork.Of(context.Connection.RemoteIpAddress)`, and a startup filter that sets `RemoteIpAddress` from a test header `X-Test-Remote-Ip` before any other middleware), `RateLimiting/RateLimitRejectionTests.cs`

**Interfaces:**
- Produces: `internal static class ClientNetwork { public static string Of(IPAddress? address); }` (visible to tests through `InternalsVisibleTo`); `internal static class DeviceRateLimits` with `extension(IServiceCollection services) { public IServiceCollection AddDeviceRateLimits(); }` that calls `AddRateLimiter` once with `RejectionStatusCode = 429` and an `OnRejected` that writes `Retry-After` (seconds, from `MetadataName.RetryAfter`). Policy names are added by later tasks as constants in this class (`DeviceReport` here in R3, `PairingStart` and `PairingPoll` in PR 2). `RateLimitTestHost` is reused by B3 and by PR 2.

- [ ] **Step 1: Write failing tests.** Unit: `Of_ReturnsIpv4_WhenAddressIsIpv4` (`203.0.113.7`); `Of_ReturnsIpv4_WhenAddressIsIpv4Mapped` (`::ffff:203.0.113.7` gives `"203.0.113.7"`); `Of_ReturnsSameKey_WhenIpv6AddressesShareSlash64` (`2001:db8:1:2::1`, `2001:db8:1:2:ffff::9` give `"2001:db8:1:2::/64"`); `Of_ReturnsDifferentKey_WhenSlash64Differs`; `Of_ReturnsNone_WhenAddressIsNull`. Integration: `GetLimited_ReturnsTooManyRequestsWithRetryAfter_WhenNetworkExceedsLimit` (4th request from `198.51.100.1`); `GetLimited_ReturnsOk_WhenOtherNetworkCalls`.
- [ ] **Step 2: Run** `--filter "ClientNetwork|RateLimitRejection"` on both projects. Expected: FAIL.
- [ ] **Step 3: Implement** the partition key and `AddDeviceRateLimits`; place `UseRateLimiter`.
- [ ] **Step 4: Run** the same filters. Expected: PASS.

### Task B3: Trusted proxies

**Files:**
- Create: `src/server/host/GameOver.Host/Configuration/ProxyOptions.cs`, `Configuration/ProxyOptionsValidator.cs`
- Modify: `src/server/host/GameOver.Host/Bootstrap/HostBootstrap.cs` (bind and validate on start, `UseTrustedProxies()` extension on `WebApplication`), `Program.cs` (`app.UseTrustedProxies();` as the first middleware), `docs/operations/local-development.md` (settings table: `Proxy__TrustedNetworks__0`, empty by default, Azure values in E01-F05)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/RateLimiting/TrustedProxyTests.cs`

**Interfaces:**
- Consumes: `RateLimitTestHost` (B2) with a way to set `Proxy:TrustedNetworks`.
- Produces: `internal sealed class ProxyOptions { public const string SectionName = "Proxy"; public IReadOnlyList<string> TrustedNetworks { get; init; } = []; }`; `internal sealed class ProxyOptionsValidator : IValidateOptions<ProxyOptions>` refusing entries that `IPNetwork.TryParse` rejects.

- [ ] **Step 1: Write failing tests** (observable: the `/test/limited` quota of 3): `GetLimited_CountsOwnAddress_WhenNoNetworkIsTrusted` (changing `X-Forwarded-For` per request, 4th gets `429`); `GetLimited_CountsOwnAddress_WhenLoopbackIsNotTrusted` (remote `127.0.0.1`, list `10.0.0.0/8`); `GetLimited_UsesRightMostForwardedAddress_WhenProxyIsTrusted` (remote `10.0.0.5`, list `10.0.0.0/8`, header `"198.51.100.1, 203.0.113.9"` three times then `"198.51.100.1, 203.0.113.10"` still `200`); `GetLimited_UsesRightMostForwardedAddress_WhenSeveralHeadersArrive`; `GetLimited_ParsesIpv6ForwardedAddressWithPort_WhenProxyIsTrusted` (`[2001:db8::1]:443`); `Host_LogsWarning_WhenAllNetworksAreTrusted` (`0.0.0.0/0`); `Host_FailsStart_WhenTrustedNetworkIsInvalid` (`"10.0.0.0/33"`).
- [ ] **Step 2: Run** `--filter TrustedProxy`. Expected: FAIL.
- [ ] **Step 3: Implement**: empty list adds no middleware; otherwise `ForwardedHeadersOptions` with `XForwardedFor`, `ForwardLimit = 1`, clear `KnownProxies` and the known networks, add each parsed network (`KnownIPNetworks` if it exists in net11, else `KnownNetworks`).
- [ ] **Step 4: Run** the same filter. Expected: PASS.
- [ ] **Step 5: Base checkpoint.** `dotnet build server.slnf` with 0 warnings; commit (`feat: Add client text rules, rate limiter base, and trusted proxies`); report the commit hash to the controller so PR 2 can branch from it.

### Task R1: Device aggregate

**Files:**
- Create in `src/server/modules/devices/GameOver.Devices.Domain/Devices/`: `Device.cs`, `DevicePlatform.cs`, `DeviceName.cs`
- Test: `src/tests/unit/GameOver.Devices.UnitTests/Devices/DeviceTests.cs`

**Interfaces:**
- Consumes: `ClientText` (B1).
- Produces: `public sealed class Device : AggregateRoot, IFamilyOwned` with `Guid FamilyId`, `string Name`, `DevicePlatform Platform`, `string OsVersion`, `string ClientVersion`, `DateTimeOffset CreatedAt`, `public const int NameMaxLength = 60;`, `public static DeviceCreateResult Create(Guid familyId, string name, DevicePlatform platform, string osVersion, string clientVersion, DateTimeOffset now)`, `public ValidationError? ReportClient(string osVersion, string clientVersion)` (or a union, builder's call); `public union DeviceCreateResult(Device, ValidationError);`; `public enum DevicePlatform { Windows }`. S02 calls `Create`.

- [ ] **Step 1: Write failing tests**: `Create_ReturnsDevice_WhenInputIsValid` (name trimmed, family, platform, `CreatedAt`); `Create_ReturnsValidationError_WhenNameIsEmpty`/`IsTooLong` (61)/`HasControlCharacter`/`HasBidiCharacter` (`"Misha‮gpj.exe"`, `"⁦x"`)/`WhenClientTextIsInvalid`; `ReportClient_ReplacesValues_WhenValid`; `ReportClient_ReturnsValidationError_WhenInvalid` (values unchanged).
- [ ] **Step 2: Run** `--filter DeviceTests`. Expected: build fails.
- [ ] **Step 3: Implement** the aggregate.
- [ ] **Step 4: Run** the same filter. Expected: PASS.

### Task R2: Devices table

**Files:**
- Create: `src/server/modules/devices/GameOver.Devices.Infrastructure/Data/DeviceConfiguration.cs`; migration `AddDevices` in `Data/Migrations/` (`dotnet ef migrations add AddDevices --project server/modules/devices/GameOver.Devices.Infrastructure --startup-project server/host/GameOver.Host --context DevicesDbContext --output-dir Data/Migrations`)
- Modify: `Data/DevicesDbContext.cs` (apply configuration), `Bootstrap/DevicesInfrastructureBootstrap.cs` (`IRepository<Device>`, `IReadRepository<Device>` like Families)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Devices/DevicePersistenceTests.cs`

**Interfaces:**
- Produces: `devices.devices` (`id`, `family_id`, `name` varchar(60), `platform` string, `os_version` varchar(100), `client_version` varchar(50), `created_at`), index on `family_id`.

- [ ] **Step 1: Write failing tests**: `SaveChanges_StoresDevice_WhenWrittenThroughOwnFamilyScope`; `Device_IsHidden_WhenReadThroughOtherFamilyScope`.
- [ ] **Step 2: Run** `--filter DevicePersistence`. Expected: FAIL.
- [ ] **Step 3: Implement** configuration (`ValueGeneratedNever`, `Ignore(DomainEvents)`, lengths from domain constants) and the migration; review the migration.
- [ ] **Step 4: Run** the same filter and `--filter Migrations`. Expected: PASS.

### Task R3: Device endpoints

**Files:**
- Create in `GameOver.Devices.Application/`: `Devices/GetCurrentDevice/` (query, handler, result), `Devices/ReportClient/` (command, handler, result), `Devices/Models/DeviceModel.cs`, `Devices/DeviceById.cs`, `Devices/DeviceMapper.cs` (Mapperly), `DeviceAccessPolicies.cs` (`public const string DeviceToken = DevicePolicies.DeviceToken;`)
- Create: `GameOver.Devices.Api/Devices/DeviceEndpoints.cs`; `src/shared/contracts/GameOver.Shared.Contracts/Devices/DeviceResponse.cs`, `ReportClientRequest.cs` (DataAnnotations from `ClientText` constants)
- Modify: `DevicesModuleBootstrap.cs` (`AddValidation()`, `MapGroup(ApiRoutes.V1).MapDeviceEndpoints()`), `DeviceRateLimits.cs` (`DeviceReport` policy: 6 per minute partitioned by `DeviceCaller.DeviceId` from `ICallerContext` resolved from `HttpContext.RequestServices`)
- Create: `src/tests/integration/GameOver.Host.IntegrationTests/Devices/RegisteredDevices.cs` (helper: `TokenTestHost.CreateDevice(familyId)` for identity and token, plus a `Device` row with the same ID written through the Devices data layer in a scope of that family; returns device ID, family ID, token)
- Test: `Devices/CurrentDeviceTests.cs`

**Interfaces:**
- Consumes: `Device` (R1), repositories (R2), `ICallerContext`, `DeviceTokenTestHost` or `TokenTestHost`, `FamilyApi.CreateFamily`, `CrossFamily`.
- Produces: `GET /api/v1/devices/me` → `200 DeviceResponse(Guid Id, string Name, string Platform, string OsVersion, string ClientVersion, DateTimeOffset CreatedAt)`, `401`, `404`; `PUT /api/v1/devices/me/client` with `ReportClientRequest(string OsVersion, string ClientVersion)` → `204`, `400`, `401`, `404`, `429`. `RegisteredDevices.Register(host, familyId)` for later stories.

- [ ] **Step 1: Write failing tests**: `GetDevicesMe_ReturnsOwnDevice_WhenCallerIsDevice`; `GetDevicesMe_ReturnsOnlyOwnDevice_WhenFamilyHasTwoDevices`; `GetDevicesMe_ReturnsNotFound_WhenDeviceRowIsMissing`; `GetDevicesMe_ReturnsUnauthorized_WhenCallerIsParent` (also a parent of the device's family); `GetDevicesMe_ReturnsUnauthorized_WhenNoToken`; `PutDevicesMeClient_UpdatesValues_WhenRequestIsValid` (read back via `/me`); `PutDevicesMeClient_ReturnsBadRequest_WhenOsVersionHasBidiCharacter`; `PutDevicesMeClient_DoesNotChangeOtherDevice_WhenSameFamily`; `PutDevicesMeClient_ReturnsUnauthorized_WhenCallerIsParent`; `PutDevicesMeClient_ReturnsTooManyRequests_WhenDeviceExceedsLimit` (7th within a minute; another device still `204`); `PutDevicesMeClient_DoesNotUseQuota_WhenRequestIsUnauthorized`; `GetDevicesMe_ReturnsNotFoundForOtherFamilyDevice` through `CrossFamily.AssertNotFoundForOtherFamilyDevice` where it applies to `/me` semantics (otherwise assert that a device of another family sees only itself); `PutDevicesMeClient_LogsOnlyDeviceId_WhenRequestIsValid` (`LogCapture`: no OS or client version text).
- [ ] **Step 2: Run** `--filter CurrentDevice`. Expected: FAIL.
- [ ] **Step 3: Implement** slices (`ReportClient` saves through the transaction behavior or `IUnitOfWork` as Families commands do) and endpoints (`RequireAuthorization(DeviceAccessPolicies.DeviceToken)`, report with `RequireRateLimiting(DeviceRateLimits.DeviceReport)`).
- [ ] **Step 4: Run** the same filter plus `--filter EndpointAuthorization`. Expected: PASS.

### Task R4: Contract, collection, and documentation

**Files:**
- Modify: `src/server/host/openapi/gameover-api-v1.json` (regenerated by building the host; only the two new operations and their schemas)
- Create: `bruno/Devices/folder.yml`, `get-current-device.yml`, `report-client.yml` (follow `bruno/Families/` and `docs/operations/api-requests.md`)
- Modify: `docs/architecture/security-and-privacy.md` (section 5: in-memory limits per instance, client network rule, `Proxy:TrustedNetworks` and the residual risk until E01-F05; section 7: `devices.devices`, device name may contain a child's name and is never logged, no IP stored), `docs/architecture/overview.md` (section 7 `Device` row: drop `credential id`, the provider subject stays in Identity; `last seen` with E04-F03), `docs/backlog/epics/E01-platform.md` (notes on E01-F05: trusted networks for `api`, prefer the Container Apps infrastructure range, verify on `dev` that the limiter sees the client IP and ignores a client-sent `X-Forwarded-For`), `docs/backlog/epics/E04-devices.md` (S01 status `In progress`, note that PR 1 delivered the registry and device endpoints), `.agents/rules/tests.md` (`RateLimiting/RateLimitTestHost`, `Devices/RegisteredDevices`)
- No file outside `docs/superpowers/` links to the spec or the plans. No em-dashes, no hard wraps.

- [ ] **Step 1:** Build the host and check the OpenAPI diff is additive.
- [ ] **Step 2:** Write the Bruno requests.
- [ ] **Step 3:** Update the docs above.

### Task R5: Definition of done

- [ ] **Step 1:** `dotnet csharpier format <changed paths>`, then `dotnet csharpier check .`. Expected: clean.
- [ ] **Step 2:** `dotnet build server.slnf` and `dotnet build linux.slnf`. Expected: 0 warnings, 0 errors.
- [ ] **Step 3:** `dotnet test --solution linux.slnf`. Expected: all pass.
- [ ] **Step 4:** `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: pass.
- [ ] **Step 5:** `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings or errors.
- [ ] **Step 6:** Commit; report results as they are.

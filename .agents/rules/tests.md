---
paths: "src/tests/**"
---

# Test infrastructure

Shared test code that already exists. Extend it instead of writing a parallel copy (workflow, Before coding, step 5). Paths are relative to `src/tests/`.

## Host integration tests (`integration/GameOver.Host.IntegrationTests/`)

- `GameOverFactory`: the running API host; takes a connection string and an `Action<IServiceCollection>` for test services.
- `PostgresFixture` (one container per run), `Migrations/MigratedDatabase` (a fresh database with every module's migrations), `Migrations/DatabaseInspector` (creates databases, reads migration state), `Migrations/HostProcess` (runs the built host as a process).
- `LogCapture`: text of a `FakeLogRecord` (message, values, exception, scopes) and its category check. Use it for every "no personal data in logs" assertion.
- `RateLimiting/RateLimitTestHost`: probe endpoint with a per-network rate limit and configurable remote address and settings for rate limiting and trusted proxy tests; `PermitLimit` and static `FillQuota(send)` sends exactly the permitted requests and expects `200`.
- Token test hosts: `Identity/TokenTestHost` (abstract base: database, `TestIssuer`, fake logging, probe endpoints, `UseToken`, `Send` (one request with its own bearer token, disposes the request, leaves the default headers alone), `ClearLogs`, `Logs`, `LogTexts`, the `/test/parent-only` and `/test/verified-parent-only` probes (`TokenTestHost.VerifiedParentOnly`, `MapVerifiedParentOnly`; the policy tests in `Identity/Parents/VerifiedParentPolicyTests`), and `Pair`, `Unpair`, `CreateParent`, `CreateDevice(familyId, existingId)` (optionally for an existing device ID) to create callers with valid tokens). `Identity/Parents/ParentTokenTestHost` and `Identity/Devices/DeviceTokenTestHost` derive from it and add only their services and probes. A host for another token kind derives from it too. `ProbeStartupFilter` maps test endpoints behind routing, authorization, and rate limiting for any host.
- `ParentTokenTestHost.Create(configure: ...)` applies extra test registrations after the parent test host's own configuration.
- Identity provider stand-ins: `Identity/Parents/TestIssuer` (signs tokens, serves discovery and keys; `TokenShape` varies claims), `IdentityProviderTestServices.UseIdentityProviderHandler`, `ProviderResponses`; `Identity/Devices/FakeMachineIdentityProvider` (in-memory `IMachineIdentities`, owns the device subject format), `Identity/Devices/ZitadelFake` (Zitadel HTTP endpoints for adapter tests).
- Area database helpers: `Identity/Parents/ParentDatabase` (direct SQL reads and races on `identity.parents`), `Families/FamilyMemberDatabase` (static `Add` and `Remove` of memberships in `families.family_members`; `Add` first inserts the family row into `families.families` too, idempotently, so `CrossFamily` keeps working without a prior `POST /families`).
- `Devices/RegisteredDevices.Register(host, familyId)` creates a family-scoped Device and its matching identity and token; `Create(familyId)` and `Save(services, device)` build and store a Device without a token.
- `Devices/PairingTestHost` starts the API with a fake clock and Kestrel, creates valid pairing requests, sends starts from chosen network addresses, and counts pairing rows.
- `Devices/ConfirmedPairings` claims a pairing and creates its fake provider identity, or claims it without an identity; `Find` reads the identity. It does not create a device registry row.
- Family scope: `Families/FamilyScopeTestHost` (token host with a scoped test `DbContext` and probe endpoints behind the family scope middleware) and `Families/CrossFamily` (request helpers that call an endpoint as a member of another family and as a device of another family and assert `404`). `CrossFamily.CreateMemberParent(familyId)` creates a parent that is a member of that family. Every family-scoped endpoint test uses `CrossFamily`.
- `Families/FamilyApi`: `CreateFamily(host)` creates a new owner and family through the API and returns the owner and family ID. Use `PostFamily`, `CreateRequest`, `GetRequest`, and `Read<T>` for individual requests and responses.

## E2E tests (`e2e/GameOver.IdentityProvider.E2ETests/`)

- `E2EStack`: shared HTTP, browser, settings, OIDC, Mailpit, and pacing setup.
- `StackProbe`: checks required settings and service reachability before browser setup.
- `IdentityProviderTest`: creates a fresh browser context per scenario.
- `RedirectCapture`: intercepts and validates authorization redirects.
- `LoginV2`: drives registration and sign-in on Login V2.
- `Accounts`: creates verified parents through Login V2 and Mailpit.
- `OidcClient`: discovers endpoints, builds PKCE requests, exchanges codes, and calls userinfo.
- `Mailpit`: polls for recipient-specific messages and extracts verification codes.
- `PasswordPacer`: spaces password submissions across the run.
- `E2ESettings`: reads required client settings and endpoint overrides.

## Other test projects

- `integration/GameOver.BuildingBlocks.IntegrationTests/`: `DataTestBase` (`CreateScope(params Guid[] familyIds)` for a parent, `CreateScopeWithoutFamilies()`, `CreateDeviceScope(params Guid[] familyIds)`, `CreateAnonymousScope()`; `Seed` writes through a scope of the items' families) and `TestModel/` (test `DbContext`s, entities, specifications, event handler, and `CommandProbe`, an EF command interceptor that records or holds commands) for building block persistence tests.
- `unit/GameOver.Families.UnitTests/Callers/`: `CallerResolverTests` and `FamilyScopeMiddlewareTests` (resolver and middleware behavior with substitutes).
- `unit/GameOver.BuildingBlocks.UnitTests/Http/StubHandler`: scripted `HttpMessageHandler` (respond, throw, custom behavior) that records requests.
- `unit/GameOver.Identity.UnitTests/Devices/`: `FakeMachineIdentities` (fails once before a chosen step, for retry tests), `InMemoryDeviceIdentities` (rows visible after `Commit`), `TestKeys` (RSA PEM keys).
- `unit/GameOver.Shared.Theming.UnitTests/`: `SourcePaths`, `Themes/RepositoryThemes`, `Themes/ThemeJsonBuilder`.

## Keeping this file current

- A PR that adds a reusable test helper, fake, or host, or moves one, updates this list in the same change. Test-local private helpers do not belong here.

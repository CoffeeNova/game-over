---
paths: "src/tests/**"
---

# Test infrastructure

Shared test code that already exists. Extend it instead of writing a parallel copy (workflow, Before coding, step 5). Paths are relative to `src/tests/`.

## Host integration tests (`integration/GameOver.Host.IntegrationTests/`)

- `GameOverFactory`: the running API host; takes a connection string and an `Action<IServiceCollection>` for test services.
- `PostgresFixture` (one container per run), `Migrations/MigratedDatabase` (a fresh database with every module's migrations), `Migrations/DatabaseInspector` (creates databases, reads migration state), `Migrations/HostProcess` (runs the built host as a process).
- `LogCapture`: text of a `FakeLogRecord` (message, values, exception, scopes) and its category check. Use it for every "no personal data in logs" assertion.
- Token test hosts: `Identity/TokenTestHost` (abstract base: database, `TestIssuer`, fake logging, probe endpoints, `UseToken`, `Send` (one request with its own bearer token, disposes the request, leaves the default headers alone), `ClearLogs`, `Logs`, `LogTexts`, the `/test/parent-only` probe, and `Pair`, `Unpair`, `CreateParent`, `CreateDevice` to create callers with valid tokens). `Identity/Parents/ParentTokenTestHost` and `Identity/Devices/DeviceTokenTestHost` derive from it and add only their services and probes. A host for another token kind derives from it too. `ProbeStartupFilter` maps test endpoints behind routing and authorization for any host.
- Identity provider stand-ins: `Identity/Parents/TestIssuer` (signs tokens, serves discovery and keys; `TokenShape` varies claims), `IdentityProviderTestServices.UseIdentityProviderHandler`, `ProviderResponses`; `Identity/Devices/FakeMachineIdentityProvider` (in-memory `IMachineIdentities`, owns the device subject format), `Identity/Devices/ZitadelFake` (Zitadel HTTP endpoints for adapter tests).
- Area database helpers: `Identity/Parents/ParentDatabase` (direct SQL reads and races on `identity.parents`), `Families/FamilyMemberDatabase` (static `Add` and `Remove` of memberships in `families.family_members`).
- Family scope: `Families/FamilyScopeTestHost` (token host with a scoped test `DbContext` and probe endpoints behind the family scope middleware) and `Families/CrossFamily` (request helpers that call an endpoint as a member of another family and as a device of another family and assert `404`). `CrossFamily.CreateMemberParent(familyId)` creates a parent that is a member of that family. Every family-scoped endpoint test uses `CrossFamily`.

## Other test projects

- `integration/GameOver.BuildingBlocks.IntegrationTests/`: `PersistenceTestBase` (`CreateScope(params Guid[] familyIds)` for a caller with those families, `CreateAnonymousScope()` for none) and `TestModel/` (a test `DbContext`, entity, specifications, and event handler) for building block persistence tests.
- `unit/GameOver.Families.UnitTests/Callers/`: `CallerResolverTests` and `FamilyScopeMiddlewareTests` (resolver and middleware behavior with substitutes).
- `unit/GameOver.BuildingBlocks.UnitTests/Http/StubHandler`: scripted `HttpMessageHandler` (respond, throw, custom behavior) that records requests.
- `unit/GameOver.Identity.UnitTests/Devices/`: `FakeMachineIdentities` (fails once before a chosen step, for retry tests), `InMemoryDeviceIdentities` (rows visible after `Commit`), `TestKeys` (RSA PEM keys).
- `unit/GameOver.Shared.Theming.UnitTests/`: `SourcePaths`, `Themes/RepositoryThemes`, `Themes/ThemeJsonBuilder`.

## Keeping this file current

- A PR that adds a reusable test helper, fake, or host, or moves one, updates this list in the same change. Test-local private helpers do not belong here.

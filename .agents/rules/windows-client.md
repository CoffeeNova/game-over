---
paths: "src/windows/**, src/tests/*/GameOver.Windows.*/**"
globs:
  - "src/windows/**"
  - "src/tests/*/GameOver.Windows.*/**"
---

# Windows client rules

- The service is the only authority. The agent may display, report idle time, and forward requests. It must never be able to grant time, change policy, or disable enforcement.
- Projects mirror server module layers ([ADR-0014](../../docs/architecture/decisions/0014-clean-architecture-modules.md) Windows client): logic and ports in `GameOver.Windows.Application` (`net11.0`, no Windows APIs), adapters in `.Infrastructure`, host in `.Service`. The agent references only `.Contracts` and `GameOver.Shared.Theming`.
- Read Windows sessions only through `ISessionTracker` (`Current` or `Watch`). Never store a copy of the session state: a stale one means free or lost time. Check `StateAge` before trusting it: null means never read, which is not "nobody is signed in".
- Start and end agents only through `IAgentSupervisor`; no other code calls `IAgentProcesses` or `IRunningProcesses` ([ADR-0005](../../docs/architecture/decisions/0005-windows-client-service-agent.md)).
- Use the shared policy engine for all "time left / allowed now" decisions. No duplicate logic in the service or agent.
- Time accounting uses `QueryUnbiasedInterruptTime` (monotonic, excludes sleep) plus server time from the last sync. Never use the device wall clock or time zone for limits. Read it through `IUnbiasedClock`.
- Identify users by SID, never by user name.
- Local state: SQLite in the service's data root with an ACL for SYSTEM and Administrators only. Credentials protected with DPAPI under LocalSystem (user scope) through `ICredentialProtection` ([ADR-0030](../../docs/architecture/decisions/0030-windows-client-local-storage.md)). State protected with HMAC.
- Data access ([ADR-0030](../../docs/architecture/decisions/0030-windows-client-local-storage.md), decision 4): change aggregates through `IRepository<T>`. The command handler, or the hosted service that runs an operation without a command, calls `IUnitOfWork.SaveChanges` once, at the end; repositories and the services it calls, such as `IDeviceCredentials`, never commit. One operation is one scope: a singleton or hosted service creates a scope per operation, never keeps a repository, unit of work, or `LocalDbContext`, and discards a scope whose `SaveChanges` failed. A hosted service that must survive a full disk runs the operation through `ILocalDatabaseGuard` and logs only the SQLite error code, never the exception: its message can contain a SID.
- Device identity ([ADR-0024](../../docs/architecture/decisions/0024-external-identity-provider.md)): the service generates the device's RSA key pair on the PC; the private key never leaves the PC and no code sends or logs it. Tokens come from the identity provider with the JWT profile grant; the provider's endpoint and scopes come from the pairing response or configuration, never hard-coded.
- Every hosted or background service observes its stopping token (`stoppingToken`, or the `StopAsync` token) and finishes within the 10-second shutdown timeout; the timeout only abandons work that ignores it.
- A hosted service lets an unexpected exception escape: the host then ends and Windows restarts the service ([ADR-0030](../../docs/architecture/decisions/0030-windows-client-local-storage.md), decision 3). It never calls `Environment.Exit` and never reports to the service control manager; only `ServiceConnection` does.
- The data root is `%ProgramFiles%\GameOver\data` from `SpecialFolder.ProgramFiles` and is never configurable. The service never reads, writes, or cleans up in a folder where standard users can create entries (`%ProgramData%`, user profiles, temp). Configuration comes only from `appsettings.json`, `appsettings.{Environment}.json`, `appsettings.machine.json`, and the command line, never from environment variables. RedirectionGuard, the connection to the service control manager, the data root rule, and the lock run in this order before the host is built; an existing data root is checked, never repaired.
- Named pipe: explicit ACL; validate the connecting process before trusting messages.
- Offline-first: every network call may fail; queue and retry with idempotent IDs.
- Outbound HTTP ([ADR-0029](../../docs/architecture/decisions/0029-windows-client-server-connection.md)): adapters send HTTP only through `[FromKeyedServices(name)] IApiClient`, one named client per host registered with `AddApiClient(name)`, with an `ApiRequest` that names its `Operation`, and branch on the `ApiResponse` union; never inject `IHttpClientFactory` or `HttpClient` into an adapter. Body, JSON, and token support goes into `ApiClient`, not into the adapter that first needs it. Retries may use `Microsoft.Extensions.Http.Resilience`, only in `.Infrastructure`; never reference a `Polly*` package or `Microsoft.Extensions.Http.Polly`, and use its types only in the `Http` folder and its tests ([ADR-0025](../../docs/architecture/decisions/0025-outbound-http-api-client.md)).
- P/Invoke: use source-generated `LibraryImport`, check every return value, cover with tests where possible.
- Test session edge cases for every enforcement change: fast user switching, lock/unlock, sleep/hibernate, reboot, RDP, agent killed, network loss, clock change.
- UI uses theme tokens only, no literal colors or sizes.
- Do not change or weaken the architecture tests in `src/tests/fitness/GameOver.ArchitectureTests/` without a new or updated ADR ([ADR-0014](../../docs/architecture/decisions/0014-clean-architecture-modules.md) Enforcement). When one fails, fix the code.

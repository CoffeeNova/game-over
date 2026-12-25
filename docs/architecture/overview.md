# Architecture Overview

Status: Draft, owner decisions incorporated, pending final approval. Product name: **Game Over**. Code name for namespaces, paths, and identifiers: `GameOver`. Repository: `game-over`.

This document is the architecture source of truth. Decisions are recorded as ADRs in [decisions/](decisions/). Security and privacy are in [security-and-privacy.md](security-and-privacy.md), hosting costs in [cost-model.md](cost-model.md), hosting and scaling in [deployment.md](deployment.md).

## 1. Intent

A free parental-control product that joins parents' and children's devices (desktop and mobile) into one family group. Parents control how long a child uses a device, when, and later which apps. The product is free, so hosting cost is a first-class constraint.

The MVP proves the core value on one platform: **screen time control on Windows 11 PCs, per Windows user account, managed remotely by parents through a cloud service.** The MVP release target is a **closed beta for about 10 families in the EU**.

## 2. Goals, non-goals, anti-goals

Goals (MVP):

- Parents create an account with email and password or with a common external provider (Google, Microsoft), recover access if they lose it, and create a family group. A second parent can join as an administrator.
- Parents pair Windows 11 PCs with the family and map each Windows user account on a PC to a child profile. Several children can share one PC, each with their own Windows account.
- Parents set daily time limits and allowed hours per child, choose whether the limit is shared across all the child's PCs or applies per PC, see remaining time and usage, grant extra time remotely.
- The Windows client updates itself automatically from the first release.
- The Windows client enforces the rules reliably, including offline, and resists common bypass attempts by a child with a standard (non-admin) Windows account.
- The UI design is easy to change and the theme can be switched at runtime without restart.
- The backend is containerized, portable between clouds, and costs at most **$20/month for all Game Over resources (dev and prod together)** for up to ~10 families.

Non-goals (MVP):

- App blocking, web filtering, screenshots, location tracking.
- Mobile apps (parent or child). The parent web panel must work in a mobile browser.
- Family chat (planned post-MVP, the data model must not block it).
- Custom or AI-generated images on the "time is up" screen (planned post-MVP).
- Public launch requirements beyond what a closed beta needs (full legal review, public code signing, MFA enforcement).
- Protection against a child who has Windows administrator rights, boots another OS, or has physical access to firmware settings. These are documented as out of scope and mitigated by onboarding guidance.

Anti-goals (a failure even if it works):

- Collecting more data about children than needed for time control. No window titles, URLs, keystrokes, or screenshots in the MVP.
- Monthly hosting cost above $20 for Game Over, or application code that requires a cloud-proprietary service to function.
- Lock-in to a cloud-proprietary runtime service (Cosmos DB, Azure SignalR, Azure Functions) without an explicit ADR.
- A client that blocks a child from the PC because the server is down or the network is gone, when the child still has time left.

## 3. Constraints

| Constraint | Source |
|---|---|
| Game Over hosting cost <= $20/month (dev and prod together) at <= 10 families, inside a $50/month Azure credit shared with the owner's VM | Owner |
| All server-side services run in Docker containers, portable to any cloud | Owner |
| Start on Azure (existing subscription) | Owner |
| One developer plus AI agents, one Git repository | Owner |
| Public GitHub repository under AGPL-3.0-or-later; dependencies only from the compatible allowlist ([ADR-0011](decisions/0011-license-agpl.md)) | Owner |
| Complex domain logic lives in backend code, not in the database | Owner |
| Easy future scaling as users grow | Owner |
| Strong security, authentication, and privacy of customer data | Owner |
| Target market is the EU: GDPR applies, personal data is hosted in the EU. Russia is out of scope | Owner, [security-and-privacy.md](security-and-privacy.md) |
| MVP release is a closed beta for about 10 families | Owner |
| Code signing must be free: self-signed certificate pinned by the client | Owner, [cost-model.md](cost-model.md) |

## 4. Approaches considered

| Approach | Game Over $/month | Verdict |
|---|---|---|
| A. Container Apps in our own VNet + PostgreSQL on the owner's VM over the private network | ~69 | Rejected: load balancer and public IPs per environment |
| **A'. Container Apps without own VNet + PostgreSQL on the owner's VM, TLS with client certificates** | **~18** | **Chosen** ([ADR-0018](decisions/0018-azure-container-apps-shared-vm-postgresql.md)) |
| B. App Service B1 Linux + PostgreSQL on the owner's VM over VNet integration | ~13.5 | Rejected by the owner (stay on a container platform); fallback |
| C. Container Apps + Azure Database for PostgreSQL Flexible B1ms | ~32-34 | Rejected: over budget |

The owner chose A': a managed container platform with revisions and scale to zero, and an internet-reachable database with strong authentication accepted for the MVP. The earlier single-VM Docker Compose design ([ADR-0003](decisions/0003-single-vm-docker-compose.md)) is superseded. Details in [deployment.md](deployment.md).

## 5. System context

```mermaid
flowchart LR
    Parent[Parent<br/>browser on PC or phone] -->|HTTPS| Web
    Parent -->|sign-in pages| Idp[Identity provider<br/>Zitadel, hosting decided in E02-F05-S07]
    subgraph Env[Azure Container Apps environment, dev and prod each]
        Web[web app<br/>panel host: SPA files + BFF]
        Api[api app<br/>ASP.NET Core modular monolith<br/>REST + SignalR]
        Backup[backup job, prod]
        Cleanup[cleanup job, hourly]
        Web --> Api
    end
    Web -->|OIDC code + PKCE| Idp
    Api -.->|signing keys| Idp
    subgraph VM[Owner's VM]
        Db[(PostgreSQL container)]
    end
    Api -->|TLS + client cert| Db
    Backup --> Db
    Cleanup --> Db
    Backup -->|nightly encrypted dump| Blob[(Azure Blob Storage)]
    Api -->|SMTP| Mail[Transactional email provider]
    Api -.-> Obs[Application Insights]
    KV[Key Vault] -.->|secrets| Env
    subgraph PC[Child's Windows 11 PC]
        Svc[Windows Service<br/>LocalSystem]
        Agent1[Session agent<br/>child A]
        Agent2[Session agent<br/>child B]
        Svc <-->|named pipe| Agent1
        Svc <-->|named pipe| Agent2
    end
    Svc -->|HTTPS REST + WebSocket| Api
    Svc -->|JWT profile grant| Idp
```

## 6. Components

### 6.1 Backend: modular monolith ([ADR-0001](decisions/0001-modular-monolith.md))

One ASP.NET Core process (.NET 11, [ADR-0012](decisions/0012-dotnet-11-csharp-15.md)) in one container. Modules have explicit boundaries: each owns its tables and exposes an internal interface; no module reads another module's tables.

| Module | Responsibility |
|---|---|
| Identity | Our parent and device IDs mapped to subjects of the external identity provider, which handles sign-in, registration, email verification, password reset, external login, MFA, and all token issuance ([ADR-0024](decisions/0024-external-identity-provider.md)). Device identities: machine identities at the provider with key pairs generated on the PCs |
| Families | Family groups, membership, roles (Owner, Admin), invitations, child profiles |
| Devices | Device pairing, device registry, Windows account to child mapping, device status, unpairing |
| Policies | Screen time rules per child, versioning, extra time grants, time requests |
| Usage | Ingestion of usage intervals from devices, daily aggregates, reports, retention |
| Security | Tamper events, audit log |
| Notifications | Email (templates, bounded in-memory queue, SMTP sender; other modules call it only through `GameOver.Notifications.Contracts`) and in-app notifications to parents |
| Realtime | SignalR hub, connection groups per family and per device ([ADR-0004](decisions/0004-self-hosted-signalr.md)) |

Cross-module communication is in-process: synchronous calls through interfaces in each module's `Contracts` project, and integration events, which are stored in an outbox with the change, delivered in-process after the commit, and delivered again by the hourly `cleanup` job after a failure ([ADR-0031](decisions/0031-transactional-outbox.md)). Domain events stay inside their module. The Realtime module subscribes to integration events and pushes nudges. When the system is split later, a message broker replaces the in-process delivery; module code stays the same.

Scheduled work (deleting expired pairings and removed device accounts, delivering integration events that failed, later retention jobs) runs as host commands in container jobs, not inside the API process ([ADR-0022](decisions/0022-scheduled-jobs-as-container-jobs.md)). Parents sign in, register, verify their email, and reset their password on the pages of the identity provider (Zitadel Login V2), so our clients never collect passwords ([ADR-0024](decisions/0024-external-identity-provider.md)). The integration uses only standard OpenID Connect and JWT, so a built-in or hosted provider can replace Zitadel through configuration and one adapter; the API's own identity pages ([ADR-0023](decisions/0023-identity-pages-on-api.md)) apply only to a built-in provider.

Inside a module, code follows Clean Architecture layers (Domain, Application, Infrastructure, Api, Contracts as separate projects) with vertical slices in Application, Mediator for commands and queries, own dispatchers for domain and integration events, and a generic repository with specifications over EF Core ([ADR-0014](decisions/0014-clean-architecture-modules.md)).

API style: REST with JSON, versioned under `/api/v1`, described by a committed OpenAPI document that CI checks for breaking changes; only additive changes within a version ([ADR-0017](decisions/0017-independent-web-panel.md)). Contracts (DTOs) live in a shared project used by the server, the web panel, and the Windows client.

### 6.2 Database: PostgreSQL ([ADR-0002](decisions/0002-postgresql.md))

PostgreSQL in a container, accessed through EF Core (Npgsql). One database, one schema per module. Flexible data (policy rules, theme preferences) is stored as JSONB. Business rules live in code; the database provides transactions and basic integrity (keys, uniqueness).

### 6.3 Edge: Container Apps ingress

Each app has its own ingress with TLS and free managed certificates ([ADR-0018](decisions/0018-azure-container-apps-shared-vm-postgresql.md)): the parent web panel's domain points to the panel host (`web`); the Windows client reaches `/api` and `/hubs` (WebSocket) on the `api` app and the token endpoint of the identity provider. The identity provider has its own domain; where it runs for `dev` and `prod` is decided in E02-F05-S07 ([ADR-0024](decisions/0024-external-identity-provider.md)). Windows client update artifacts are served on our own domain (host decided in E12-F03).

### 6.4 Parent web panel ([ADR-0007](decisions/0007-blazor-wasm-web-panel.md), [ADR-0016](decisions/0016-web-panel-bff.md), [ADR-0032](decisions/0032-web-panel-structure.md))

Blazor WebAssembly SPA, responsive so it works on phones, served by its own panel host: a small ASP.NET Core application in its own container that acts as a backend for frontend. The panel host signs the parent in with OAuth 2.0 authorization code flow with PKCE against the identity provider ([ADR-0024](decisions/0024-external-identity-provider.md)), keeps the tokens in an encrypted HttpOnly cookie, and forwards the SPA's API and SignalR calls to the API with the access token. No token reaches browser scripts, and the API stays stateless and unaware of the panel. The panel is developed and deployed independently of the backend ([ADR-0017](decisions/0017-independent-web-panel.md)): it holds no domain logic and shows values the API computes. Receives live updates (device status, remaining time, time requests) via SignalR. The component library is designed so a future mobile parent app can reuse it through .NET MAUI Blazor Hybrid.

### 6.5 Windows client ([ADR-0005](decisions/0005-windows-client-service-agent.md), [ADR-0006](decisions/0006-avalonia-agent-ui.md))

Two processes, both .NET 11:

- **Service** (Windows Service, LocalSystem). The authority on the PC. Tracks sessions, accounts time per Windows account (by SID), evaluates policy, enforces, stores state, syncs with the server, launches and supervises agents, detects tampering. Has no UI.
- **Agent** (Avalonia, one instance per interactive user session, launched by the service into the session). Shows remaining time in the tray, warnings, the "time is up" overlay, the "request more time" button, the local parent PIN prompt, theme selection. Detects user idle time, which can only be measured inside the session. Holds no authority: if it is killed, the service still enforces.

Shared libraries:

- **Policy engine** (`GameOver.Shared.Policy`, time zone rules from NodaTime, [ADR-0028](decisions/0028-nodatime-time-zone-rules.md)). Pure, deterministic evaluation of "how much time is left and is use allowed now" from rules, usage, grants, and time. Used by both the service (enforcement) and the server (display through the API; the web panel does not run it), so the parent sees exactly what the PC enforces.
- **Contracts** shared with the server.
- **Theming** shared with the web panel ([ADR-0009](decisions/0009-design-tokens-theming.md)).

Start and end of the service ([ADR-0030](decisions/0030-windows-client-local-storage.md)): the process connects to the Windows service control manager before it checks the data root, takes the single-instance lock, and builds the host. It ends normally only when Windows asked it to stop or the PC shuts down. Every other end, at the start or later, is a failure: the reason goes to the Event Log and the process exits without reporting a stop, so that the recovery actions of Windows restart it.

Local storage ([ADR-0030](decisions/0030-windows-client-local-storage.md)): SQLite file `gameover.db` in the data root `%ProgramFiles%\GameOver\data\`, where standard users cannot create anything. At every start (and in the developer install script) one rule checks that folder: a missing folder is created with an ACL that grants access only to SYSTEM and Administrators; a folder that is a link, has another owner, or has other permissions is rejected and the service does not start. The process enables RedirectionGuard first. The device credential is protected with DPAPI under the LocalSystem account (user scope, no extra entropy). State integrity protected with an HMAC.

Paths: binaries and the `appsettings.json` of the build live in `%ProgramFiles%\GameOver\`, in separate subfolders `service\` and `agent\`, because each is published with its own dependencies (both written by the installer only, so the agent path check can trust them). The data root is the third subfolder, `%ProgramFiles%\GameOver\data\`. Machine-level overrides are in `appsettings.machine.json` there (optional, written by an administrator), logs in its `logs\` folder (written by the service), next to the SQLite file. The data root comes from `Environment.SpecialFolder.ProgramFiles`, not from configuration, so no configuration file can redirect logs or the database. `%ProgramData%` is not used, because standard users can create entries there. Per-user folders such as `%LOCALAPPDATA%` are not used: the child can write them and they belong to one profile, while the service serves the whole machine.

Configuration sources, in order: `appsettings.json`, `appsettings.{Environment}.json` (optional, the environment is `Production` unless `--environment` is given), `appsettings.machine.json`, then command-line arguments. Environment variables and user secrets are not read, because a user can influence them. The service reaches the server at `Server:BaseUrl`, which is required and must be `https` outside `Development` ([ADR-0029](decisions/0029-windows-client-server-connection.md)).

Session tracking ([ADR-0005](decisions/0005-windows-client-service-agent.md)): the service keeps in memory which Windows sessions have a signed-in user, their SID, which one is the active console session, and which are locked. A session change notification is only a signal: each one, and a periodic timer, makes the service read the full state from Windows, so the order of notifications does not matter and a lost one is repaired. The interval is `Sessions:RefreshInterval` (default 30 seconds, 5 seconds with `--console`, which gets no notifications; valid from 1 second to 1 minute). An unknown lock state keeps the last known one for 2 minutes, then counts as locked.

Time accounting ([ADR-0005](decisions/0005-windows-client-service-agent.md)): every 5 seconds and on every session change the service adds the time since the previous step to the open usage interval of the counting account and saves it in the local database. Counted accounts are the ones in the local table `controlled_accounts`, filled by sync. A failure of the local database does not end the service; the time of that step is lost.

Time and day ([ADR-0010](decisions/0010-offline-first-sync.md)): the service computes the current time from a UTC anchor plus the uptime of Windows, which counts through sleep, and the family's date from the family time zone. After a start the anchor is the later of the PC's clock and the last known moment in the local database, and the time is unverified until server time arrives; usage recorded until then in this run is moved to the real time.

Agent launch ([ADR-0005](decisions/0005-windows-client-service-agent.md)): the service starts one agent in every session with a signed-in user, as that user, from the `agent\` folder. An agent that exits is started again after 1, 2, 5, and then every 10 seconds; after a run of 60 seconds the delays start from 1 second again. The agent ends with its session and with the service, and agents left by a crashed service are ended before the first start. With `--console` the service starts no agents.

IPC: named pipe with an ACL. The service verifies the connecting process (executable path and Authenticode signature, see open question on code signing in [cost-model.md](cost-model.md)).

### 6.6 Theming ([ADR-0009](decisions/0009-design-tokens-theming.md))

Themes are defined once as design tokens (colors, typography, radii, spacing, illustrations) in JSON. A build step generates CSS custom properties for the web panel and Avalonia resource dictionaries for the agent. Switching a theme swaps the active token set at runtime in both clients, no restart. The MVP ships with at least three themes (light, dark, one playful theme for children). The theme format allows themes to be delivered from the server later without a client release. Token naming, catalog, file format, and build integration: [theming.md](theming.md).

## 7. Domain model (MVP)

```mermaid
erDiagram
    ParentAccount ||--o{ FamilyMember : "is"
    Family ||--o{ FamilyMember : has
    Family ||--o{ Invitation : has
    Family ||--o{ ChildProfile : has
    Family ||--o{ Device : owns
    Device ||--o{ DeviceAccount : "has Windows accounts"
    ChildProfile ||--o{ DeviceAccount : "mapped to"
    ChildProfile ||--|| Policy : has
    ChildProfile ||--o{ TimeGrant : receives
    ChildProfile ||--o{ TimeRequest : sends
    DeviceAccount ||--o{ UsageInterval : records
    Device ||--o{ TamperEvent : reports
```

| Entity | Key fields | Notes |
|---|---|---|
| ParentAccount | email, password hash (optional), external logins, display name, locale, theme | Children have no accounts and no email |
| Family | name, time zone | Time zone defines the day boundary for limits |
| FamilyMember | family, parent, role (Owner, Admin) | Several admins allowed. Owner can delete the family |
| Invitation | family, email, token hash, expiry, status | Single use |
| ChildProfile | family, display name, avatar | No birth date, no surname (data minimization) |
| Device | family, name, platform, OS and client version, creation time | Provider subject stays in Identity; last seen is planned for E04-F03 |
| DeviceAccount | device, Windows SID, account display name, is-admin flag, child profile (nullable), removal time (nullable) | Unmapped accounts (parents) are not controlled; deleted 90 days after removal from the PC |
| Policy | child, version, shared limit per weekday, device limits per weekday for each PC of the child, rules (JSONB) | Rules: allowed time windows per weekday |
| PolicyVersion | child, version, the limits as above, time of the change, parent (none for a reset), reason | One per version, the current one included, never changed |
| TimeGrant | child, date, minutes, target: one PC or all PCs, granted by | Extra time for one day |
| TimeRequest | child, device, minutes, status, decided by | Child asks, parent approves or declines |
| UsageInterval | device account, start, end | Idempotent upload, retained 90 days, then only daily aggregates |
| TamperEvent | device, type, details, time | |
| ParentPin | family, label, slow hash, created by, created at | Several PINs per family (for example one per parent, one for a grandparent), managed by any Admin, synced to devices. Up to 10 per family |
| AuditLog | actor, action, target, time | All parent actions that change rules or membership |

Each PC of a child has its own daily limit per weekday (device limit), and a shared daily limit per weekday covers the sum of the child's time on all PCs; both are 0 to 1440 minutes or unlimited and default to unlimited. On a PC the child gets the smaller of the two remainders. Shared usage is the **sum of per-device time**: if a child uses two PCs at the same time, both count. Each PC enforces using its local usage plus per-device daily totals of the child's other PCs received from the server in the sync payload (totals, not intervals); small overruns caused by sync delay are accepted (eventual consistency). A grant targets one PC or all PCs: a grant for all PCs raises the shared limit and every device limit, a grant for one PC raises that PC's device limit and the shared limit, so that PC gets the full granted minutes. Grants never change an unlimited limit ([ADR-0027](decisions/0027-device-and-shared-daily-limits.md)).

Allowed time windows apply on every PC of the child; extra time grants apply as described above.

## 8. Key flows

### 8.1 Device pairing (machine identity at the identity provider, [ADR-0024](decisions/0024-external-identity-provider.md))

1. Parent installs the client on the PC (requires admin rights, the parent's account).
2. The service generates an RSA key pair, starts pairing at the API with the public key, and the installer or agent shows a short code and URL.
3. Parent opens the URL in the web panel (already logged in), enters the code, checks the preview (start time, OS and client version reported by the PC), names the device, confirms the family.
4. The API creates the device and registers the public key as the device's machine identity at the identity provider, with the family as metadata. The service gets short-lived access tokens from the provider with its key (JWT profile grant); the private key is protected with DPAPI and never leaves the PC.
5. The service uploads the list of local Windows accounts (SID, name, is-admin). The parent maps accounts to child profiles. The web panel warns if a mapped child account is an administrator.

### 8.2 Policy change (push as nudge, [ADR-0010](decisions/0010-offline-first-sync.md))

1. Parent edits rules; the API stores a new policy version, which records who changed what and when. The general audit log (E03-F06) is separate.
2. Realtime sends a `SyncRequired` nudge to every device of the family over SignalR.
3. Each device calls `GET /api/v1/devices/me/sync`, receives current policies, grants, family time zone, server time, and per-device daily totals of the child on other PCs.
4. Devices also sync on a timer (every 5 minutes) and at startup, so a lost nudge only delays changes.

### 8.3 Time accounting and enforcement

- The service counts time only for the active console session of a mapped account that is unlocked and not idle (idle reported by the agent, default threshold 5 minutes, configurable per family later).
- Time is stored as intervals of at most about 5 minutes per account. A crash loses at most one 5 second step. When the Windows sessions cannot be read for over 2 minutes, counting stops and a warning is logged ([ADR-0005](decisions/0005-windows-client-service-agent.md)).
- A remote desktop session is never the active console session, so its time is not counted. This is an accepted limitation: a parent must have allowed remote sign-in, and the device the child connects from is the one to control.
- Time is measured with a monotonic clock that is not affected by wall clock changes or sleep (`QueryUnbiasedInterruptTime`). The day boundary uses the family time zone and server time from the server, never the device time zone. After a start and until server time arrives, the PC's clock is used. Usage is divided by day when it is summed ([ADR-0010](decisions/0010-offline-first-sync.md)).
- Warnings at 15, 5, and 1 minutes remaining.
- At zero, or outside allowed hours: the agent shows a full-screen overlay with "request more time" and "parent PIN" options. If the agent is not responding while use is not allowed, the service logs the session off after a short grace period (`WTSLogoffSession`).
- A child logging on without time left gets the overlay immediately, then logoff after the grace period.

### 8.4 Extra time and time requests

- Parent grants extra time from the web panel: stored as a TimeGrant, pushed via nudge.
- Child presses "request more time" in the overlay or the tray: agent → service → API → parents see it live in the web panel and get an email. Approval creates a TimeGrant.
- Offline fallback: parent enters one of the family's PINs on the PC to unlock for a chosen duration. PIN hashes (slow password hash) are synced to devices and stored in the service's protected state, unreadable for standard users. Attempts are rate limited and reported as tamper events after repeated failures. A PIN unlock creates a local TimeGrant with source `Pin` and the ID of the PIN used, targeting the PC it was entered on, uploaded on the next sync and written to the audit log. It counts like any other grant.

### 8.4a Overlay strength

The overlay is a topmost, full-screen, borderless window that re-asserts focus and covers all monitors. It is not a secure desktop. If the child gets around it (task switching, killing the agent), the service backstop applies: when use is not allowed and the agent does not confirm the overlay is shown, the session is logged off after the grace period.

### 8.5 Offline behavior

The service enforces the last known policy indefinitely. Usage intervals and events are queued locally and uploaded when the connection returns. Server outage never blocks a child with time left.

### 8.6 Client updates

- The service updates itself and the agent. A separate updater executable, started by the service as SYSTEM, stops the service, runs the MSI silently, and starts the service again.
- The service polls an update manifest every 6 hours and on nudge. The manifest is a JSON file signed with an Ed25519 release key; the public key is compiled into the service. The manifest lists version, MSI URL, SHA-256 hash, and minimum supported version.
- Before installing, the updater verifies the manifest signature, the MSI hash, and the MSI Authenticode signature against the pinned publisher certificate. The publisher certificate is self-signed (owner decision: no paid signing). Verification checks the signature cryptographically and compares the signer with a list of trusted signer identities shipped in the client; it does not rely on the Windows trust chain alone. The list changes only through a signed update, which allows a later move to a trusted certificate (for example SignPath Foundation, see [cost-model.md](cost-model.md) section 5) and certificate renewals. Windows SmartScreen shows a warning at first install; the onboarding guide explains it.
- The MSI installs to Program Files (writable only by administrators). The service's IPC check validates the agent path and signer, not a hash, so updates do not break it.
- The release key is kept offline or in CI secrets, never on the server. A compromised server can only serve old signed manifests, not new code. Rollback protection: the service refuses manifests with a version lower than the installed one.
- Failed updates roll back automatically ([ADR-0026](decisions/0026-client-update-rollback.md)). Before installing, the updater keeps the MSI of the installed version and a copy of the local database in a protected folder under `%ProgramFiles%\GameOver\data\`. After the install the new service must start and complete one sync within 10 minutes (or, while the server is unreachable, report itself healthy locally); otherwise the updater reinstalls the kept MSI after verifying its hash and signer. The rollback is local, never driven by a manifest, and the failed version is not retried until a newer one is offered. Local schema changes stay compatible with the previous release.

### 8.7 Account recovery

- Account recovery is mandatory (owner decision).
- Password reset by email link (single use, short expiry), offered by the identity provider ([ADR-0024](decisions/0024-external-identity-provider.md)). Parents who sign in with Google or Microsoft recover through that provider.
- External logins link to an existing account only when the provider reports a verified email that matches; otherwise linking requires signing in to the existing account first. With Zitadel this is a linking setting to verify (E02-F04).
- A parent who lost access to their email is recovered through the other Admin of the family, who can remove and re-invite them. A family with a single Owner who lost email access is recovered only through a manual support process (documented runbook, identity verification). The product recommends adding a second parent as Admin.

## 9. Scaling path (summary)

Full detail in [deployment.md](deployment.md).

| Stage | Trigger (indicative) | Change |
|---|---|---|
| 0 | MVP, <= tens of families | Container Apps, one prod `api` replica, PostgreSQL on the owner's VM |
| 1 | CPU or memory pressure on `api` | Larger `api` size (owner approval for budget) |
| 2 | Need for availability or more than one API instance | Two or more `api` replicas with a Redis backplane or Azure SignalR; managed or dedicated PostgreSQL (needs owner approval) |
| 3 | Realtime load dominates | Split Realtime module into its own container, message broker between modules |

Rules that keep this path open: stateless API (no local files, no in-memory session state except SignalR connections), configuration only through environment variables (local development also reads user secrets, [ADR-0019](decisions/0019-local-development-configuration.md)), all background jobs safe to run on several instances (database-based locking), no direct module-to-module table access.

## 10. Repository layout

```
/AGENTS.md                  AI agent entry point
/.agents/                   AI agent documentation and rules
/docs/                      Project documentation (this folder)
/src/                       .NET workspace: solution, filters, global.json, MSBuild props; run dotnet here
/src/server/                API host and modules
/src/web/                   Blazor WebAssembly parent panel
/src/windows/               Windows client: layers per ADR-0014, service, agent, installer
/src/shared/                Contracts, policy engine, theming tokens
/src/tests/                 Tests by category: unit/, integration/, e2e/, fitness/
/deploy/                    Bicep, PostgreSQL compose for the VM, Dockerfiles, dev compose
/build/                     CI and build scripts
/bruno/                     Bruno API collection for manual calls
```

Details and naming rules: [ADR-0021](decisions/0021-repository-layout.md).

## 11. Decided by the owner

- Cloud-backed product from the MVP, not local-only.
- Containers everywhere on the server side, start on Azure, keep portability.
- Hosting budget $20/month for all Game Over resources (dev and prod together), sized for <= 10 families at launch.
- Hosting on Azure Container Apps with PostgreSQL on the owner's VM, reachable over the internet with TLS and client certificates; separate `dev` and `prod` resource groups; nightly prod backups ([ADR-0018](decisions/0018-azure-container-apps-shared-vm-postgresql.md)).
- PostgreSQL; domain logic in backend code.
- SignalR inside the API process, modular monolith in one container.
- Target market EU (GDPR, EU hosting). Russia out of scope.
- MVP release target: closed beta for about 10 families.
- Code signing: free only (self-signed, pinned).
- Each PC of a child has its own daily limit, and a shared daily limit covers all PCs of the child; both default to unlimited ([ADR-0027](decisions/0027-device-and-shared-daily-limits.md)).
- Several PINs per family.
- Client auto-update from the first release.
- MFA not required for the closed beta, required for public launch.
- Account recovery is mandatory. External login with common providers (Google first).
- Parents and devices authenticate with Zitadel as the one external OpenID Connect provider, developed locally first; the integration stays provider-neutral so a built-in or hosted provider can replace it ([ADR-0024](decisions/0024-external-identity-provider.md)).
- "Time is up" screen with custom or AI-generated images: post-MVP.
- Hosting cost and sizing spike (E01-F02-S01) before prod is created.

## 12. Decided by the architect (owner may override)

- Prod is created before the first external family joins; changes on the owner's VM and in its resource group only by runbook; telemetry exporter chosen in the host composition ([ADR-0018](decisions/0018-azure-container-apps-shared-vm-postgresql.md)).
- PCs are machine identities at the identity provider with key pairs generated on the PC; the API issues the pairing codes. The Identity module owns parent and device IDs and maps the provider's subjects to them ([ADR-0024](decisions/0024-external-identity-provider.md)).
- Blazor WebAssembly for the parent panel; Avalonia for the Windows agent.
- Design tokens as the single theme source.
- Shared limit usage is the sum of per-device time, with eventual consistency ([ADR-0027](decisions/0027-device-and-shared-daily-limits.md)).
- Family time zone as day boundary.
- English and Russian UI from the start (resource files), more languages later.
- PINs are labeled, up to 10 per family; PIN unlocks are audited grants that record the PIN used.
- Overlay as a topmost window, backed by service logoff.
- Update security: signed manifest (Ed25519) plus pinned self-signed publisher certificate.
- External providers in the MVP: Google and Microsoft. Apple and others later.
- Recovery through password reset, the external provider, or the second Admin; manual support runbook as last resort.
- Hosting region: Azure North Europe.

## 13. Left to the builder

- Exact project and namespace names inside `/src` beyond the module structure in [ADR-0014](decisions/0014-clean-architecture-modules.md).
- Logging library and format (structured JSON to stdout is required).
- Choice of free uptime monitor and transactional email provider within the budget.
- Native AOT versus self-contained single-file publishing for the Windows client, decided by a spike.
- Exact grace periods, warning thresholds, and sync intervals (defaults above).

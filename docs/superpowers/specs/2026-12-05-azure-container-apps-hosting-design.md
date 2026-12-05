# Hosting on Azure Container Apps with PostgreSQL on the existing VM

Supersedes the hosting part of [ADR-0003](../../architecture/decisions/0003-single-vm-docker-compose.md). Prices: [Azure Retail Prices API](https://prices.azure.com/api/retail/prices), region North Europe, pay-as-you-go, retrieved 2026-12-05, 730 hours per month.

## Intent

The owner does not want Game Over on a self-managed VM with Docker Compose (ADR-0003): it cannot use Azure Key Vault and Application Insights natively, leaves container rollout and revision rotation to us, and is closer to on-premises than to a cloud product. The owner wants to stay with containers on a managed container platform and plans to stay on Azure for a long time; quick moving to another cloud is no longer the key property.

The subscription is a Visual Studio Professional subscription with $50/month credit and a spending limit: when the credit is used up, all resources stop until the next billing month ([docs](https://learn.microsoft.com/en-us/azure/cost-management-billing/manage/spending-limit)). It already runs the owner's personal VM `Vpn`, which cannot be removed. Game Over gets the rest of the credit, with a safety margin, and the VM hosts what is expensive as a managed service (PostgreSQL).

The owner also wants separate `dev` and `prod` environments and nightly backups of the prod database.

## Goals

- API and web panel host run as containers on Azure Container Apps (managed ingress, TLS certificates, revisions, zero-downtime rollout, managed identity, scale to zero where possible).
- PostgreSQL runs as a container on the existing VM. It is reachable over the internet (owner decision for the MVP, see Approaches) but accepts only TLS connections with a client certificate and a password, from Azure North Europe addresses only.
- Two environments, `dev` and `prod`, isolated from each other (Container Apps environments, databases, roles, client certificates, secrets, identities, domains).
- Secrets in Azure Key Vault, injected as environment variables; the application code reads configuration only from environment variables.
- Telemetry (traces, metrics, logs) in Application Insights through the OpenTelemetry SDK, within the free data allowance.
- Nightly encrypted backup of the prod database to Blob Storage with automatic expiry, and a documented restore test.
- Budget: Game Over resources (dev and prod together) at most **$20/month**; whole subscription forecast below the $50 credit with about $5 margin.

## Non-goals

- High availability. One prod API replica; one PostgreSQL instance on one VM. Clients enforce offline ([ADR-0010](../../architecture/decisions/0010-offline-first-sync.md)), so downtime only delays sync.
- Private networking between Container Apps and the VM (too expensive, see Approaches).
- Backups of the dev database.
- Managed PostgreSQL, Azure SignalR, App Configuration, Azure Container Registry.
- Changing the VM's other workloads (Outline VPN, GitHub runner, `cen` container, RDP desktop).
- A maintained recipe for running prod outside Azure. Images stay portable; a move would need new deployment files.

## Anti-goals

- A PostgreSQL connection that is accepted without TLS, without a valid client certificate, or with the default `postgres` superuser from outside the VM.
- Prod data (children's data) in the dev environment, including in restore tests.
- A monthly bill that reaches the subscription's spending limit and stops the owner's VPN.
- Azure SDKs in application code for configuration or secrets (Key Vault access stays in the platform).
- A pipeline with rights on the owner's resource group `proxy_group` or access to the VM; a CI workflow or pull request that can obtain an Azure token.

## Constraints and facts

### Subscription (read 2026-12-05)

- VM `Vpn` in resource group `proxy_group`, North Europe: Standard_B1ms (x64, 1 vCPU, 2 GiB), Ubuntu 22.04. OS disk 64 GB, switched to Standard SSD (E6) on 2026-12-05. Basic SKU static public IP 137.135.228.181. Docker is installed (Outline runs in it).
- After a reboot the VM uses about 485 MB RAM and is idle. Before the reboot an RDP desktop session (xrdp, Xorg) had been open for 335 days, used about 15% CPU constantly and kept the burstable CPU credits near zero (average 6.4 of 144 over 7 days). The B1ms baseline is 20% of one vCPU. A forgotten RDP session would slow PostgreSQL; the owner logs off RDP sessions instead of disconnecting.
- NIC NSG `Vpnnsg835` allows 1024-65535 from any source (priority 350). Without a new rule, PostgreSQL on 5432 would be open to the whole internet.
- Resource provider `Microsoft.App` is not registered.
- Personal VM after the changes of 2026-12-05 (snapshots deleted, disk to Standard SSD): about $26.5/month (B1ms $16.57, E6 $4.80, IP $2.63, traffic about $2.5).

### Region

North Europe (Ireland, EU; the GDPR hosting requirement holds). The VM is there. West Europe, named in the current docs, charges $0.000034 per vCPU-second for Container Apps instead of $0.000024 (+40%). Sweden Central saves only about $0.75/month in total and would need the VM rebuilt with a new public IP; rejected.

### Container Apps networking facts

- An environment in our own VNet (needed for private access to the VM) is billed in addition for one Standard load balancer and one static Standard public IP for egress plus one for ingress when external ([managed resources](https://learn.microsoft.com/en-us/azure/container-apps/custom-virtual-networks#managed-resources)). The IPs alone are 2 x $3.65 = $7.30/month per environment; the load balancer was estimated at about $18/month by the design review (not verified through the price API). About $25 per environment, about $51 for two.
- Without our own VNet, outbound IPs of an environment "might change over time" ([networking](https://learn.microsoft.com/en-us/azure/container-apps/networking)), so the VM cannot allowlist exact IPs.
- The managed OpenTelemetry agent cannot send metrics to Application Insights ([known limitations](https://learn.microsoft.com/en-us/azure/container-apps/opentelemetry-agents#known-limitations)).

### Existing project rules that still apply

Containers for every server component; images multi-arch, non-root, pinned digests; configuration only from environment variables; stateless API; migrations as a one-shot job, backward compatible (ADR-0002); SignalR messages are nudges (ADR-0004); BFF panel host in its own container (ADR-0016, ADR-0017); licenses per ADR-0011.

## Approaches

| | Approach | Game Over $/month | Trade-off | Verdict |
|---|---|---|---|---|
| A | Container Apps in our VNet + PostgreSQL on the VM over the private network | ~69 | Private database, but load balancer and public IPs per environment | Rejected: over budget even with one environment (~$44) |
| **A'** | Container Apps without own VNet + PostgreSQL on the VM's public IP, TLS with client certificates, NSG limited to Azure North Europe | ~18 | Revisions, zero-downtime rollout, scale to zero for panel and dev. The database port is reachable from Azure North Europe addresses | **Chosen** (owner: an internet-reachable database with strong authentication is acceptable for the MVP) |
| B | App Service B1 Linux (all four apps in one plan) + PostgreSQL on the VM over VNet integration (no extra charge, [docs](https://learn.microsoft.com/en-us/azure/app-service/overview-vnet-integration#pricing-details)) | ~13.5 | Private database, fixed price. No revisions or slots, dev and prod share one core and one subnet | Rejected by the owner (stay with a container platform); fallback if A' cost exceeds the budget |
| C | Container Apps + Azure Database for PostgreSQL Flexible B1ms | ~32-34 | Fully managed database | Rejected: about $17.2 for the database alone |

Also rejected: Docker Compose on the personal VM (owner's objections in Intent); a private tunnel from Container Apps to the VM through a third-party mesh VPN (extra vendor and moving parts); Azure SignalR (Free tier 20 connections, Standard $1.61/unit/day); a separate small VM for PostgreSQL (total over the credit); downsizing the personal VM to 1 GiB (the owner keeps the RDP desktop).

## Design

### Topology

```mermaid
flowchart LR
    Parent[Parent browser] -->|HTTPS| WebP
    PC[Windows service] -->|HTTPS REST + WebSocket| ApiP
    subgraph EnvP[Container Apps environment prod]
        WebP[web, min 0, max 1]
        ApiP[api, min 1, max 1]
        MigP[migrate job]
        BakP[backup job, nightly]
    end
    subgraph EnvD[Container Apps environment dev]
        WebD[web, min 0]
        ApiD[api, min 0]
        MigD[migrate job]
    end
    subgraph VM[VM Vpn, public IP]
        Pg[(PostgreSQL container<br/>gameover_prod, gameover_dev)]
        Outline[Outline VPN and owner workloads]
    end
    WebP --> ApiP
    WebD --> ApiD
    ApiP -->|TLS + client cert| Pg
    ApiD -->|TLS + client cert| Pg
    MigP --> Pg
    MigD --> Pg
    BakP --> Pg
    BakP -->|encrypted dump| Blob[(Blob Storage, prod backups)]
    ApiP -.->|OpenTelemetry| AI[Application Insights + Log Analytics]
    ApiD -.-> AI
    KV[Key Vault per environment] -.->|secret references| EnvP
    KV -.-> EnvD
```

### Resource groups and resources

Dev and prod live in separate resource groups with nothing shared between them (owner decision). The VM stays in its own resource group and serves both environments.

| Resource group | Resources |
|---|---|
| `gameover-prod` | Container Apps environment (workload profiles type, Consumption profile only, no own VNet), apps `api` and `web`, jobs `migrate` and `backup`, Key Vault, user-assigned managed identity, Log Analytics workspace, Application Insights (workspace-based), storage account for backups |
| `gameover-dev` | Container Apps environment, apps `api` and `web`, job `migrate`, Key Vault, user-assigned managed identity, Log Analytics workspace, Application Insights (workspace-based) |
| `proxy_group` (existing, owner's) | VM `Vpn` with the PostgreSQL container used by both environments. The NSG gets two inbound rules; the public IP gets a DNS name label. Nothing else changes |

All in North Europe. Azure Budgets (free): one on the subscription at $45, one on the two Game Over resource groups together at $20, both emailing the owner at 80% and 100% of actual and forecast cost.

### When environments are created

- `dev` is created with the platform stories.
- `prod` is created before the first external family joins (closed beta), not earlier: an always-on prod API without features would spend most of the budget for nothing (decided by the architect).

### Network and database exposure

- The VM's public IP gets a DNS name label (free), for example `<label>.northeurope.cloudapp.azure.com`. Connection strings and the server certificate use this name, so a later IP change only changes DNS.
- PostgreSQL listens on a non-default TCP port on the VM (the port is left to the builder; it reduces scan noise, not risk).
- NSG `Vpnnsg835`, two new inbound rules with a priority below the existing 350: allow TCP on that port from the service tag `AzureCloud.NorthEurope`; deny TCP on that port from any other source. The existing rules stay as they are (owner's VM). `AzureCloud.NorthEurope` includes every Azure customer in the region, so the NSG only filters scanners; authentication below is the real protection.
- Hypothesis to verify in the first story: the outbound IPs of a Container Apps environment without own VNet fall inside `AzureCloud.NorthEurope`. Check: compare the environment's outbound IPs (or the source IP seen by PostgreSQL) with the published service tag ranges. If not, widen the rule to `AzureCloud` and record it.

### PostgreSQL on the VM

- Official `postgres` image (major 18, the version the tests use), pinned by digest, run by a compose file in `deploy/vm/` with `restart: unless-stopped`, a memory limit, and the data directory on a named volume on the OS disk.
- Authentication, all of it required (`pg_hba.conf`): only `hostssl` lines; `scram-sha-256` password plus `clientcert=verify-full`; no `host` (non-TLS) lines; the `postgres` superuser only over the local socket on the VM.
- TLS: a small private CA (kept offline by the owner) signs the server certificate (for the DNS name above) and one client certificate per role. Server `ssl_min_protocol_version = TLSv1.3`. Clients use `SSL Mode=VerifyFull` with the CA certificate and their client certificate and key.
- One server, two databases: `gameover_prod` and `gameover_dev`. Roles per environment: an owner role used by `migrate`, an application role with data access only used by `api`, and in prod a read-only backup role used by `backup`. A role has `CONNECT` only on its own database; the client certificate's common name must match the role name (`verify-full`), so a dev certificate cannot log in as a prod role.
- Tuned for a small shared VM (small `shared_buffers`, low `max_connections`); target under 250 MB RAM.
- Logging of failed authentications on; a later observability story may alert on spikes.
- Updates of the PostgreSQL image are done through a digest bump and a documented restart; OS updates stay with the owner.

### Container Apps

| App or job | prod | dev |
|---|---|---|
| `api` | 0.25 vCPU / 0.5 GiB, min 1, max 1 replica, single revision mode, external ingress with WebSocket, health probes on `/health/live` and `/health/ready` | same size, min 0, max 1 |
| `web` (panel host, BFF) | 0.25 vCPU / 0.5 GiB, min 0, max 1, external ingress; calls `api` over the environment's internal address | same |
| `migrate` (job, manual trigger) | API image with `migrate`, owner role | same |
| `backup` (job, cron nightly) | see Backups | none |

- Max 1 API replica keeps SignalR on one instance, so no backplane is needed (ADR-0004). During a revision switch WebSocket clients reconnect; nudges are not the source of truth.
- The panel and dev scale to zero: the first request after idle waits for a cold start (not measured; the spike measures it). Accepted for a panel that parents open occasionally.
- Images from GHCR (public). The same image tag goes to dev first and is promoted to prod; no rebuild per environment.
- Domains: dev runs on the default `*.azurecontainerapps.io` names. The domain is bought before prod is created; prod gets custom domains with free managed certificates (panel and an API host name for the client). No Windows client given to a family ever points at a default name (decided by the architect).
- Rate limiting per client IP (security doc section 5) reads the client address that the ingress forwards (`X-Forwarded-For`, forwarded headers middleware with the ingress as trusted proxy).

### Secrets and configuration

- One Key Vault per environment (Standard, RBAC mode, $0.03 per 10,000 operations). The environment's managed identity has `Key Vault Secrets User` on its vault.
- Container Apps secrets reference Key Vault secrets; apps receive them as environment variables or as secret volume files (client certificate and key for PostgreSQL). The application code binds options from environment variables only, no Azure SDK for configuration.
- Secrets: database connection strings (one per role), PostgreSQL client certificates and keys plus the CA certificate, token signing and encryption keys, the panel host's client secret, SMTP credentials, the backup encryption public key.
- Non-secret configuration: plain environment variables in the Bicep templates.
- App Configuration is not used: environment variables cover today's needs. Revisit when feature flags are needed (Free tier exists).

### Observability

- Applications use the OpenTelemetry SDK for traces, metrics, and logs. The exporter is chosen in one place in each host's composition: the Azure Monitor OpenTelemetry exporter in Azure, OTLP elsewhere. Moving away from Azure means swapping that registration only (decided by the architect, because the managed agent drops metrics for Application Insights). The exporter package must pass the license check (ADR-0011).
- One Log Analytics workspace and one workspace-based Application Insights resource per environment, each in its environment's resource group. Retention 30 days.
- Cost: ingestion is free up to 5 GB/month per billing account (shared by both workspaces), then $2.76/GB. Expected volume at 10 families is under 1 GB/month (estimate, not measured). Daily caps of 0.1 GB (prod) and 0.05 GB (dev) keep the total under the free allowance. Container console logs go to the environment's workspace and count toward it. The existing `DefaultWorkspace-...-NEU` workspace may also ingest data under the same allowance; the builder checks its usage.
- Uptime: a free external monitor as before.

### Who changes what

- CI workflows (`CI`, `Images`, `API contract`) build, test, scan, and push images. They have no Azure access at all.
- Only the CD (deploy) workflow touches Azure. It authenticates with OpenID Connect federated credentials (no stored Azure secret): one Azure identity per environment, with rights only on that environment's resource group. Each federated credential trusts only jobs that run in the matching GitHub environment (subject `repo:<owner>/game-over:environment:dev` or `...:environment:prod`), so pull requests and CI jobs cannot obtain an Azure token. The GitHub environment `prod` requires the owner's approval and accepts deployments only from `main`.
- Changes outside the Game Over resource groups (provider registration, NSG rules and DNS label in `proxy_group`, subscription budget, role assignments for the CD identities, PostgreSQL setup and certificates on the VM) are done by a runbook in `docs/operations/`, executed by the owner or by an agent session that the owner runs (decided by the architect; the owner may override). No pipeline gets rights in `proxy_group` or access to the VM.

### Deployment (CD)

- Infrastructure of the Game Over resource groups: Bicep under `deploy/azure/`, applied by the CD workflow in the target GitHub environment (prod after approval).
- Release flow: the `Images` workflow builds, scans, and pushes the image; the CD workflow then deploys that tag to dev: run the `migrate` job, wait for success, update `api` and `web` to the tag, smoke test `/health/ready`. Prod: the same steps with the same tag after the owner's approval.
- Rollback: update the app to the previous image tag (or reactivate the previous revision); no down migrations (ADR-0002).
- `web` and `api` deploy and roll back independently (ADR-0017).

### Backups (prod)

- Container Apps job `backup` in the prod environment, cron once a night: `pg_dump` (custom format) of `gameover_prod` with the backup role, encrypted on the job with a public key (private key kept offline by the owner), uploaded to the storage account with the job's managed identity.
- Storage account Standard LRS, private container, no public access; lifecycle rule deletes blobs after 14 days (privacy doc retention); blob soft delete 7 days.
- Restore test monthly into a temporary database on the same server (`gameover_restore_test`), checked, then dropped. Never into `gameover_dev` (prod data must not reach dev).
- Runbook in `docs/operations/` covers restore to the VM and restore to a new PostgreSQL host.
- Rejected: Azure Backup of the whole VM (backs up the owner's VM, not a consistent database dump; extra monthly fee).

### Budget

| Item | Calculation | $/month |
|---|---|---|
| prod `api`, always active | (657,000 vCPU-s minus 180,000 free) x $0.000024 + (1,314,000 GiB-s minus 360,000 free) x $0.000003 | 14.31 |
| prod `web`, scale to zero | about 50 active hours: 45,000 vCPU-s x $0.000024 + 90,000 GiB-s x $0.000003 | ~1.4 |
| dev `api` and `web` | about 40 active hours each | ~2.2 |
| Jobs (`migrate`, `backup`) | minutes per month | <0.05 |
| HTTP requests | under 2 million free per month | 0 |
| Key Vault (2) | a few thousand operations | <0.05 |
| Log Analytics and Application Insights | under 5 GB free, capped | 0 |
| Blob Storage backups | under 1 GB Hot LRS at $0.022/GB | <0.05 |
| VM outbound traffic to Container Apps | well inside the first 100 GB free | 0 |
| Budgets, managed certificates, managed identities, DNS name label | free | 0 |
| **Game Over total** | | **~18** |
| Personal VM | | ~26.5 |
| **Subscription forecast** | | **~44.5 of 50** |

Until prod exists, Game Over costs only the dev line (about $2) plus the free items.

The free grants (180,000 vCPU-seconds, 360,000 GiB-seconds, 2 million requests) are per subscription per month and are counted once, against prod `api`.

Idle pricing hypothesis: a Consumption replica with min replicas above zero is billed at the idle rate ($0.000003 per vCPU-second instead of $0.000024) only while it is not processing any HTTP request, uses under 0.01 vCPU, and receives under 1,000 bytes/s ([billing](https://learn.microsoft.com/en-us/azure/container-apps/billing)). Open WebSocket connections from 30 to 70 clients most likely count as requests in progress, so the table assumes active billing all month. If the spike shows idle billing, prod `api` drops to roughly $2-6.

### Spike before prod

A measurement replaces the planned memory spike (E01-F02-S01), because the 1 GiB VM no longer exists in the design. It runs when the SignalR hub and the device sync endpoint exist (M1), so it measures the real API rather than stand-ins, and it must finish before prod is created (decided by the architect):

- In the dev environment (same topology as prod, no VNet), with `api` temporarily at min 1.
- Simulated load: 70 SignalR connections, a device sync every 5 minutes per device, panel requests; for at least 3 days.
- Record: billed meters per day (active versus idle vCPU and memory), peak memory of the API, p95 latency including the database round trip over the internet, panel cold start time.
- Decision rule: projected prod plus dev at most $20/month goes ahead; otherwise the owner decides between B and changes to the client connection model.

### Effect on existing decisions and documents

- New ADR-0018 "Azure Container Apps with PostgreSQL on a shared VM"; ADR-0003 status "Superseded by ADR-0018".
- `AGENTS.md`: budget rule becomes "$20/month for all Game Over resources (dev and prod)"; repository layout line for `deploy/` (Bicep, VM compose for PostgreSQL; no Caddy).
- `.agents/project-context.md`: hosting and edge lines.
- `.agents/rules/deploy.md`: replace "Only Caddy exposes ports publicly", "environment file on the host", "fit a 1 GiB VM", and the cloud-init portability line with the rules of this design (Container Apps ingress and the TLS-and-client-certificate PostgreSQL port are the only public entries; secrets from Key Vault references or GitHub environment secrets; Azure-specific items only in `deploy/azure/` and the exporter registration; CPU and memory sizes on every container and job; CI workflows have no Azure access; only the CD workflow does, through per-environment federated credentials; no pipeline has rights in `proxy_group`).
- `docs/architecture/overview.md`: goals, anti-goals (cost cap, "paid managed service" wording), constraints, approaches, system context diagram, section 6.3 edge, scaling path, decided lists, region North Europe.
- `docs/architecture/deployment.md`: rewritten for this topology, including the "moving to another cloud" section.
- `docs/architecture/cost-model.md`: rewritten with the budget table above and the personal VM context.
- `docs/architecture/security-and-privacy.md`: section 5 (TLS by Container Apps ingress), section 6 (database exposure and its controls, Key Vault, managed identities, OIDC deploy, runbook-only changes on the VM), section 7 (North Europe).
- ADR-0016 consequences: Caddy routing and the 1 GiB VM sentences.
- Backlog: E01-F02 becomes the spike above; E01-F05 (Bicep for Container Apps, Key Vault, storage, budgets; runbook for VM-side and `proxy_group` changes, PostgreSQL compose and certificates), E01-F06 (deploy flow above), E01-F07 (backup job), E01-F08 (OpenTelemetry to Application Insights), E01-F09 (runbooks); E12-F03 "publish via Caddy"; `docs/product/mvp-scope.md` operations line.

## Left to the builder

- Exact host names, resource names, the PostgreSQL port, and the Bicep module layout.
- PostgreSQL tuning values and the CA and certificate tooling.
- The backup job image (for example the official `postgres` image plus an encryption tool under an allowed license) and how it uploads with the managed identity.
- Where the Windows client update artifacts (MSI, signed manifest) are served now that Caddy is gone, as long as the URLs are on our own domain so the host can change without a client release (decided in E12-F03).
- Storage of the panel host's Data Protection key ring (already open in ADR-0016, decided in E09-F11-S02).

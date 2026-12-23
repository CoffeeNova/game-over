# Cost Model

Budget: **at most $20/month for all Game Over resources (dev and prod together)** at <= 10 families. Any new paid resource requires owner approval and an update to this file.

The Azure subscription is a Visual Studio Professional subscription with $50/month credit and a spending limit: when the credit is used up, all resources stop until the next billing month ([docs](https://learn.microsoft.com/en-us/azure/cost-management-billing/manage/spending-limit)). The owner's personal VM shares the credit, so Game Over must stay within its budget to keep a margin. Hosting design: [ADR-0018](decisions/0018-azure-container-apps-shared-vm-postgresql.md).

Prices are pay-as-you-go list prices, region North Europe, retrieved 2026-12-05 from the [Azure Retail Prices API](https://prices.azure.com/api/retail/prices). Monthly values are computed with 730 hours per month.

## 1. Hosting

| Item | Calculation | $/month |
|---|---|---|
| prod `api`, always active | (657,000 vCPU-s minus 180,000 free) x $0.000024 + (1,314,000 GiB-s minus 360,000 free) x $0.000003 | 14.31 |
| prod `web`, scale to zero | about 50 active hours: 45,000 vCPU-s x $0.000024 + 90,000 GiB-s x $0.000003 | ~1.4 |
| dev `api` and `web` | about 40 active hours each | ~2.2 |
| Jobs (`migrate`, `backup`, `cleanup`) | `migrate` and `backup`: minutes per month. `cleanup` runs hourly in both environments: 730 runs x 2 x 30 s (assumed, not measured) at 0.25 vCPU / 0.5 GiB with the `api` rates above (assumes jobs bill like apps, not verified): about $0.33. A run can take about 10 minutes plus the deletes, but only during an identity provider outage or with a large pairing backlog, so the estimate stays | ~0.4 (not verified) |
| HTTP requests | under 2 million free per month | 0 |
| Key Vault (2) | a few thousand operations at $0.03 per 10,000 | <0.05 |
| Log Analytics and Application Insights | ingestion free up to 5 GB/month per billing account, then $2.76/GB; daily caps keep Game Over below it. The existing workspace `DefaultWorkspace-...-NEU` in the subscription shares the same allowance; its usage is checked in E01-F05 | 0 |
| Blob Storage backups | under 1 GB Hot LRS at $0.022/GB | <0.05 |
| VM outbound traffic to Container Apps | well inside the first 100 GB free | 0 |
| Budgets, managed certificates, managed identities, DNS name label | free | 0 |
| Container images on GitHub Container Registry | public packages are free; container storage and bandwidth are currently free ([GitHub Packages billing](https://docs.github.com/en/billing/concepts/product-billing/github-packages), retrieved 2026-12-03) | 0 |
| Transactional email (free tier of a provider, to be selected) | not verified | 0 |
| **Game Over Azure total** | | **~18** |
| Domain name (estimate, depends on registrar and TLD) | | ~1 |

Until prod exists, Game Over costs only the dev line (about $2) plus the free items. Prod is created before the first external family joins.

Identity provider for parents and devices ([ADR-0024](decisions/0024-external-identity-provider.md)): Zitadel runs only in local development for now and adds no Azure cost. Where it runs for `dev` and `prod` is decided in E02-F05-S07, which updates the table above. Numbers for that decision (spike of 2026-12-09, rates above):

- Zitadel Cloud Free: $0 up to 100 daily active users; the paid plan starts at $100/month ([pricing](https://zitadel.com/pricing)). Each PC renews its token all day, so it probably counts as a daily active user too (hypothesis, checked in E02-F05-S07).
- On the owner's VM: no extra cost. It needs about 250 to 350 MiB of memory and 3 to 4 % of the vCPU when idle (healthchecks every 60 s), on a VM that already shares 1 vCPU and 2 GiB between the owner's workloads and PostgreSQL (section 3).
- In Container Apps, `dev` and `prod` together: about $2.7 (0.25 vCPU / 0.5 GiB) to $5.4 (0.5 vCPU / 1 GiB) with scale to zero and about 60 active hours in prod (estimate; cold start at sign-in); $7 to $14 with an always-on replica if idle billing applies (hypothesis above); about $41 at 0.5 vCPU / 1 GiB billed as active all month. A separate Login V2 container adds up to the same again. Every Container Apps option exceeds the remaining budget of about $2.

The Container Apps free grants (180,000 vCPU-seconds, 360,000 GiB-seconds, 2 million requests) are per subscription per month ([billing](https://learn.microsoft.com/en-us/azure/container-apps/billing)) and are counted once, against prod `api`.

Idle pricing hypothesis: a Consumption replica with min replicas above zero is billed at the idle rate ($0.000003 per vCPU-second instead of $0.000024) only while it is not processing any HTTP request, uses under 0.01 vCPU, and receives under 1,000 bytes/s ([billing](https://learn.microsoft.com/en-us/azure/container-apps/billing)). Open WebSocket connections most likely count as requests in progress, so the table assumes active billing all month. If E01-F02-S01 shows idle billing, prod `api` drops to roughly $2-6.

Subscription context:

| Item | $/month |
|---|---|
| Personal VM `Vpn` (B1ms $16.57, Standard SSD E6 $4.80, Basic static IP $2.63, traffic about $2.5) | ~26.5 |
| Game Over (above) | ~18 |
| **Subscription forecast** | **~44.5 of 50** |

Azure Budgets (free): $45 on the subscription, $20 on the Game Over resource groups `gameover-dev` and `gameover-prod` together, both alerting the owner at 80% and 100% of actual and forecast cost.

## 2. Load assumptions

10 families x (2 parents x 2 devices + 2-3 child PCs) = about 60-70 concurrent WebSocket connections and a few requests per minute. SignalR keep-alive defaults to 15 seconds ([docs](https://learn.microsoft.com/en-us/aspnet/core/signalr/configuration)). The open connections most likely keep prod `api` billed at the active rate (hypothesis, measured by E01-F02-S01).

## 3. Sizing (estimate, not measured)

| Component | Size |
|---|---|
| `api` (Container Apps) | 0.25 vCPU / 0.5 GiB |
| `web`, panel host ([ADR-0016](decisions/0016-web-panel-bff.md)) | 0.25 vCPU / 0.5 GiB |
| PostgreSQL on the VM `Vpn` (tuned: small `shared_buffers`, low `max_connections`) | under 250 MB RAM |

The VM `Vpn` (Standard_B1ms, 1 vCPU, 2 GiB) also runs the owner's workloads. After a reboot on 2026-12-05 it used about 485 MB RAM and was idle. Before that reboot an RDP desktop session (xrdp, Xorg) had been open for 335 days, used about 15% CPU constantly, and kept the burstable CPU credits near zero (average 6.4 of 144 over 7 days); the B1ms baseline is 20% of one vCPU. A forgotten RDP session would slow PostgreSQL, so the owner logs off RDP sessions instead of disconnecting.

E01-F02-S01 measures peak API memory, p95 latency, panel cold start, and the billed meters, and records them here.

## 4. Rejected options and why (price driven)

| Option | Monthly | Reason |
|---|---|---|
| Container Apps environment in our own VNet (private access to the VM) | ~$25 per environment | One Standard load balancer and two static Standard public IPs ($3.65 each) per external environment ([managed resources](https://learn.microsoft.com/en-us/azure/container-apps/custom-virtual-networks#managed-resources)); load balancer price estimated, not verified through the price API |
| Azure Database for PostgreSQL Flexible B1ms + 32 GB | ~$17.2 | Over budget alone ($0.018/hour plus $0.1265/GB-month) |
| App Service B1 Linux, four apps in one plan, VNet integration | ~$13.5 | Within budget and private, but no revisions or slots, dev and prod share one core; rejected by the owner, fallback if E01-F02-S01 shows Container Apps above budget |
| Azure SignalR Standard | ~$49 (at $1.61/unit/day) | Over budget; Free tier allows only 20 connections ([pricing](https://azure.microsoft.com/en-us/pricing/details/signalr-service/)) |
| Azure Container Registry Basic | ~$5 | GitHub Container Registry is free |
| Azure App Configuration Standard | ~$36 ($1.2/day) | Not needed: environment variables cover configuration |
| Azure SQL free tier | $0 | Open connections prevent auto-pause; an always-on API exhausts 100,000 vCore-seconds in days ([docs](https://learn.microsoft.com/en-us/azure/azure-sql/database/free-tier)) |
| Cosmos DB free tier | $0 | Azure-only, cannot run in a container |
| Region West Europe | +40% on Container Apps vCPU | $0.000034 per vCPU-second instead of $0.000024 in North Europe |
| Region Sweden Central | ~$0.75 saving | Would need the VM rebuilt with a new public IP |

## 5. Code signing

**Decision (owner): free option only.** The client is signed with a self-signed certificate that the service and updater pin by thumbprint. SmartScreen warnings at install are accepted for the closed beta. Revisit before public launch.

Options considered:

**Code signing for the Windows client.** Without signing, Windows SmartScreen warns users at install, and the IPC signature check has to rely on a self-managed certificate instead of a trusted one.

| Option | Cost | Notes |
|---|---|---|
| Azure Trusted Signing, Basic | $9.99/month (Retail Prices API) | Would bring the total to ~$24/month. Eligibility rules for individuals not verified |
| Commercial OV code signing certificate | Yearly fee, price not verified | Hardware token or cloud HSM required by current CA rules (not verified) |
| No public signing in MVP (self-signed, pinned by the service) | $0 | SmartScreen warnings at install; acceptable for a closed beta of 10 families |
| [SignPath Foundation](https://signpath.org) | $0 for open source | Candidate for public launch. Conditions below |

SignPath Foundation conditions (from the [code of conduct](https://signpath.org/terms), marked "Draft" by the publisher, and [docs](https://docs.signpath.io/origin-verification), retrieved 2026-11-29):

- All components under an OSI-approved license, no proprietary parts, no commercial dual licensing. With one repository this means the whole repository is public.
- The project must already be released in the form to be signed before it is accepted, so the beta ships self-signed in any case.
- Builds on GitHub-hosted runners with origin verification (repository, branch, commit, build job, reproducible settings from source control). Manual approval of every release.
- Team roles (Authors, Reviewers, Approvers) and MFA for all members. Whether a single maintainer qualifies is not stated.
- The certificate is issued to "SignPath Foundation", not to the project.
- A "Code signing policy" section with fixed text, team members, and a privacy statement on the home and download pages.
- Software that sends user data to systems not chosen by the user must show a privacy policy during installation and offer options to disable this. The software must not change system configuration without warnings and must offer uninstallation. No malware or potentially unwanted programs (not defined). Parental-control software is not mentioned.
- Acceptance is not guaranteed; the certificate can be revoked without notice if the code of conduct is violated.

Client design consequence: the service and updater must not pin a single certificate thumbprint. They check against a configured list of trusted signer identities (shipped in the signed client and changed only through a signed update), so the client can move from the self-signed certificate to a SignPath certificate, and through certificate renewals, without breaking updates.

# Cost Model

Budget: **<= $15/month total** for hosting at <= 10 families. Any new paid resource requires owner approval and an update to this file.

Prices are pay-as-you-go list prices, region West Europe, retrieved 2026-11-29 from the [Azure Retail Prices API](https://prices.azure.com/api/retail/prices). Monthly values are computed with 730 hours per month.

## 1. Hosting (MVP)

| Item | Unit price | Monthly |
|---|---|---|
| VM Standard_B2pts_v2 (ARM64, 2 vCPU, 1 GiB RAM), Linux | $0.0096/hour | $7.01 |
| OS disk Standard SSD E4 (32 GiB) | $2.40/month | $2.40 |
| Static public IPv4 (Standard) | $0.005/hour | $3.65 |
| Outbound data transfer, first 100 GB | $0 | $0 |
| Blob Storage Hot LRS for encrypted backups (~1-2 GB) | ~$0.02/GB-month | ~$0.05 |
| Container images on GitHub Container Registry | $0: public packages are free; container storage and bandwidth are currently free ([GitHub Packages billing](https://docs.github.com/en/billing/concepts/product-billing/github-packages), retrieved 2026-12-03) | $0 |
| Transactional email (free tier of a provider, to be selected) | $0 (not verified) | $0 |
| **Total Azure** | | **~$13.1** |
| Domain name (estimate, depends on registrar and TLD) | | ~$1 |
| **Total** | | **~$14** |

Unverified: a meter "E4 LRS Disk Mount" ($0.338/month) appears in the API; it is unclear whether it applies to a regular OS disk.

## 2. Load assumptions

10 families x (2 parents x 2 devices + 2-3 child PCs) = about 60-70 concurrent WebSocket connections and a few requests per minute. SignalR keep-alive defaults to 15 seconds ([docs](https://learn.microsoft.com/en-us/aspnet/core/signalr/configuration)). This load is negligible for one small VM.

## 3. Memory budget (1 GiB VM, estimate, not measured)

| Component | Target |
|---|---|
| Linux (minimal Ubuntu Server) + Docker | ~200 MB |
| PostgreSQL (tuned: small shared_buffers, few connections) | ~150 MB |
| API (.NET, workstation or DATAS GC, heap hard limit) | ~150-200 MB |
| Panel host (.NET, backend for frontend, [ADR-0016](decisions/0016-web-panel-bff.md)) | ~40-60 MB |
| Caddy | ~30 MB |
| Swap file | 1 GB |

Measuring real usage is a story in the platform epic. If it does not fit, the next VM size with more memory (Standard_B2pls_v2, 4 GiB) costs $0.0384/hour, about $28/month, which breaks the budget. Fallback options before resizing: reduce API memory, move PostgreSQL tuning further, consider a non-Azure VPS.

## 4. Rejected options and why (price driven)

| Option | Monthly | Reason |
|---|---|---|
| Azure Database for PostgreSQL Flexible B1ms + 32 GB | ~$18 | Over budget alone; not a container |
| Azure SignalR Standard | ~$49 (at $1.61/unit/day) | Over budget; Free tier allows only 20 connections ([pricing](https://azure.microsoft.com/en-us/pricing/details/signalr-service/)) |
| Azure Container Registry Basic | ~$5 | GitHub Container Registry is free |
| Azure SQL free tier | $0 | Open connections prevent auto-pause; an always-on API exhausts 100,000 vCore-seconds in days ([docs](https://learn.microsoft.com/en-us/azure/azure-sql/database/free-tier)) |
| Cosmos DB free tier | $0 | Azure-only, cannot run in a container |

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

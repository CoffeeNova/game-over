# ADR-0018: Azure Container Apps with PostgreSQL on a shared VM

Status: Accepted

Supersedes [ADR-0003](0003-single-vm-docker-compose.md). Design: [spec](../../superpowers/specs/2026-12-05-azure-container-apps-hosting-design.md).

## Context

- The owner does not want Game Over on a self-managed VM with Docker Compose (ADR-0003): it cannot use Azure Key Vault and Application Insights natively, leaves container rollout and revision rotation to us, and is closer to on-premises than to a cloud product. The owner plans to stay on Azure for a long time and wants a managed container platform.
- The subscription is a Visual Studio Professional subscription with $50/month credit and a spending limit: when the credit is used up, all resources stop until the next billing month ([docs](https://learn.microsoft.com/en-us/azure/cost-management-billing/manage/spending-limit)). It already runs the owner's personal VM `Vpn` (Standard_B1ms, 2 GiB, North Europe, about $26.5/month), which cannot be removed.
- The owner wants separate `dev` and `prod` environments and nightly backups of the prod database.
- A Container Apps environment in our own VNet (needed for private access to the VM) is billed in addition for one Standard load balancer and two static Standard public IPs when external ([managed resources](https://learn.microsoft.com/en-us/azure/container-apps/custom-virtual-networks#managed-resources)): about $25 per environment. Without our own VNet, outbound IPs of an environment might change over time ([networking](https://learn.microsoft.com/en-us/azure/container-apps/networking)).

## Decision

- Two Azure Container Apps environments, `dev` and `prod`, in North Europe, without own VNet (workload profiles type, Consumption profile only), each in its own resource group (`gameover-dev`, `gameover-prod`) with nothing shared between them.
- Apps: `api` (0.25 vCPU / 0.5 GiB; prod min 1, max 1 replica, so SignalR needs no backplane; dev min 0) and `web`, the panel host (0.25 vCPU / 0.5 GiB, min 0). Jobs: `migrate` (manual trigger) in both, `cleanup` (hourly cron, [ADR-0022](0022-scheduled-jobs-as-container-jobs.md)) in both, `backup` (nightly) in prod.
- PostgreSQL runs as a container on the owner's VM `Vpn` (resource group `proxy_group`), one server with databases `gameover_dev` and `gameover_prod`. It is reachable over the internet: the NSG allows its port only from the service tag `AzureCloud.NorthEurope`, and the server accepts only TLS connections with a client certificate and a password per role (`hostssl`, `scram-sha-256`, `clientcert=verify-full`, certificate name equal to the role name), and clients verify the server with `SSL Mode=VerifyFull` against a private CA.
- Secrets in one Key Vault per environment, injected as environment variables through Container Apps secret references; the application code reads only environment variables.
- Telemetry through the OpenTelemetry SDK; the exporter is chosen in one place in the host composition (Azure Monitor exporter in Azure). One Log Analytics workspace and one Application Insights resource per environment, with daily caps under the free allowance.
- CI workflows have no Azure access. Only the CD workflow deploys, through one federated credential per environment that trusts only jobs in the matching GitHub environment; `prod` needs the owner's approval. Changes in `proxy_group` and on the VM are done by runbook, never by a pipeline.
- Prod backups: nightly encrypted `pg_dump` to Blob Storage in `gameover-prod`, 14-day lifecycle plus 7-day soft delete (fully gone within 21 days), monthly restore test into a temporary database (never into dev).
- `prod` is created before the first external family joins; a cost and sizing spike (E01-F02-S01) must finish first.
- Budget: at most $20/month for all Game Over resources (dev and prod together).

## Alternatives

- Container Apps in our own VNet with private access to the VM: about $69/month for Game Over (load balancer and public IPs per environment); over budget even with one environment.
- App Service B1 Linux with all four apps in one plan and VNet integration (no extra charge): about $13.5/month, private database, but no revisions or slots and dev and prod share one core and subnet. Rejected by the owner; fallback if the spike shows Container Apps above budget.
- Container Apps with Azure Database for PostgreSQL Flexible B1ms: about $32-34/month; the database alone is about $17.2.
- Docker Compose on the personal VM (ADR-0003 on another VM): rejected for the reasons in Context.
- Private tunnel from Container Apps to the VM through a third-party mesh VPN: extra vendor and moving parts.
- Downsizing the personal VM to 1 GiB (Standard_B2ats_v2, $7.45/month) to free budget: the owner keeps the RDP desktop, which does not fit with PostgreSQL in 1 GiB.
- Azure SignalR: Free tier allows 20 connections; Standard costs $1.61 per unit per day.
- A separate small VM for PostgreSQL: the subscription total exceeds the credit.

## Consequences

- About $18/month for Game Over once prod exists, about $2/month before; subscription forecast about $44.5 of $50 ([cost model](../cost-model.md)).
- No high availability: one prod API replica, one PostgreSQL instance on the owner's VM. Clients enforce offline ([ADR-0010](0010-offline-first-sync.md)).
- The database port is reachable from Azure North Europe addresses; protection relies on TLS, client certificates, and passwords. The owner accepted this for the MVP.
- Prod `api` is assumed billed at the active rate all month because open WebSocket connections most likely count as requests in progress (hypothesis). The spike measures it; if projected cost exceeds $20/month, the owner decides between App Service B1 and a change to the client connection model.
- Images stay multi-arch and portable; the production Compose stack is no longer maintained. Moving to another platform needs new deployment files ([deployment](../deployment.md) section 5).
- A forgotten RDP desktop session on the VM uses the burstable CPU credits and slows PostgreSQL; the owner logs off RDP sessions instead of disconnecting.

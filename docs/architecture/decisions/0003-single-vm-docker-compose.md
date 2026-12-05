# ADR-0003: Single VM with Docker Compose on Azure

Status: Superseded by [ADR-0018](0018-azure-container-apps-shared-vm-postgresql.md)

## Context

All server-side services must run in containers and be portable. Total hosting must stay at or below $15/month. Persistent client connections keep at least one API instance running 24/7, so scale-to-zero platforms give little saving.

## Decision

One Azure VM Standard_B2pts_v2 (ARM64, 2 vCPU, 1 GiB) running Docker Compose with Caddy, the API, PostgreSQL, and a backup job. Provisioned with Bicep and cloud-init. Images are multi-arch.

## Alternatives

- Azure Container Apps + managed PostgreSQL: ~$22-32/month.
- Azure Container Apps + Cosmos DB free tier: Azure-only data store.
- Kubernetes (AKS): control plane and node costs exceed the budget.

## Consequences

- About $13/month for Azure resources ([cost-model.md](../cost-model.md)).
- No high availability: VM maintenance or failure means downtime. Acceptable because clients enforce offline.
- Operations (patching, backups, monitoring) are our responsibility and must be automated.
- Tight memory budget; measuring it is an early platform story.

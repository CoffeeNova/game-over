# Azure Container Apps Hosting (documentation) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The architecture documents, agent rules, and backlog describe the approved hosting design (Container Apps without own VNet, PostgreSQL on the owner's VM, dev and prod, $20/month), so later stories build the new topology instead of the single-VM Compose stack.

**Architecture:** Documentation-only change. A new ADR-0018 records the decision and supersedes ADR-0003; the source-of-truth documents (overview, deployment, cost model, security) and the agent-facing files (AGENTS.md, project context, deploy rules) are rewritten where they describe hosting; the backlog features E01-F02 and E01-F05 to F09 are reshaped. No code, Bicep, workflow, or Azure change.

**Tech Stack:** Markdown.

**Spec:** [docs/superpowers/specs/2026-12-05-azure-container-apps-hosting-design.md](../specs/2026-12-05-azure-container-apps-hosting-design.md)

## Global Constraints

- Read `AGENTS.md`, `.agents/workflow.md`, and `.editorconfig` before editing. Markdown: no hard wraps (one paragraph per line), no em-dashes, English only.
- Every number, price, name, and rule comes verbatim from the spec. Do not invent new prices; if a value is missing in the spec, leave it out and report it.
- Budget wording everywhere: "at most $20/month for all Game Over resources (dev and prod together)". Region: North Europe.
- Names: resource groups `gameover-dev`, `gameover-prod`, existing `proxy_group`; VM `Vpn`; databases `gameover_dev`, `gameover_prod`; jobs `migrate`, `backup`; apps `api`, `web`; ADR file `0018-azure-container-apps-shared-vm-postgresql.md`, title "Azure Container Apps with PostgreSQL on a shared VM".
- Accepted ADRs other than 0003 and 0016 keep their text: their contexts describe the situation at decision time.
- Specs and plans under `docs/superpowers/` are historical records; never edit them (except this plan's checkboxes).
- Minimal diff: change only sentences that describe hosting, edge, region, budget, secrets, backups, or deploy. Leave unrelated text alone.
- Do not commit, push, or create branches without the owner's explicit go.

## Review Focus

- A reader following a link into a rewritten document lands on a missing anchor or a removed section (for example `deployment.md#...` or `cost-model.md` section 3 referenced from ADR-0016 and E01). Covered by Task 7 step 2 (link check).
- An agent loads `.agents/rules/deploy.md` and still finds a rule that contradicts the design (Caddy, environment file on the host, 1 GiB VM), then builds the old stack. Covered by Task 7 step 1 (stale-term scan includes `.agents/`).
- The $15 budget survives in one place (AGENTS.md hard rule, overview anti-goal, E01 goal) and an agent rejects a valid $18 resource set. Covered by Task 7 step 1.
- Security doc still promises "PostgreSQL is not exposed outside the Docker network" while the design exposes it with TLS and client certificates, so a security review flags the new setup as a violation. Covered by Task 4 step 1 and Task 7 step 1.
- Backlog stories still depend on `E01-F02` meaning the memory spike (E02-F05-S01 note or ADR-0016 consequence). Covered by Task 6 step 3.

---

### Task 1: ADR-0018 and index

**Files:**
- Create: `docs/architecture/decisions/0018-azure-container-apps-shared-vm-postgresql.md`
- Modify: `docs/architecture/decisions/0003-single-vm-docker-compose.md:3` (status line only)
- Modify: `docs/architecture/decisions/README.md:9` and a new row after line 23
- Modify: `docs/architecture/decisions/0016-web-panel-bff.md:31-32` (consequence sentences on the 1 GiB VM and Caddy routing)

**Interfaces:**
- Produces: ADR-0018 path and title (Global Constraints), linked by Tasks 2 to 6.

- [ ] **Step 1: Write ADR-0018** in the README's format (Status, Context, Decision, Alternatives, Consequences). Status: `Accepted`. Context: spec sections Intent, subscription facts (credit, spending limit, personal VM), Container Apps networking facts. Decision: spec Design in short form (two environments without own VNet in North Europe, app sizes and replica counts, PostgreSQL on VM `Vpn` with TLS, client certificates, NSG service tag, Key Vault references, OpenTelemetry with the exporter chosen in host composition, CD-only Azure access through per-environment federated credentials, runbook-only changes in `proxy_group`, nightly prod backup, prod created before the first external family). Alternatives: the spec's Approaches table rows A, B, C plus the "Also rejected" list, each with its cost. Consequences: about $18/month (link `cost-model.md`), no high availability, internet-reachable database with its controls, idle-pricing hypothesis and the spike's decision rule, images stay multi-arch, prod compose no longer maintained, link to the spec.
- [ ] **Step 2: Supersede ADR-0003.** Line 3 becomes `Status: Superseded by [ADR-0018](0018-azure-container-apps-shared-vm-postgresql.md)`. No other change to the file.
- [ ] **Step 3: Update the index.** Row 0003 status `Superseded by 0018`; new row `| [0018](0018-azure-container-apps-shared-vm-postgresql.md) | Azure Container Apps with PostgreSQL on a shared VM | Accepted |`.
- [ ] **Step 4: ADR-0016 consequences.** Replace the sentence about "one more container on the 1 GiB VM" with: the panel host runs as its own Container Apps app `web` (0.25 vCPU, 0.5 GiB, scale to zero, [ADR-0018](0018-azure-container-apps-shared-vm-postgresql.md)). Replace "Caddy routes the panel's domain to `web`" with "the panel's domain points to the `web` app's ingress". Keep the rest of both bullets.
- [ ] **Step 5: Verify.** `rg -n "0018" docs/architecture/decisions` lists the new file, the README row, ADR-0003 status, and ADR-0016. `rg -n "\x{2014}" docs/architecture/decisions/0018-*.md` prints nothing.

### Task 2: Cost model

**Files:**
- Modify (rewrite sections 1 to 4, keep section 5 Code signing unchanged): `docs/architecture/cost-model.md`

**Interfaces:**
- Consumes: ADR-0018 link.
- Produces: section headings `## 1. Hosting`, `## 2. Load assumptions`, `## 3. Sizing`, `## 4. Rejected options and why (price driven)`, `## 5. Code signing` (section 5 unchanged). ADR-0016 and E01 link to section 3; keep that number.

- [ ] **Step 1: Header.** Budget line: at most $20/month for all Game Over resources (dev and prod together), subscription credit $50/month with spending limit (link from spec), owner approval and an update to this file for any new paid resource. Price source line: North Europe, retrieved 2026-12-05.
- [ ] **Step 2: Section 1 Hosting.** The spec's Budget table verbatim, the free-grant sentence, the "until prod exists" sentence, and the idle-pricing hypothesis. Add a short "Subscription context" table: personal VM `Vpn` about $26.5 (B1ms $16.57, E6 $4.80, IP $2.63, traffic about $2.5), subscription forecast about $44.5 of $50, budgets at $45 (subscription) and $20 (Game Over resource groups). Keep the GHCR line from the old table with its link, and the domain estimate (about $1/month) and transactional email (free tier, not verified) lines.
- [ ] **Step 3: Section 2 Load assumptions.** Keep the existing paragraph (10 families, 60 to 70 WebSocket connections, keep-alive link); add one sentence: the open connections keep prod `api` billed at the active rate (hypothesis, measured by E01-F02-S01).
- [ ] **Step 4: Section 3 Sizing.** Replace the 1 GiB memory table: `api` and `web` 0.25 vCPU / 0.5 GiB each; PostgreSQL target under 250 MB RAM on the 2 GiB VM; VM facts from the spec (485 MB used after reboot, the RDP session finding and the log-off rule). Measurement by E01-F02-S01.
- [ ] **Step 5: Section 4 Rejected options.** Rows: Container Apps in own VNet (about $25 per environment, load balancer and two IPs, link), Azure Database for PostgreSQL Flexible B1ms (about $17.2), App Service B1 (about $13.5, rejected by the owner, fallback), Azure SignalR (unchanged row), Azure Container Registry Basic (unchanged), Azure SQL free tier and Cosmos DB free tier (unchanged rows), West Europe (+40% Container Apps vCPU price), Sweden Central (about $0.75 saving, VM rebuild), App Configuration Standard ($1.2/day, not needed). Remove the "E4 LRS Disk Mount" unverified paragraph (the VM disk is now the owner's E6).
- [ ] **Step 6: Verify.** `rg -n "B2pts_v2|West Europe|1 GiB|\\$15" docs/architecture/cost-model.md` prints only rows of the rejected table that name West Europe. No em-dashes.

### Task 3: Deployment

**Files:**
- Modify (rewrite): `docs/architecture/deployment.md`

**Interfaces:**
- Produces: headings `## 1. Topology`, `## 2. Provisioning`, `## 3. CI/CD (GitHub Actions)`, `## 4. Operations`, `## 5. Moving to another cloud`, `## 6. Scaling stages` (same numbering as today so existing links stay valid).

- [ ] **Step 1: Section 1 Topology.** The spec's mermaid diagram, the resource group table, the Container Apps table, and the PostgreSQL-on-VM bullets (exposure, authentication, roles, tuning). State: images stay multi-arch; Container Apps and the VM run `linux/amd64`.
- [ ] **Step 2: Section 2 Provisioning.** Bicep under `deploy/azure/` for the two Game Over resource groups, applied by the CD workflow; runbook in `docs/operations/` for everything in `proxy_group` and on the VM (list from spec "Who changes what"); PostgreSQL compose file in `deploy/vm/`; when dev and prod are created.
- [ ] **Step 3: Section 3 CI/CD.** Keep the existing CI, API contract, and Images bullets unchanged. Replace the "On merge to main" bullet with the spec's CI-versus-CD rules and release flow (dev, then prod with approval), rollback, independent `web` and `api`. Replace "Caddy serves from `/downloads`" with "served from our own domain, decided in E12-F03".
- [ ] **Step 4: Section 4 Operations.** Health probes; telemetry (spec Observability: OpenTelemetry SDK, exporter in host composition, workspaces, caps, retention); uptime monitor; backups (spec Backups section); updates (PostgreSQL digest bumps by us, VM OS by the owner, base images weekly by CI); runbook list (deploy, rollback, restore, rotate secrets and certificates, VM-side setup, move to another cloud).
- [ ] **Step 5: Section 5 Moving to another cloud.** Images and environment-variable configuration are portable; Azure-specific parts are Bicep in `deploy/azure/`, the CD workflow, Key Vault references, and the Azure Monitor exporter registration. A move needs new deployment files for the target platform, PostgreSQL restore from the latest backup, and DNS changes.
- [ ] **Step 6: Section 6 Scaling stages.** Stage 0: this design (one `api` replica). Stage 1: larger `api` size or the idle-pricing finding. Stage 2: more than one `api` replica (Redis backplane or Azure SignalR) and a managed or dedicated PostgreSQL (owner approval). Stage 3 unchanged. Keep the invariants paragraph.
- [ ] **Step 7: Verify.** `rg -n "Caddy|Compose|B2pts|West Europe|environment file|SSH" docs/architecture/deployment.md` prints only the `deploy/vm/` compose mention. No em-dashes.

### Task 4: Security and privacy, overview, product scope

**Files:**
- Modify: `docs/architecture/security-and-privacy.md` (section 5 first bullet, section 6 bullets 1, 2, 5, 6, section 7 first bullet)
- Modify: `docs/architecture/overview.md` (lines 23, 37-38, 45-47, 59-65, 69-92 diagram, 121-123 section 6.3, 246-257 section 9, 270, 278, 294, 306)
- Modify: `docs/product/mvp-scope.md:16`

**Interfaces:**
- Consumes: ADR-0018 link, `deployment.md` section names from Task 3.

- [ ] **Step 1: Security section 5 and 6.** TLS terminated by Container Apps ingress with managed certificates (HSTS, headers, CSP unchanged). Replace the VM bullet with: Game Over adds no VM login path; changes on the VM and in `proxy_group` only by runbook; no pipeline has access. Replace "PostgreSQL is not exposed outside the Docker network" with the spec's exposure and authentication rules (service tag rule, TLS 1.3, `hostssl` only, scram plus `clientcert=verify-full`, per-role certificates, superuser only on the local socket, failed-auth logging). Secrets bullet: Key Vault per environment, Container Apps secret references, managed identities, CD through per-environment federated credentials, CA private key offline. Backups bullet: add the restore-test rule (never into dev). Disk bullet unchanged.
- [ ] **Step 2: Security section 7.** "Azure West Europe" becomes "Azure North Europe (Ireland)".
- [ ] **Step 3: Overview.** Goal line 23 and constraint line 45: $20/month for dev and prod. Anti-goal line 37: "Monthly hosting cost above $20 for Game Over, or application code that requires a cloud-proprietary service to function". Line 38 unchanged. Section 4 table: rows A, A', B, C from the spec with the chosen row bold and linked to ADR-0018; the paragraph under it becomes one sentence on why A' (owner decisions). Section 5 diagram: Container Apps environment box (`web`, `api`) instead of the VM box, PostgreSQL on the owner's VM, Key Vault and Application Insights; Windows service and browser arrows go to `api` and `web`. Section 6.3 retitled "Edge: Container Apps ingress" (TLS, routing per app, WebSocket; client downloads per E12-F03). Section 9 table mirrors `deployment.md` section 6. Layout line 270: "Bicep, PostgreSQL compose for the VM, Dockerfiles". Line 278: budget $20. Line 294: "Container Apps with PostgreSQL on the owner's VM (ADR-0018)". Line 306: "Hosting region: Azure North Europe".
- [ ] **Step 4: MVP scope line 16.** "Operations: Azure Container Apps (dev and prod) with PostgreSQL on a shared VM, about $18/month, CI/CD, encrypted backups, monitoring."
- [ ] **Step 5: Verify.** `rg -n "Caddy|West Europe|\\$15|single VM|1 GiB|Docker network" docs/architecture/overview.md docs/architecture/security-and-privacy.md docs/product` prints nothing. No em-dashes.

### Task 5: Agent-facing files

**Files:**
- Modify: `AGENTS.md:22` (budget rule), `AGENTS.md:47` (layout line for `deploy/`)
- Modify: `.agents/project-context.md:8-10`
- Modify: `.agents/rules/deploy.md:13-16`

**Interfaces:**
- Consumes: ADR-0018 path.

- [ ] **Step 1: AGENTS.md.** Line 22: "Hosting budget is $20/month for all Game Over resources (dev and prod together). Never add a paid resource or cloud-proprietary runtime service without owner approval, an ADR, and an update to `docs/architecture/cost-model.md`." Line 47: `deploy/            Bicep, PostgreSQL compose for the VM, Dockerfiles, dev compose`.
- [ ] **Step 2: project-context.md.** Database: "PostgreSQL in a container on the owner's VM (shared by dev and prod, TLS with client certificates), EF Core + Npgsql, ...". Edge: "Container Apps ingress (TLS, routing, WebSocket)". Hosting: "Azure Container Apps in North Europe, environments `dev` and `prod` (ADR-0018). Images stay multi-arch (`linux/amd64`, `linux/arm64`)."
- [ ] **Step 3: deploy.md.** Replace lines 13 to 16 with these rules (one bullet each): only Container Apps ingress and the PostgreSQL port on the VM (TLS plus client certificate, NSG service tag) are public; secrets only from Key Vault references or GitHub environment secrets, never in images, compose files, Bicep parameters files, or the repository; Azure-specific items only in `deploy/azure/`, the CD workflow, and the telemetry exporter registration; CI workflows have no Azure access, only the CD workflow through per-environment federated credentials; no pipeline gets rights in `proxy_group` or access to the VM (changes there by runbook); CPU and memory sizes on every container app and job, and a memory limit on every compose container. Keep line 17 (cost model) unchanged.
- [ ] **Step 4: Verify.** `rg -n "Caddy|1 GiB|environment file|ARM64 VM|\\$15" AGENTS.md .agents` prints nothing. No em-dashes.

### Task 6: Backlog

**Files:**
- Modify: `docs/backlog/epics/E01-platform.md` (line 3 goal, table rows lines 10 and 13-17, story `E01-F02-S01` lines 104-115)
- Modify: `docs/backlog/epics/E12-distribution.md:11`

**Interfaces:**
- Consumes: spec sections Spike, Who changes what, Deployment, Backups, Observability.

- [ ] **Step 1: E01 goal and feature rows.** Goal: "... within $20/month for dev and prod". Rewrite rows (keep IDs, release, priority):
  - E01-F02 "Hosting cost and sizing spike": the spec's Spike section in one sentence; depends on E01-F05 and the hub and sync stories (E11-F01 and E04 sync, use the IDs that exist in those epics; if unclear, write "SignalR hub and device sync endpoint (M1)").
  - E01-F05 "Azure infrastructure": Bicep for `gameover-dev` and `gameover-prod` (Container Apps environment, apps, jobs, Key Vault, identity, Log Analytics, Application Insights, backup storage in prod), budgets; runbook for `proxy_group` and the VM (NSG rules, DNS label, PostgreSQL compose in `deploy/vm/`, CA and certificates, roles); North Europe. Depends on E01-F04.
  - E01-F06 "Deployment pipeline": CD workflow with per-environment federated credentials and GitHub environments, `migrate` job before app update, smoke test, promotion of the same tag to prod with approval, rollback by tag or revision; `web` and `api` independent (ADR-0017). Depends on E01-F04, E01-F05.
  - E01-F07 "Backups and restore": nightly `backup` job in prod, encryption, 14-day lifecycle, soft delete, monthly restore test into `gameover_restore_test`. Depends on E01-F05.
  - E01-F08 "Observability": OpenTelemetry SDK with the exporter in host composition, Application Insights, daily caps, health probes, free uptime monitor, alert email, client error reports endpoint, no personal data. Depends on E01-F06.
  - E01-F09 "Operations runbooks": deploy, rollback, restore, rotate secrets and certificates, VM-side setup, move to another cloud, account recovery support process.
- [ ] **Step 2: Story E01-F02-S01.** Rename to "Hosting cost and sizing spike"; status stays `Todo`; update `Depends on` like the row. Acceptance criteria from the spec's Spike section (dev environment with `api` at min 1, 70 SignalR connections, sync every 5 minutes, panel requests, at least 3 days; record billed meters per day, peak API memory, p95 latency including the database round trip, panel cold start; results in `cost-model.md` section 3; decision rule; `api` back to min 0 afterwards). Note: spike code in `spikes/hosting/`, not production code; it must finish before prod is created.
- [ ] **Step 3: References to the old spike.** `rg -n "E01-F02" docs .agents` and fix any text that describes E01-F02 as a memory spike on a 1 GiB VM (expected: ADR-0016 consequence already changed in Task 1, plus the E02-F05-S01 notes if they mention it). Do not change dependency IDs.
- [ ] **Step 4: E12-F03.** "publish via Caddy" becomes "publish on our own domain (host decided in this feature, ADR-0018)".
- [ ] **Step 5: Verify.** `rg -n "Caddy|West Europe|1 GiB|ARM64 VM|\\$15|SSH" docs/backlog` prints nothing except historical story notes of Done stories (do not edit Done story notes). No em-dashes.

### Task 7: Consistency check

**Files:**
- None (read-only checks; fixes go back into the file of the task that owns it)

- [ ] **Step 1: Stale-term scan.** Run `rg -n -i "caddy|west europe|westeurope|\\$15|1 gib|b2pts|docker compose on|environment file on|single vm" AGENTS.md .agents docs --glob '!docs/superpowers/**' --glob '!docs/architecture/decisions/000[1-9]*' --glob '!docs/architecture/decisions/001[0-5]*'`. Expected: no hits, except notes of Done stories in the backlog and `docs/operations/local-development.md` if it only describes the dev compose stack. Report every remaining hit with a reason.
- [ ] **Step 2: Link check.** For every Markdown file changed in Tasks 1 to 6, list relative links (`rg -o "\]\(([^)#]+)" -r '$1'`) and confirm each target file exists; for links with `#anchor` into `deployment.md` or `cost-model.md`, confirm the heading exists. Expected: all resolve.
- [ ] **Step 3: Em-dash and wrap check.** `rg -n "\x{2014}" AGENTS.md .agents docs --glob '!docs/superpowers/**'` prints nothing. Spot-check the new ADR and the rewritten files for paragraphs broken across lines.
- [ ] **Step 4: Report** the list of changed files to the owner for review. Do not commit.

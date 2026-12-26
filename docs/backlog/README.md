# Backlog

Hierarchy: Epic (`E01`) > Feature (`E01-F01`) > Story (`E01-F01-S01`). One file per epic in [epics/](epics/). Stories are added to the epic files when a feature is planned in detail.

Release tags:

- `MVP`: closed beta for about 10 EU families.
- `Public`: needed before public launch, not for the beta.
- `Post-MVP`: later product releases.

Priority inside a release: `Must`, `Should`, `Could`. A beta ships with all `Must` items; `Should` items ship if they fit; `Could` items are cut first.

## MVP epics

| Epic | Title | Goal |
|---|---|---|
| [E01](epics/E01-platform.md) | Platform foundation | Repository, CI/CD, infrastructure, backups, observability |
| [E02](epics/E02-identity.md) | Identity and access | Parent accounts, external login, recovery, OAuth server |
| [E03](epics/E03-family.md) | Family management | Families, children, co-parents, PINs |
| [E04](epics/E04-devices.md) | Device enrollment | Pairing PCs, mapping Windows accounts to children |
| [E05](epics/E05-policies.md) | Screen time policies | Rules, device and shared limits, grants, requests, shared policy engine |
| [E06](epics/E06-windows-service.md) | Windows service | Session tracking, accounting, enforcement, sync, offline |
| [E07](epics/E07-windows-agent.md) | Windows agent UI | Tray, warnings, overlay, PIN prompt, pairing UI |
| [E08](epics/E08-anti-tamper.md) | Anti-tamper | Bypass protection, tamper events, bypass test suite |
| [E09](epics/E09-web-panel.md) | Parent web panel | All parent screens, responsive, live updates |
| [E10](epics/E10-theming.md) | Theming | Design tokens, runtime switch in both clients, three themes |
| [E11](epics/E11-realtime-notifications.md) | Realtime and notifications | SignalR hub, email notifications |
| [E12](epics/E12-distribution.md) | Client distribution and updates | Installer, signing, auto-update, onboarding guide |
| [E13](epics/E13-privacy.md) | Privacy and compliance | GDPR basics: notice, export, deletion, retention |
| [E14](epics/E14-beta.md) | Closed beta program | Invite-only access, feedback, beta exit criteria |
| [E15](epics/E15-e2e-scenarios.md) | End-to-end scenarios | Scenario catalog and automated server and panel scenarios against built images |

Post-MVP epics: [post-mvp.md](epics/post-mvp.md).

## Milestones (MVP)

| Milestone | Content | Done when |
|---|---|---|
| M0 Foundation | E01-F01, E01-F03, E01-F04, E02-F05 spike on OpenIddict flows | Skeleton builds in CI |
| M1 Walking skeleton | Thin slice through E02, E03, E04, E05, E06, E07: register, create family, pair a PC, map an account, set a daily limit, PC enforces with a basic overlay | One real PC is controlled end to end from the web panel on a dev environment |
| M2 Feature complete | All remaining `Must` features | Every MVP `Must` feature accepted |
| M3 Beta hardening | E08 bypass test suite, E12 updates, E13 privacy, E01 hosting cost spike (E01-F02) before production deploy, backups, monitoring | Bypass checklist passes, hosting cost within budget or escalated to owner, restore test passes, auto-update tested from N-1 to N |
| M4 Beta launch | E14 onboarding of families | First families onboarded |

## Stories

Stories are written per milestone, just before the milestone starts. Current coverage: **M0 and M1**.

Story format (in the epic file, under `## Stories`):

```
### E01-F01-S01 Title
Milestone: M0 | Status: Todo | Depends on: E01-F01-S02

Short description of the outcome.

Acceptance criteria:
- Checkable statement, ideally an automated test.

Notes: constraints, hints, out of scope.
```

Statuses: `Todo`, `In progress`, `Blocked`, `Done`, `Superseded by <ID>` (closed without merging, the named story replaces it). A story is sized to 1-3 days of work for one developer with AI agents; split it if larger.

### M0 story order (14 stories)

1. E01-F01-S01..S05 (skeleton).
2. In parallel: E01-F03-S01..S02 (dev environment), E01-F04-S01..S06 (CI, code inspection, and images).
3. E02-F05-S01 (OpenIddict spike).

E01-F02-S01 (hosting cost and sizing spike) moved to M3: it needs the SignalR hub and the sync endpoint and must finish before prod is created ([ADR-0018](../architecture/decisions/0018-azure-container-apps-shared-vm-postgresql.md)).

### M1 story order (58 stories, walking skeleton)

Next, before any other story: E01-F01-S13 (rename to Brushka). It touches almost every file, so no other story runs in parallel.

Three tracks; within a track follow the order, across tracks follow the `Depends on` fields.

1. Server: E01-F04-S07, E10-F01-S01, E03-F01-S02, E02-F01-S01, E15-F01-S01, E01-F01-S06, E02-F01-S02, E02-F05-S05, E02-F05-S02, E02-F05-S06, E02-F01-S06, E02-F05-S03, E02-F05-S04, E02-F01-S08, E03-F01-S01, E02-F02-S01, E02-F02-S03, E03-F02-S01, E05-F01-S01, E04-F01-S01, E04-F01-S02, E04-F02-S01, E01-F01-S09, E05-F02-S01, E01-F03-S08, E01-F03-S09, E06-F06-S01, E05-F02-S02, E15-F02-S01, E02-F05-S07, E01-F01-S08. Parents sign in through an external provider since [ADR-0024](../architecture/decisions/0024-external-identity-provider.md); E02-F05-S07 decides where it runs before the first deployment that needs sign-in.
2. Web panel: E09-F11-S01, E09-F11-S02, E09-F01-S01, E09-F07-S01, E09-F06-S01, E09-F06-S02, E09-F03-S01, E15-F03-S01.
3. Windows: E06-F01-S01, E06-F01-S02, E01-F03-S04, E06-F05-S01, E06-F01-S04, E06-F02-S01, E06-F08-S01, E07-F01-S01, E07-F07-S01, E04-F01-S03, E04-F02-S02, E06-F03-S01, E06-F01-S07, E06-F03-S02, E06-F06-S02, E07-F04-S01, E06-F04-S01.
4. Finish: E01-F03-S05 (M1 end-to-end scenario).

### M1 acceptance scenario

On the dev environment: a parent registers, verifies email (dev mail catcher), creates a family and a child, pairs a Windows 11 test VM with a code, maps a standard Windows account to the child, sets today's limit to 2 minutes. The child signs in on the VM, after 2 minutes the overlay appears; killing the agent leads to logoff within the grace period; disconnecting the network does not stop enforcement; usage appears in the database after reconnect.

## MVP scope summary

See [../product/mvp-scope.md](../product/mvp-scope.md).

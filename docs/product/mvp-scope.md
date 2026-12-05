# MVP Scope

Release: **closed beta, about 10 families, EU.** Full feature list with priorities in [../backlog/README.md](../backlog/README.md).

## In the MVP

- Parent accounts: email and password, Google and Microsoft sign-in, email verification, password reset, account recovery. Invite-only during the beta.
- Family: Owner and Admin parents, co-parent invitations, child profiles, several labeled PINs, audit log.
- Devices: pair Windows 11 PCs with a code, map Windows accounts to children, see status, unpair, warning for child accounts with admin rights.
- Rules per child: daily limit per weekday, allowed time windows, limit shared across PCs or per PC, extra time grants, PIN unlock on the PC.
- Windows client: service plus agent, per-account accounting on shared PCs, warnings, "time is up" overlay, offline enforcement, auto-update from the first release.
- Anti-tamper: protections from the security doc and a bypass test suite run before each release.
- Parent web panel: phone-friendly, live updates, usage reports for 7 and 30 days, alerts.
- Themes: light, dark, child-friendly, switched at runtime in the panel and the agent. English and Russian UI.
- Privacy: privacy notice and beta terms, data export, deletion, retention jobs. EU hosting.
- Operations: Azure Container Apps (dev and prod) with PostgreSQL on a shared VM, about $18/month, CI/CD, encrypted backups, monitoring.

## Should-have (ship if it fits)

Time requests from the child, lock now, session management, notification preferences, device silent alert, binary hardening, feedback channel, runbooks.

## Not in the MVP

- MFA as a requirement (optional TOTP is a Could), public code signing, legal review: before public launch.
- Custom or AI-generated images on the overlay, family chat, mobile apps, app blocking, web filtering, other platforms: post-MVP.

## Known beta limitations

- Windows SmartScreen warns at install (self-signed client).
- No high availability: server maintenance means a short outage; PCs keep enforcing offline.
- A child with Windows admin rights or physical access to firmware can bypass the protection.

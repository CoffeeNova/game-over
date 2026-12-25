# E13 Privacy and compliance

Goal: the closed beta meets GDPR basics for EU families.

Architecture: [security](../../architecture/security-and-privacy.md) section 7.

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E13-F01 | Privacy notice and beta terms | Short notice listing data, purposes, sub-processors, retention; acceptance at sign-up; guardian confirmation when adding children | MVP | Must | E02-F05 |
| E13-F02 | Data export | Parent exports all family data as JSON | MVP | Must | E03-F01 |
| E13-F03 | Account and family deletion | Hard delete with backup expiry; covers external-login accounts | MVP | Must | E03-F07 |
| E13-F04 | Retention jobs | Usage intervals 90 days then aggregates, aggregates and audit 1 year, idempotent scheduled jobs | MVP | Must | E05-F02 |
| E13-F05 | Records of processing | Owner-maintained record in `docs/operations/` | MVP | Should | |
| E13-F06 | Legal review | Professional review of notice, terms, and processing before public launch | Public | Must | E13-F01 |

Notes on E13-F01 and E13-F03 ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)): sign-up happens at the identity provider; Zitadel can show links to the privacy notice and terms at registration and requires their acceptance ([external links](https://zitadel.com/docs/guides/manage/console/default-settings#external-links)). Deleting a parent account also deletes it at the provider. Zitadel deletes a user by changing its state and keeps the event history for audit ([user deletion](https://zitadel.com/docs/guides/manage/user/self-deletion)); whether personal data in old events can be erased must be settled before the first external family.

Notes on E13-F04 (from E05-F02-S01): delete rows of `policies.child_policy_versions` once the version that replaced them is older than 1 year. The current policy is another table and never expires.

Notes on E13-F04 (from E02-F01-S02): scheduled retention work uses the mechanism of [ADR-0022](../../architecture/decisions/0022-scheduled-jobs-as-container-jobs.md): `ICleanupJob` implementations run by the `cleanup` host command in a container job, never a hosted service in the API.

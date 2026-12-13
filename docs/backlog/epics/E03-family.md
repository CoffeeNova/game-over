# E03 Family management

Goal: a family group with two or more admin parents, child profiles, and parent PINs.

Architecture: [overview](../../architecture/overview.md) sections 6.1 and 7.

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E03-F01 | Create family | Create a family with name and time zone; creator becomes Owner | MVP | Must | E02-F05 |
| E03-F02 | Child profiles | Add, rename, change avatar, remove child profiles (display name and avatar only) | MVP | Must | E03-F01 |
| E03-F03 | Co-parent invitation | Invite by email, accept (single-use token), Admin role; works with email and external login accounts | MVP | Must | E03-F01, E11-F02 |
| E03-F04 | Member management | Remove an Admin, leave a family, transfer ownership, re-invite for recovery | MVP | Must | E03-F03 |
| E03-F05 | Parent PINs | Create, label, change, delete up to 10 PINs per family; sync to devices; audit which PIN was used | MVP | Must | E03-F01 |
| E03-F06 | Audit log | Record all rule, membership, PIN, and device changes; view in the panel | MVP | Should | E03-F01 |
| E03-F07 | Family deletion | Owner deletes the family and all its data (hard delete); devices unpaired | MVP | Must | E03-F01, E04-F04 |

## Stories

### E03-F01-S01 Create a family
Milestone: M1 | Status: Todo | Depends on: E02-F05-S06, E03-F01-S02

Acceptance criteria:
- A verified parent creates a family with a name (1 to 60 characters) and an IANA time zone; the creator becomes Owner.
- Unverified parents get 403 (test). Verified means `email_verified` from the identity provider, exposed by Identity `Contracts` ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)).
- In the MVP a parent belongs to at most one family; a second create returns 409. The data model allows many memberships for later.
- `GET` returns the caller's family with members and children.

### E03-F01-S02 Family scope enforcement
Milestone: M1 | Status: In progress | Depends on: E01-F01-S02

The central guard against cross-family access, built before the first family-scoped endpoint.

Notes:
- Decisions: recorded in [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md) (Family isolation) and [security and privacy](../../architecture/security-and-privacy.md) section 4. Approach A (`IFamilyOwned`, caller context, `ModuleDbContext`, and the `FamilyScope` filter live in the building blocks; the Families module resolves the caller). The context is filled with `ICallerContextWriter.Initialize`. Families stores a minimal membership table (`families.family_members`) until E03-F01-S01 adds the family aggregate.
- Deferred: the write guard (rejecting a write with a foreign `FamilyId`) moves to E03-F01-S01.

Acceptance criteria:
- A request context exposes the caller (parent or device) and its family IDs, resolved from the access token and checked against current membership. Tokens come from the identity provider ([ADR-0024](../../architecture/decisions/0024-external-identity-provider.md)); Identity maps their subject to our parent or device ID. Parent tokens carry no family claim. Device tokens carry the family set at pairing, which is checked against the device registry.
- EF Core global query filters restrict every family-owned entity to the caller's family; opting out requires an explicit, named method that is covered by an architecture test.
- A reusable integration test helper runs a request as a member of another family and asserts 404; every family-scoped endpoint added later must use it (documented in `.agents/rules/backend.md`).

### E03-F02-S01 Child profiles
Milestone: M1 | Status: Todo | Depends on: E03-F01-S01

Acceptance criteria:
- Owners and Admins add, rename, and remove child profiles. Fields: display name (1 to 40 characters) and an avatar chosen from a built-in set (no uploads).
- Removing a child unmaps its device accounts; its usage data is deleted (test).
- Cross-family tests for all endpoints.

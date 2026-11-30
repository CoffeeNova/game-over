---
paths: "src/Server/**, tests/Server/**, src/Shared/**"
---

# Backend rules

- .NET 11, nullable enabled, warnings as errors.
- One project per module (`Modules/<Name>`). Public surface: an interface project or `Contracts` namespace. Internals are `internal`.
- Each module owns one PostgreSQL schema and its own `DbContext`. No cross-schema queries, no foreign keys across modules (reference by ID).
- Family scope: every family-owned entity has `FamilyId`; apply EF Core global query filters and authorization handlers. Add a cross-family access test for every new endpoint.
- Devices authenticate as devices; a device token may only touch its own family and its own device accounts.
- Endpoints: minimal APIs or controllers under `/api/v1`, DTOs from `src/Shared/Contracts`. Validate input at the edge.
- SignalR messages are nudges only. Never send state that is not also available through REST.
- Background jobs must be idempotent and safe with several API instances (database-based locking).
- Configuration only through options bound from environment variables. No local file state.
- Time: inject `TimeProvider`; never call `DateTime.Now`. Store UTC.
- Migrations: EF Core, one per change, reviewed; run by the migration job, not at API startup.
- Logging: structured, no personal data (emails, names). Use IDs.
- Tests: NUnit, Shouldly, NSubstitute, AutoFixture (details in `csharp-style.md`); Testcontainers for PostgreSQL in integration tests.

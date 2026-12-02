# ADR-0002: PostgreSQL as the only database

Status: Accepted

## Context

Requirements for the database: speed and ease of development, low cost, runs in a container, portable. Domain logic lives in backend code. Load is negligible at launch (~10 families).

## Decision

PostgreSQL in a container, accessed through EF Core with the Npgsql provider. One schema per module. JSONB for flexible structures (policy rules, preferences). EF Core migrations, run as a one-shot job before the API starts.

Migrations are backward compatible with the previous release (expand/contract). The previous API version keeps serving requests while the job applies them, and a rollback switches only the image back; down migrations are never run. A release may add tables, nullable columns, or columns with a default, and may add a new shape next to an old one; removing an old shape waits for a later release in which no deployed code reads it. Rules for authors are in [backend.md](../../../.agents/rules/backend.md).

## Alternatives

- MongoDB in a container: viable. Rejected because multi-document transactions need a replica set even on one node ([docs](https://www.mongodb.com/docs/manual/core/transactions/)), the WiredTiger cache defaults to at least 256 MB ([docs](https://www.mongodb.com/docs/manual/core/wiredtiger/)) on a 1 GiB VM, and EF Core with Npgsql is the stack AI agents produce most reliably.
- Managed PostgreSQL, Azure SQL, Cosmos DB: see [cost-model.md](../cost-model.md).
- SQLite: no path to multiple API instances.

## Consequences

- Transactions available for multi-entity operations (for example accepting an invitation).
- Schema changes go through migrations; old data never needs dual-format reading code. During one release the schema may hold an old and a new shape side by side (expand/contract), but each code version reads only its own shape.
- After a rollback, data that the newer release wrote only into a new shape is not visible to the previous release until it is deployed again. Accepted for a single-instance MVP; a release that cannot accept this writes both shapes, designed in its story.
- Move to managed PostgreSQL at scaling stage 2 is a connection string change plus a dump and restore.

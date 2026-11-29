# ADR-0002: PostgreSQL as the only database

Status: Accepted

## Context

Requirements for the database: speed and ease of development, low cost, runs in a container, portable. Domain logic lives in backend code. Load is negligible at launch (~10 families).

## Decision

PostgreSQL in a container, accessed through EF Core with the Npgsql provider. One schema per module. JSONB for flexible structures (policy rules, preferences). EF Core migrations, run as a one-shot job before the API starts.

## Alternatives

- MongoDB in a container: viable. Rejected because multi-document transactions need a replica set even on one node ([docs](https://www.mongodb.com/docs/manual/core/transactions/)), the WiredTiger cache defaults to at least 256 MB ([docs](https://www.mongodb.com/docs/manual/core/wiredtiger/)) on a 1 GiB VM, and EF Core with Npgsql is the stack AI agents produce most reliably.
- Managed PostgreSQL, Azure SQL, Cosmos DB: see [cost-model.md](../cost-model.md).
- SQLite: no path to multiple API instances.

## Consequences

- Transactions available for multi-entity operations (for example accepting an invitation).
- Schema changes go through migrations; old data never needs dual-format reading code.
- Move to managed PostgreSQL at scaling stage 2 is a connection string change plus a dump and restore.

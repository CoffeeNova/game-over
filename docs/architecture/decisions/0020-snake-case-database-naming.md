# ADR-0020: snake_case database naming

Status: Accepted

## Context

Each server module owns one PostgreSQL schema and its own `DbContext` ([ADR-0002](0002-postgresql.md), [ADR-0014](0014-clean-architecture-modules.md)). By default EF Core with Npgsql names tables, columns, keys, and indexes after the C# names (`identity."AspNetUsers"`, `"UserName"`, `"PK_AspNetUsers"`). PostgreSQL folds unquoted identifiers to lower case ([lexical structure](https://www.postgresql.org/docs/current/sql-syntax-lexical.html#SQL-SYNTAX-IDENTIFIERS)), so every manual query, test query, and runbook command needs double quotes, and the PostgreSQL community advises against upper-case identifiers ([Don't Do This](https://wiki.postgresql.org/wiki/Don%27t_Do_This#Don.27t_use_upper_case_table_or_column_names)). No database is deployed yet, so names can still change without a rename migration.

## Decision

- All tables, columns, primary and foreign keys, indexes, and constraints use lower-case snake_case, through the package [`EFCore.NamingConventions`](https://github.com/efcore/EFCore.NamingConventions) 11.0.0 (Apache-2.0, on the [ADR-0011](0011-license-agpl.md) allowlist).
- The convention is applied in one place: `AddModuleDbContext` in `GameOver.BuildingBlocks.Infrastructure` calls `UseSnakeCaseNamingConvention()` for every module `DbContext`. Modules do not call it themselves and never override names back to PascalCase.
- The convention keeps names that a `DbContext` sets explicitly. A module that sets a name explicitly (`ToTable`, `HasColumnName`, `HasDatabaseName`) writes it in snake_case itself. Update of 2026-12-13 (owner decision): the model customizer that rewrote explicit upper-case names, added for ASP.NET Core Identity's own `ToTable("AspNetUsers")` and `HasDatabaseName("EmailIndex")` ([source](https://github.com/dotnet/aspnetcore/blob/main/src/Identity/EntityFrameworkCore/src/IdentityUserContext.cs)), was removed because no module uses a framework model that sets such names any more (ADR-0024). A future framework model with upper-case names needs its own rewrite step.
- The migrations history table keeps its EF Core default name `"<schema>"."__EFMigrationsHistory"`, the only quoted identifier left (PostgreSQL also names the table's not-null constraints after it). The naming convention renames its columns (`migration_id`, `product_version`) but not the table; renaming the table would need a replaced `IHistoryRepository` service (more code that depends on EF Core internals), and nobody queries it by hand except the migration tests.
- The existing migrations were deleted and each module regenerated a single `Initial` migration (E02-F01-S01), allowed only because no database had been deployed.

## Alternatives

- Keep PascalCase: no package, but every manual query needs quotes and differs from PostgreSQL conventions.
- Manual `ToTable` / `HasColumnName` per entity: no package, but every entity, key, and index needs explicit names, a new module or property can forget them, and ASP.NET Core Identity and OpenIddict tables would need their own configuration.

## Consequences

- SQL works without quotes: `SELECT * FROM identity.users;`.
- Names in SQL differ from C# names: `ParentUser.NormalizedEmail` is `normalized_email`, the primary key of users is `pk_users`, Identity's `EmailIndex` is `email_index`. OpenIddict tables will be renamed too once added.
- Owner decision: the Identity module drops ASP.NET Core Identity's `AspNet` table prefix, because the `identity` schema already sets its tables apart. `IdentityDbContext` maps them to `users`, `user_claims`, `user_logins`, and `user_tokens` with `ToTable`. Identity's documentation and samples still say `AspNetUsers`. Update of 2026-12-11: the Identity module no longer uses ASP.NET Core Identity; its only table is `identity.parents` (ADR-0024).
- One more dependency in the data access path; on an EF Core major upgrade the package must ship a matching version first.
- Local databases created before this change must be recreated once ([local development](../../operations/local-development.md)).

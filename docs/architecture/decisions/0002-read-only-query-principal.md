# 0002. Read-only query principal

## Status

Accepted

## Context

- A single owner-level connection (`DefaultConnection`, Trusted_Connection) was shared by EF Core/migrations and by AI-generated SQL execution and schema discovery.
- The keyword-based `SqlValidator` was the only control preventing AI-generated SQL from writing or reading internal tables.
- Database permissions should be the final defense behind validation.

## Decision

- Add a separate `AnalyticsReadOnly` connection string, used by `SqlServerSqlExecutor` and `SqlServerSchemaProvider`. `DefaultConnection` remains for EF Core and migrations only.
- The connection uses SQL login `lampros_query_reader`, a member of role `lampros_query_reader_role`, which has an explicit `GRANT SELECT` allow-list on business tables and database-scope `DENY`s for writes and DDL.
- Provisioning is an idempotent script (`Persistence/Scripts/create-readonly-principal.sql`) with the password supplied as a sqlcmd variable; see `docs/database/read-only-principal.md`.
- If `AnalyticsReadOnly` is not configured the app throws; there is no fallback to `DefaultConnection`.
- Because `INFORMATION_SCHEMA` is permission-filtered, internal tables are automatically hidden from the AI prompt.

## Alternatives considered

- **Docs only / repoint `DefaultConnection` to a read-only login**: breaks EF migrations.
- **`db_datareader`**: exposes `AnalyticsQueries` and `__EFMigrationsHistory`.
- **Role and grants in an EF migration**: mixes environment-specific security into migrations; logins are server-level and differ on Azure SQL.
- **Runtime verification of the read-only identity** (`IS_ROLEMEMBER` / `HAS_PERMS_BY_NAME`) at startup or per query: extra round trip, requires the database at startup, and breaks the current API tests.

## Consequences

- Two connection strings to configure.
- Manual one-time setup per environment (requires mixed-mode authentication).
- New business tables need an explicit `GRANT SELECT`.
- The AI cannot see or query internal tables.
- A misconfigured `AnalyticsReadOnly` pointing at an owner account silently removes the protection (not detected at runtime).

## Revisit when

- The app performs runtime writes (query history, caching, LAM-94 retention): introduce a dedicated app-runtime principal with write access to app-owned tables only, instead of the owner-level `DefaultConnection`.
- Schema changes become frequent: consider moving role and grants into migrations.
- Integration test infrastructure exists (LAM-77): consider runtime read-only verification.
- User-supplied data sources (LAM-33) arrive: per-source credentials.

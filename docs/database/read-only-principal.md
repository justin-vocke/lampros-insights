# Read-only database principal

## Purpose

`SqlServerSqlValidator` is a ScriptDom parser/AST-based check on AI-generated SQL (ADR 0003). Database permissions are the final defense behind it: even if a malicious or malformed statement passes validation, the database login running it cannot write or change anything.

The app uses two connection strings:

| Name | Used by | Identity |
| --- | --- | --- |
| `DefaultConnection` | EF Core, migrations | Owner-level (e.g. Windows auth) |
| `AnalyticsReadOnly` | `SqlServerSqlExecutor` (AI query execution) and `SqlServerSchemaProvider` (schema discovery) | `lampros_query_reader`, read-only |

The runtime job store uses a third, separate principal (`lampros_app`, see `docs/database/app-principal.md` and ADR 0006). The read-only principal is never granted access to `QueryJobs`, so AI-generated SQL cannot read stored questions. The table above lists `DefaultConnection` as used by EF; at runtime EF now uses `JobStore`, and `DefaultConnection` is read only by `dotnet ef`.

If `ConnectionStrings:AnalyticsReadOnly` is missing, the app fails with an `InvalidOperationException`. It never falls back to `DefaultConnection`. See ADR 0002.

## Prerequisite: mixed-mode authentication

The principal is a SQL login, so SQL Server must allow SQL authentication.

Check: `SELECT SERVERPROPERTY('IsIntegratedSecurityOnly');` (`0` = mixed mode enabled, `1` = Windows only).

Enable in SSMS: right-click the **server** node (not the database) -> Properties -> Security -> "SQL Server and Windows Authentication mode" -> OK -> restart the SQL Server service (e.g. `SQL Server (SQLEXPRESS)`).

If mixed mode is off, the script still succeeds, but connecting as `lampros_query_reader` fails with login error 18456. Keep the `sa` login disabled.

## Setup

Run once per environment, as an administrator, after migrations have created the tables:

```
sqlcmd -S <server> -E -i LamprosInsights.Infrastructure/Persistence/Scripts/create-readonly-principal.sql -v DatabaseName="LamprosInsightsDb" ReadOnlyPassword="<strong password>"
```

Both variables (`DatabaseName` and `ReadOnlyPassword`) are required. The script is idempotent. The password is applied only when the login is first created; rotate it later with `ALTER LOGIN [lampros_query_reader] WITH PASSWORD = '<new password>';` run as `sa` (it may land in shell history). In Compose, changing `READONLY_PASSWORD` in `.env` on an existing volume has no effect and causes login failures (SQL error 18456, API 500); use the `ALTER LOGIN` above or `bash scripts/dev.sh reset` (wipes local data; the seed is recreated).

The password must not contain a single quote (`'`) or double quote (`"`), and must satisfy the Windows password policy because `CHECK_POLICY = ON`.

### Running in SSMS

1. Connect to the server with an admin account (e.g. Windows authentication).
2. Open the script file.
3. Enable Query menu -> SQLCMD Mode (without it, `:setvar` and `$(...)` produce syntax errors).
4. Add these lines at the very top of the query window:
   ```
   :setvar DatabaseName "LamprosInsightsDb"
   :setvar ReadOnlyPassword "<strong password>"
   ```
5. Execute (F5) and confirm the final message "Read-only principal lampros_query_reader configured."
6. Do not save the file with the password in it: close without saving / discard changes.

Then put the connection string in the gitignored `appsettings.Development.json`, or in user secrets:

```
dotnet user-secrets set "ConnectionStrings:AnalyticsReadOnly" "Server=...;Database=LamprosInsightsDb;User ID=lampros_query_reader;Password=...;TrustServerCertificate=True;Application Name=LamprosInsights.Query;" --project LamprosInsights.Api
```

Never put it in `appsettings.json`.

## What is granted and denied

- Role `lampros_query_reader_role`, with the user `lampros_query_reader` as its only member.
- `GRANT SELECT` on `dbo.Customers`, `Orders`, `OrderItems`, `Invoices`, `Payments`, `Products`, `Regions`, `SalesReps`.
- `DENY` (database scope) on INSERT, UPDATE, DELETE, ALTER, EXECUTE, REFERENCES, CREATE TABLE, CREATE VIEW, CREATE PROCEDURE, CREATE FUNCTION, CREATE SCHEMA.

An explicit allow-list is used instead of `db_datareader` because `db_datareader` would also expose `AnalyticsQueries` (query history, which could include other users' questions) and `__EFMigrationsHistory`. Because `INFORMATION_SCHEMA` only shows objects the principal can access, those tables are also absent from the schema context sent to the AI. Future app-owned tables (e.g. a query cache) are accessed by trusted app code through the app's own connection, not this principal.

Adding a new business table requires adding a `GRANT SELECT` for it to the script and re-running it.

## Containers

With Docker Compose, the `db-init` job creates this principal automatically using the same `create-readonly-principal.sql` script. Only the `api` container receives its connection string. See `docs/development/docker.md`.

## Manual verification checklist

Connect directly as `lampros_query_reader` in SSMS or sqlcmd (bypassing the app, since `SqlServerSqlValidator` would block most of these first):

- [ ] `SELECT TOP 1 * FROM dbo.Orders;` succeeds.
- [ ] `SELECT TOP 1 * FROM dbo.AnalyticsQueries;` is denied.
- [ ] `INSERT`, `UPDATE`, `DELETE` against `dbo.Orders` are denied.
- [ ] `DROP TABLE dbo.Orders;` is denied.
- [ ] `CREATE TABLE dbo.Probe (Id int);` is denied.
- [ ] `EXEC` of a stored procedure (e.g. `EXEC sp_who;` or any user procedure) is denied where the procedure is database-scoped.
- [ ] `SELECT * INTO dbo.NewTable FROM dbo.Orders;` is denied.
- [ ] The app's schema context (`GetSchemaContextAsync`) no longer lists `AnalyticsQueries`.

## Known limitations

- `#temp` tables can still be created (session-scoped, in tempdb).
- The `public` role still exposes some catalog and server metadata.
- Expensive reads are bounded by the LAM-71 command timeout and row cap, not by permissions.
- `DENY` does not apply to `db_owner` or `sysadmin`. If `AnalyticsReadOnly` is misconfigured to use an owner account, this protection is silently lost.

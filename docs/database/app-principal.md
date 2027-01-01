# App database principal (job store)

## Purpose

The API persists asynchronous query jobs (`dbo.QueryJobs`, ADR 0006) with EF Core. It does so as `lampros_app`, a least-privilege SQL login, instead of the owner-level `DefaultConnection`.

| Name | Used by | Identity |
| --- | --- | --- |
| `DefaultConnection` | `dotnet ef` only (via `AnalyticsDbContextDesignTimeFactory`) | Owner-level |
| `AnalyticsReadOnly` | AI SQL execution and schema discovery | `lampros_query_reader` (never sees `QueryJobs`) |
| `JobStore` | EF Core job persistence in the API | `lampros_app` |

## Permissions

- `GRANT SELECT, INSERT, UPDATE` on `dbo.QueryJobs` only.
- No grants on business tables (`Customers`, `Orders`, ...).
- Database-scope `DENY` on `DELETE`, `ALTER`, `EXECUTE`, `REFERENCES` and `CREATE TABLE/VIEW/PROCEDURE/FUNCTION/SCHEMA`.
- Because `DELETE` is denied, retention (LAM-94) needs a separate mechanism.
- New app-owned tables need an explicit `GRANT` in `Persistence/Scripts/create-app-principal.sql`.

## Setup

Run once per environment, as an administrator, after migrations have created `dbo.QueryJobs` (Compose does this in `db-init`):

```
sqlcmd -S <server> -E -i LamprosInsights.Infrastructure/Persistence/Scripts/create-app-principal.sql -v DatabaseName="LamprosInsightsDb" AppPassword="<strong password>"
```

The script is idempotent. The password must not contain `'` or `"` and must satisfy the SQL Server password policy. It is applied only when the login is first created. Mixed-mode authentication is required (see `read-only-principal.md`).

Then set `ConnectionStrings:JobStore`, for example:

```
Server=<server>;Database=LamprosInsightsDb;User ID=lampros_app;Password=<APP_DB_PASSWORD>;TrustServerCertificate=True;Application Name=LamprosInsights.App;
```

Never point `JobStore` at a `db_owner` or `sysadmin` account: `DENY` does not apply to them.

## Rotating the password

The script sets the password only when the login is first created. Changing `APP_DB_PASSWORD` in `.env` later has no effect on an existing volume, and the API then fails to log in (SQL error 18456, surfacing as HTTP 500). Either:

- `bash scripts/dev.sh reset` (wipes local data; the seed is recreated), or
- `ALTER LOGIN [lampros_app] WITH PASSWORD = '<new password>';` run as `sa` (the statement may land in shell history).

## Integration tests

Opt-in tests prove the grants and the atomic status transitions against a real SQL Server (see CLAUDE.md for the command). They need `LAMPROS_TEST_APP_CONNECTION` and `LAMPROS_TEST_READER_CONNECTION`; `LAMPROS_TEST_OWNER_CONNECTION` is optional and only used to delete the rows the tests inserted, since `lampros_app` cannot delete.

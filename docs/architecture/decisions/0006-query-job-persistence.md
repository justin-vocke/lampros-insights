# 0006. Query job persistence

## Status

Accepted

## Context

- Asynchronous query execution (ADR 0004, epic LAM-124) needs a durable record of each job so clients can poll its status (LAM-133) and the worker can update it (LAM-129). Until now the application only read data (as the read-only principal, ADR 0002) and EF Core was used for migrations through the owner-level `DefaultConnection`.
- Job rows are written at runtime, from at least two hosts, and a job can be updated concurrently (for example a late "processing" message after the job already finished, or a success racing a failure).
- Questions and generated SQL are user-influenced and may be sensitive.

## Decision

- **Separate least-privilege app principal.** A new `JobStore` connection string uses SQL login `lampros_app` (role `lampros_app_role`) with `SELECT, INSERT, UPDATE` on `dbo.QueryJobs` only, and database-scope `DENY` on `DELETE`, `ALTER`, `EXECUTE`, `REFERENCES` and `CREATE` statements. It has no grants on business tables. Provisioned by `Persistence/Scripts/create-app-principal.sql`, run by `db-init` after migrations. The read-only principal never receives access to `QueryJobs`, so AI-generated SQL cannot read other users' questions.
- **EF Core at runtime only for app-owned tables.** `AnalyticsDbContext` is registered with `JobStore` and used for job persistence. AI-generated SQL execution and schema discovery stay on raw ADO.NET as the read-only principal.
- **Design-time factory keeps owner credentials for migrations only.** `AnalyticsDbContextDesignTimeFactory` reads `ConnectionStrings:DefaultConnection` so `dotnet ef` keeps working while the runtime context uses the restricted principal. `DefaultConnection` is no longer needed by the running API.
- **State machine in Domain.** `QueryJobTransitions` is the single source of truth: Processing from Pending; Succeeded from Processing; Failed from Pending or Processing. `QueryJob` enforces it and throws on illegal moves.
- **Conditional atomic transitions.** The store applies a transition as one `UPDATE ... WHERE Id = @id AND Status IN (allowed sources)` (`ExecuteUpdateAsync`). Zero rows affected is then resolved to `NotFound` or `Rejected`. Redelivered, late or racing messages therefore cannot corrupt a terminal state, and exactly one of two concurrent terminal transitions wins.
- **Safe error codes.** A job stores a short code from a fixed catalogue (`QueryJobErrorCodes`), never exception text. The API maps the code to a fixed user-safe message.
- **Status endpoint.** `GET /api/query-jobs/{jobId}` returns status, timestamps, generated SQL, row count, duration and (for failed jobs) the code and safe message. It never returns the question.
- **No result rows yet.** Only status and metadata are stored. Whether and how results are stored is decided in LAM-129; retention is LAM-94.
- **Data at rest and logging.** Questions and generated SQL are stored in `QueryJobs` but never logged; logs carry only the job id, target status and outcome.
- **No authentication yet.** Job ids are unguessable GUIDs but are the only access control until LAM-100.
- **Out of scope.** The legacy `AnalyticsQueries` table is left untouched (LAM-92).

## Alternatives considered

- **Use the owner `DefaultConnection` at runtime.** Simple, but gives the running API (and anything that compromises it) DDL and full data access. Rejected.
- **Grant the read-only principal access to `QueryJobs`.** Would expose stored questions to AI-generated SQL and weakens ADR 0002. Rejected.
- **Optimistic concurrency with a `rowversion` and load-modify-save.** Works but needs retry logic and extra round trips for what is a simple guarded update. Rejected.
- **A separate `DbContext` for jobs.** More wiring and a second migration history for one table. Rejected for now.

## Consequences

- Three connection strings (`DefaultConnection` for tooling, `AnalyticsReadOnly`, `JobStore`) and a new required `APP_DB_PASSWORD` for Compose.
- Existing environments must run the app principal script and apply the new migration.
- New app-owned tables need an explicit `GRANT` in the app principal script.
- The app principal cannot delete rows, so retention (LAM-94) needs a separate mechanism.
- Stored questions and SQL are sensitive data at rest.

## Revisit when

- Authentication arrives (LAM-100): scope jobs to their owner.
- Results are stored (LAM-129) or retention is implemented (LAM-94).
- `AnalyticsQueries` is reworked or removed (LAM-92).
- Job volume or latency calls for a different store.

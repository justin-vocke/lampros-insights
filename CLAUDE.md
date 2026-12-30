# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

LamprosInsights is an AI analytics / BI platform: a user asks a question in natural language, an LLM generates SQL Server SQL, the backend validates and runs it, and the React UI renders the results.
Lampros Insights is being developed as a portfolio-quality,
production-oriented analytics application.

Prioritize sound engineering practices, security, maintainability,
and realistic architectural decisions while avoiding unnecessary
complexity for the current MVP scope.

- Backend: .NET 8 Web API, clean architecture (`Api` → `Application` → `Domain`, with `Infrastructure` implementing Application abstractions)
- AI: OpenAI (`OpenAI` NuGet, `gpt-4.1-mini`), with Azure OpenAI planned (empty `Infrastructure/AI/AzureOpenAI/` folder)
- Database: SQL Server via EF Core 8
- Messaging: RabbitMQ with MassTransit 8.x (pinned, Apache-2.0), see ADR 0004 (`docs/architecture/decisions/0004-asynchronous-processing-with-message-broker.md`)
- Worker: `LamprosInsights.Worker` (.NET Worker Service) hosts message consumers; it references Infrastructure only
- Frontend: React 19 + Vite + TypeScript in `web/`

## Commands

Backend (from repo root):
```
dotnet build LamprosInsights.sln
dotnet run --project LamprosInsights.Api        # http://localhost:5284, https://localhost:7030; Swagger at /swagger in Development
```

EF Core migrations (DbContext lives in Infrastructure, startup project is Api):
```
dotnet ef migrations add <Name> --project LamprosInsights.Infrastructure --startup-project LamprosInsights.Api --output-dir Persistence/Migrations
dotnet ef database update --project LamprosInsights.Infrastructure --startup-project LamprosInsights.Api
```
Sample data: `LamprosInsights.Infrastructure/Persistence/Seed/seed.sql`.

Frontend (from `web/`):
```
npm install
npm run dev      # Vite dev server
npm run build    # tsc -b && vite build
npm run lint     # eslint
```
The dev server proxies `/api` to the API at `https://localhost:7030` (run the API with the `https` profile), or to `API_PROXY_TARGET` if set. See `web/.env.example`.

Containers (from repo root, needs Docker Desktop and a `.env` copied from `.env.example`):
```
bash scripts/dev.sh up      # or: docker compose up --build -d
```
Starts db, db-init, rabbitmq, api, worker and web. `.env` needs `APP_DB_PASSWORD` (the `lampros_app` login). Details: `docs/development/docker.md`.
For day-to-day development and debugging, run only the database in Docker (`docker compose up -d db db-init`) and the API/UI locally; see the hybrid section in `docs/development/docker.md`.

Tests (from repo root):
```
dotnet test LamprosInsights.sln
```
Backend unit tests live in `tests/LamprosInsights.Application.Tests` (xUnit, hand-written fakes in `Fakes/`, no mocking library). Domain unit tests also live there (`Domain/QueryJobs`). SQL validator tests live in `tests/LamprosInsights.Infrastructure.Tests`. `tests/LamprosInsights.Worker.Tests` covers the worker consumers (MassTransit in-memory harness), RabbitMQ options validation and the message contract golden-JSON/wire-identity tests (`Contracts/`), and holds an opt-in broker smoke test against the running Compose stack: `LAMPROS_BROKER_SMOKE=1 RabbitMq__Username=... RabbitMq__Password=... dotnet test tests/LamprosInsights.Worker.Tests --filter BrokerSmokeTests` (skipped otherwise). There are no frontend or other integration tests yet.

## Configuration

Copy `LamprosInsights.Api/appsettings.Development.json.example` to `appsettings.Development.json` (gitignored) or use `dotnet user-secrets`, and set `ConnectionStrings:DefaultConnection`, `ConnectionStrings:AnalyticsReadOnly`, and `OpenAI:ApiKey`. `DefaultConnection` is owner-level and used by EF design-time/migrations only: `AnalyticsDbContextDesignTimeFactory` reads it from the `ConnectionStrings__DefaultConnection` environment variable or the Api project's `appsettings.Development.json`/`appsettings.json` (user secrets are not read; no extra package). `JobStore` is the least-privilege `lampros_app` connection used by EF Core at runtime for job persistence (`QueryJobs` only; setup: `docs/database/app-principal.md`, ADR 0006). `AnalyticsReadOnly` is used by `SqlServerSqlExecutor` and `SqlServerSchemaProvider` (AI SQL execution + schema discovery) and must use the read-only principal (setup: `docs/database/read-only-principal.md`); there is no fallback to `DefaultConnection`. `OpenAIProvider` takes `IOptions<OpenAIOptions>` (`OpenAI:ApiKey`, required; `OpenAI:Model`, default `gpt-4.1-mini`, set in `appsettings.json`). Required settings (`OpenAI:ApiKey`, `OpenAI:Model`, `ConnectionStrings:AnalyticsReadOnly`, `ConnectionStrings:JobStore`) are validated at host start (`ValidateOnStart`), so the app fails fast naming the missing setting, while `dotnet ef` design-time still works. `DefaultConnection` is not in `appsettings.json`; it exists only in your local file (or env) for EF/migrations. `OpenAIServiceCollectionExtensions` is an empty placeholder. Health endpoints: `/health/live` (no checks) and `/health/ready` (database `SELECT 1` as the read-only principal); see `docs/development/docker.md`.

RabbitMQ settings (`RabbitMq:Host`, `Port`, `VirtualHost`, `Username`, `Password`) are required by both the API and the worker and validated at startup; in containers they come from `RABBITMQ_USER`/`RABBITMQ_PASSWORD` in `.env` (add them to an existing `.env`; see `docs/development/docker.md`).

## Architecture: the question → SQL → results pipeline

The single vertical slice is `POST /api/analytics/generate-sql` (`AnalyticsController`), orchestrated by `Application/Features/Analytics/Services/AnalyticsService.GenerateSqlAsync`:

1. `ISchemaProvider.GetSchemaAsync` — `SqlServerSchemaProvider` reads `INFORMATION_SCHEMA.COLUMNS` as the read-only principal and returns a structured `DatabaseSchema` (`TableSchema` with schema name/name/columns). It is fetched once per request and used for both the prompt and validation.
2. `AnalyticsPromptBuilder.BuildSqlGenerationPrompt` — formats the `DatabaseSchema` as plain text; all prompts are centralized in `Application/Features/Analytics/Prompts/`.
3. `IAIProvider.GenerateSqlAsync` — `Infrastructure/AI/OpenAI/OpenAIProvider` returns raw SQL text.
4. `ISqlValidator.Validate(sql, schema)` — `SqlServerSqlValidator` (Infrastructure, ADR 0003) parses with ScriptDom (`TSql160Parser`), rejects syntax errors and multiple statements/batches, then applies `SqlServerReadOnlyPolicy` on the AST: a statement-level allow-list (only `SelectStatement`, which covers CTEs and set operations) plus a deny-list for `SELECT ... INTO`, external data access (OPENROWSET/OPENDATASOURCE/OPENQUERY) and linked-server names. If that passes, `SqlServerReferencePolicy` checks the AST against the schema snapshot (unknown tables, cross-database names, user-defined functions, sequences, hints, unknown columns where certain). Comments are allowed (parser trivia). Database permissions (ADR 0002) are the backstop.
   Invalid SQL is returned to the caller with errors and is never executed.
  
   **Current limitation:** Validation is parser/AST-based and
   schema-aware, but column checks are partial by design (only where
   resolution is certain), so some invalid columns still surface as
   SQL Server errors.

   **Required security standard:** SQL validation must account for
   SQL syntax and statement structure, not rely exclusively on
   keyword matching. All generated SQL must pass validation before
   execution.
5. `ISqlExecutor.ExecuteAsync` — `SqlServerSqlExecutor` runs the SQL with raw ADO.NET (`SqlConnection`, not EF) and returns a schema-agnostic `AnalyticsQueryResult` (column definitions + rows as `Dictionary<string, object?>` + timing).

Query jobs (LAM-133, ADR 0006): `Domain/QueryJobs` holds the `QueryJob` entity and `QueryJobTransitions` state machine (Pending, Processing, Succeeded, Failed). `Application/Features/QueryJobs` holds `IQueryJobStore`, `QueryJobService`, the `QueryJobErrorCodes` catalogue and `QueryJobStatusResponse` (never contains the question). `Infrastructure/Persistence/QueryJobs/EfQueryJobStore` applies status transitions as single conditional `ExecuteUpdateAsync` statements. Endpoint: `GET /api/query-jobs/{jobId:guid}` (200 status, 404 problem+json). Only status and metadata are stored, no result rows; nothing creates jobs yet (LAM-129). Opt-in SQL integration tests: `LAMPROS_SQL_INTEGRATION=1 LAMPROS_TEST_APP_CONNECTION=... LAMPROS_TEST_READER_CONNECTION=... [LAMPROS_TEST_OWNER_CONNECTION=...] dotnet test tests/LamprosInsights.Infrastructure.Tests --filter EfQueryJobStoreIntegrationTests` (skipped otherwise; the owner connection is optional and only used to delete the tests' rows).

Messaging: `Infrastructure/Messaging/AddLamprosMessaging` registers MassTransit over RabbitMQ for both hosts (API publish-only, worker with consumers). MassTransit/RabbitMQ types must stay in Infrastructure and the host projects, never Application or Domain. The bus health check is tagged `broker`, not `ready`, so `/health/ready` stays database-only.

Message contracts live in the dependency-free `LamprosInsights.Contracts` project (referenced by Infrastructure only; Application and Domain must not reference it or MassTransit). Application publishes through the primitive-only `IQueryExecutionPublisher`, implemented by `MassTransitQueryExecutionPublisher`. Wire identity is namespace + type name, so never rename or move a contract; versioning rules are in ADR 0005 (`docs/architecture/decisions/0005-message-contract-versioning.md`) and the catalogue is in `docs/messaging/contracts.md`.

Interfaces live in `Application/Features/Analytics/Abstractions` (plus `Validation/ISqlValidator`); implementations live in `Infrastructure`; all DI wiring is in `LamprosInsights.Api/Program.cs` (everything scoped). Application code is organized by feature folder (`Features/Analytics/{Abstractions,Dtos,Models,Prompts,Services,Validation}`).

`Domain/Analytics` holds the sample business entities (Customer, Order, OrderItem, Invoice, Payment, Product, Region, SalesRep) plus `AnalyticsQueries` (query history). They are mapped in `AnalyticsDbContext` via `IEntityTypeConfiguration` classes in `Infrastructure/Persistence/Configurations`. EF is used for schema/migrations; analytics queries themselves bypass EF.

The frontend (`web/src`) currently renders hardcoded sample data in `App.tsx`; it is not yet wired to the API. `ResultsTable` is meant to render any result shape dynamically.

## Architectural Decision Making

- For significant architectural changes, evaluate alternatives before
  implementation.
- Explain the trade-offs involving complexity, maintainability,
  security, reliability, performance, and operational cost.
- Prefer the simplest architecture that satisfies current requirements.
- Document significant, accepted architectural decisions as ADRs
  under `docs/architecture/decisions/`.
- Do not introduce distributed systems patterns or infrastructure
  solely for hypothetical future scalability.

## Agent workflow

- The default agent is `architect` (`.claude/settings.json`). It investigates, plans (skill `lampros-feature-planning`), waits for explicit user approval, delegates implementation to the `developer` agent, and reviews results (skill `lampros-code-review`). The architect never edits files or runs commands.
- The developer implements only approved plans, follows the Git and Secrets rules in `.claude/agents/developer.md`, and commits/pushes only when asked.
- Agent definitions: `.claude/agents/`; skills: `.claude/skills/`.
- Permissions: shared deny/ask rules in `.claude/settings.json` (committed); personal allow rules in `.claude/settings.local.json` (gitignored).

## Engineering Standards

- Controllers stay thin; services handle orchestration.
- Domain must not depend on Application, Infrastructure, or Api.
- Application must not depend on Infrastructure or Api.
- Infrastructure implements abstractions defined by Application or Domain.
- Api is responsible for HTTP concerns and dependency injection configuration.
- Avoid introducing circular dependencies between projects.
- Never call OpenAI directly — always go through `IAIProvider`. Prompts stay centralized and reusable.
- Treat all AI-generated SQL as untrusted.
- Never bypass SQL validation.
- SQL execution must use appropriately restricted, read-only
  database credentials.
- Apply query execution timeouts and result limits.
- Validation must account for SQL syntax and statement structure,
  not rely exclusively on keyword matching.
- Never expose database credentials to AI providers.
- Use structured logging for application operations.
- Log relevant metadata such as request IDs, execution duration,
  provider, status, and error details.
- Never log API keys, credentials, or sensitive customer data.
- Do not log full AI prompts, generated SQL, or query results
  by default.
- If diagnostic logging of prompts or SQL is introduced, it must
  be explicitly configurable, appropriately redacted, and
  protected.
- Frontend: functional components and hooks, API calls centralized in a `/api` folder, no business logic in the UI, schema-agnostic result tables, minimal UI.
- Build vertical slices first (Question → AI → SQL → DB → UI). Avoid premature optimization: no microservices, no event-driven architecture, no complex caching yet.
- Before introducing a new NuGet or npm dependency, explain why it is
  necessary and whether existing functionality can solve the problem.
- Prefer established, actively maintained dependencies.

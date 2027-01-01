# Lampros Insights

Lampros Insights is an AI analytics platform. You ask a question in natural language; the backend has an LLM generate SQL Server SQL, validates it (parser-based, schema-aware, read-only), runs it with a read-only database login, and the React UI renders the results. Stack: .NET 8 Web API (clean architecture), SQL Server with EF Core 8, OpenAI, React + Vite + TypeScript.

## Running it

| Mode | When | Where |
| --- | --- | --- |
| Full Docker stack | Try everything with one command | [docs/development/docker.md](docs/development/docker.md) |
| Hybrid (DB in Docker, API/UI local) | Day-to-day development and debugging | [Hybrid section](docs/development/docker.md#hybrid-database-in-docker-api-and-ui-on-your-machine) |
| No Docker | Your own SQL Server | Commands in [CLAUDE.md](CLAUDE.md) |

Quick start: `cp .env.example .env`, fill in the required values (database passwords, OpenAI key, RabbitMQ user/password), then `bash scripts/dev.sh up`. UI: http://localhost:8080.

## Configuration

| Setting | Purpose | Container mode (`.env`) | Local / hybrid |
| --- | --- | --- | --- |
| `MSSQL_SA_PASSWORD` | SQL Server `sa` password (db and db-init only) | `.env` | not used |
| `READONLY_PASSWORD` | Password of the `lampros_query_reader` login | `.env` | inside `ConnectionStrings:AnalyticsReadOnly` |
| `APP_DB_PASSWORD` | Password of the `lampros_app` login (query job persistence) | `.env` | inside `ConnectionStrings:JobStore` |
| `OPENAI_API_KEY` / `OpenAI:ApiKey` | OpenAI API key (required) | `.env` (`OPENAI_API_KEY`) | `OpenAI:ApiKey` |
| `OpenAI:Model` | Chat model (default `gpt-4.1-mini`) | default from `appsettings.json` | optional override |
| `ConnectionStrings:AnalyticsReadOnly` | Read-only connection for AI SQL and schema discovery (required) | built by Compose | required |
| `ConnectionStrings:JobStore` | Least-privilege `lampros_app` connection for EF Core job persistence (required) | built by Compose | required |
| `ConnectionStrings:DefaultConnection` | Owner-level connection, EF migrations only (read by the design-time factory) | not given to the API | required for `dotnet ef` only |
| `QueryExecution:MaxRows` / `CommandTimeoutSeconds` | Result row cap and SQL timeout (defaults 100 / 30) | default | `appsettings.json` |
| `RABBITMQ_USER` / `RABBITMQ_PASSWORD` | RabbitMQ credentials (required; the `guest` account is not used) | `.env` (broker, API and worker) | `RabbitMq:Username` / `RabbitMq:Password` |
| `RabbitMq:Host` / `Port` / `VirtualHost` | Broker address (defaults: port 5672, vhost `/`; host is required) | `rabbitmq` (set by Compose) | `RabbitMq:Host` = `localhost` |
| `DB_NAME` | Database name (default `LamprosInsightsDb`) | `.env` (optional) | inside the connection strings |

"Local / hybrid" values go in `LamprosInsights.Api/appsettings.Development.json` (copy the `.example` file) or `dotnet user-secrets` (the API project has a `UserSecretsId`).

### Secret handling

- Never commit `.env` or `appsettings.Development.json`. Both are gitignored and excluded from Docker images.
- The API never receives `sa` credentials; it runs queries only as the read-only login.
- The API refuses to start if `OpenAI:ApiKey`, `OpenAI:Model`, `ConnectionStrings:AnalyticsReadOnly`, `ConnectionStrings:JobStore` or `RabbitMq:Host`/`Username`/`Password` is missing; the error names the setting, never its value.

## Health endpoints

`/health/live` (process is up) and `/health/ready` (database reachable; the broker is deliberately not part of readiness). Details in [docs/development/docker.md](docs/development/docker.md#health-checks).

## Messaging

RabbitMQ plus MassTransit 8 (see [ADR 0004](docs/architecture/decisions/0004-asynchronous-processing-with-message-broker.md)). The `LamprosInsights.Worker` project hosts consumers and runs as the `worker` container. An opt-in smoke test proves publish, RabbitMQ and worker consume end to end against the running stack: see [Broker smoke test](docs/development/docker.md#broker-smoke-test).

# Running with Docker Compose

One command starts SQL Server, the database setup job, RabbitMQ, the API, the worker and the web UI.

## Prerequisites

- Docker Desktop (Compose v2). Start it before running anything.
- Windows: use Git Bash to run `scripts/dev.sh`.
- An OpenAI API key.
- The first run pulls large images (SQL Server and the .NET SDK, roughly 2 GB) and takes several minutes.

## First run

1. Create the environment file:
   ```
   cp .env.example .env
   ```
2. Edit `.env` and set `MSSQL_SA_PASSWORD`, `READONLY_PASSWORD`, `APP_DB_PASSWORD`, `OPENAI_API_KEY`, `RABBITMQ_USER` and `RABBITMQ_PASSWORD`. `APP_DB_PASSWORD` is the password of the `lampros_app` login that persists query jobs (ADR 0006); existing `.env` files must gain this key.
   - If you already have a `.env` from an earlier version, add the two new `RABBITMQ_*` keys; `dev.sh up` refuses to start without them.
   - Use a user name other than `guest`. RabbitMQ passwords follow the same rules as the database passwords (no quotes, no `$`).
   - Passwords need at least 8 characters, using 3 of: upper case, lower case, digits, symbols.
   - Passwords must not contain `'` or `"` (limitation of `create-readonly-principal.sql`) or `$` (Compose interpolation).
   - `.env` is gitignored. Never commit it.
3. Start the stack:

   | Platform | Script | Raw Compose |
   | --- | --- | --- |
   | Mac / Linux | `./scripts/dev.sh up` | `docker compose up --build -d` |
   | Windows (Git Bash) | `bash scripts/dev.sh up` | `docker compose up --build -d` |

   If `.env` is missing, the script creates it from `.env.example` and exits so you can fill it in. It refuses to start while required keys are empty or still contain `CHANGE_ME`.

## What starts

| Service | Purpose | Address |
| --- | --- | --- |
| `web` | React UI served by nginx; proxies `/api/` to the API (same origin) | http://localhost:8080 |
| `api` | .NET API (HTTP only) | http://localhost:5080 (Swagger: http://localhost:5080/swagger) |
| `db` | SQL Server 2022 Developer, data in the `mssql-data` volume | `localhost,14333` |
| `rabbitmq` | RabbitMQ 4.1 with the management UI, data in the `rabbitmq-data` volume. Ports bound to 127.0.0.1 only: AMQP `5672`, management UI http://127.0.0.1:15672 (log in with `RABBITMQ_USER` / `RABBITMQ_PASSWORD`) | `127.0.0.1:5672`, `127.0.0.1:15672` |
| `worker` | .NET worker hosting the message consumers (currently the diagnostics consumer on queue `lampros-diagnostics`). Receives only the broker credentials | none |
| `db-init` | One-shot job: creates the database, applies EF migrations, creates the read-only and app logins, seeds sample data (only when empty), then exits | none |

`worker` starts after `rabbitmq` reports healthy. The API does not wait for the broker: its bus connects (and reconnects) in the background, and `/health/ready` stays database-only, so a broker outage does not make the API `unhealthy`. The API starts only after `db-init` finishes successfully, and `web` starts only after the API reports `healthy`. Re-running `up` is safe: migrations and the principal script are idempotent and seed data is loaded only into an empty database.

## Health checks

The API exposes two anonymous endpoints (not under `/api/`, so the `web` proxy does not forward them):

| Endpoint | Meaning | Checks |
| --- | --- | --- |
| `/health/live` | The process is up | none |
| `/health/ready` | The API can reach the database (`SELECT 1` as the read-only login, 5 second timeout) | database |

Both return only the status text (`Healthy` or `Unhealthy`; HTTP 200 or 503), never details. Compose uses `/health/ready` as the `api` health check (via `curl` inside the container), so `docker compose ps` shows `healthy` once the database is reachable. OpenAI is deliberately not probed. If the database goes down the API turns `unhealthy` after a few failed probes and recovers on its own when the database returns.

The API also validates required settings (`OpenAI:ApiKey`, `OpenAI:Model`, `ConnectionStrings:AnalyticsReadOnly`, `ConnectionStrings:JobStore`, `RabbitMq:Host`, `RabbitMq:Username`, `RabbitMq:Password`) at startup and exits with a message naming the missing setting.

## Commands

```
bash scripts/dev.sh up              # build and start (default)
bash scripts/dev.sh down            # stop, keep the database volume
bash scripts/dev.sh reset [--force] # stop and DELETE the database and rabbitmq-data volumes
bash scripts/dev.sh logs [service]  # db, db-init, rabbitmq, api, worker or web
bash scripts/dev.sh status
```

Raw equivalents: `docker compose up --build -d`, `docker compose down`, `docker compose down -v`, `docker compose logs -f [service]`, `docker compose ps -a`.

## Hybrid: database in Docker, API and UI on your machine

The recommended day-to-day mode for development and debugging (breakpoints in Visual Studio). The containerized API is a Release build and must be rebuilt for every code change; locally you just save and run.

1. Start only the database and the broker:
   ```
   docker compose up -d db db-init rabbitmq
   ```
   This works in PowerShell and Git Bash. Compose starts only the named services plus their dependencies, so `api` and `web` stay stopped. `db-init` still creates the database, applies migrations, creates the read-only and app logins and seeds sample data (idempotent). `.env` must still contain `MSSQL_SA_PASSWORD`, `READONLY_PASSWORD`, `APP_DB_PASSWORD`, `RABBITMQ_USER` and `RABBITMQ_PASSWORD` (Compose requires them for interpolation); `OPENAI_API_KEY` is not needed for this command. Check with `bash scripts/dev.sh status` or `docker compose ps -a`: `db` should be healthy and `db-init` should be `Exited (0)`.
2. Configure `LamprosInsights.Api/appsettings.Development.json` (copy it from `appsettings.Development.json.example`; it is gitignored and must never be committed):
   ```json
   "ConnectionStrings": {
     "DefaultConnection": "Server=localhost,14333;Database=LamprosInsightsDb;User ID=sa;Password=<MSSQL_SA_PASSWORD from .env>;TrustServerCertificate=True;Encrypt=True;",
     "AnalyticsReadOnly": "Server=localhost,14333;Database=LamprosInsightsDb;User ID=lampros_query_reader;Password=<READONLY_PASSWORD from .env>;TrustServerCertificate=True;Encrypt=True;Application Name=LamprosInsights.Query;",
     "JobStore": "Server=localhost,14333;Database=LamprosInsightsDb;User ID=lampros_app;Password=<APP_DB_PASSWORD from .env>;TrustServerCertificate=True;Encrypt=True;Application Name=LamprosInsights.App;"
   },
   "OpenAI": { "ApiKey": "<your OpenAI API key>", "Model": "gpt-4.1-mini" },
   "RabbitMq": { "Host": "localhost", "Username": "<RABBITMQ_USER from .env>", "Password": "<RABBITMQ_PASSWORD from .env>" }
   ```
   - The worker is not started in hybrid mode, so nothing consumes messages unless you also run `docker compose up -d worker` or `dotnet run --project LamprosInsights.Worker` (with the same `RabbitMq__*` environment variables).
   - `DefaultConnection` (owner-level `sa`) is used only by `dotnet ef` (through `AnalyticsDbContextDesignTimeFactory`, which reads it from this file or the `ConnectionStrings__DefaultConnection` environment variable; user secrets are not read), never by the running API. The API persists jobs as `lampros_app` through `JobStore`.
   - If you set `DB_NAME` in `.env`, use that database name instead of `LamprosInsightsDb`.
3. Run the API with the `https` launch profile: press F5 in Visual Studio, or run `dotnet run --project LamprosInsights.Api --launch-profile https`. It listens on https://localhost:7030 (and http://localhost:5284); Swagger is at https://localhost:7030/swagger.
4. Run the UI from `web/` with `npm run dev`. The Vite dev server (default port 5173, http://localhost:5173) proxies `/api` to https://localhost:7030, or to `API_PROXY_TARGET` if set (see `web/.env.example`).
5. Stop the database and broker with `bash scripts/dev.sh down` (or `docker compose down`). The database volume is kept.

Notes:

- Migrations: `db-init` applies the migrations that existed when its image was built, so after you add a migration, `docker compose up -d db db-init` alone reuses the old image and does not apply it. Either run `docker compose up -d --build db db-init` (rebuilds the image from current source and applies it), or run `dotnet ef database update --project LamprosInsights.Infrastructure --startup-project LamprosInsights.Api` against the local database (uses `DefaultConnection`).
- Upgrading an existing database volume to LAM-133: add `APP_DB_PASSWORD` to `.env`, then run `docker compose up -d --build db db-init` so the rebuilt `db-init` applies the `AddQueryJobs` migration and creates `lampros_app`. Hybrid users who run SQL Server some other way must run `create-app-principal.sql` themselves (see `docs/database/app-principal.md`), add the `JobStore` connection string to `appsettings.Development.json`, and run `dotnet ef database update --project LamprosInsights.Infrastructure --startup-project LamprosInsights.Api`.
- Debugging: the "Container (Dockerfile)" profile in `launchSettings.json` is Visual Studio's own container debugging profile. It is not wired to the Compose stack: it would not receive the read-only connection string or OpenAI key, and it cannot reach the `db` service by name. Use the `https` profile in hybrid mode instead.
- Know which API you are hitting. Hybrid: API https://localhost:7030, UI http://localhost:5173. Full container stack: API http://localhost:5080, UI http://localhost:8080. Do not run the `api` container and the local API interchangeably without checking.

## Broker smoke test

An opt-in test sends a `BrokerPing` to the `lampros-diagnostics` queue and expects the worker container to answer with a `BrokerPong`, proving publisher, RabbitMQ and consumer end to end. It is skipped unless `LAMPROS_BROKER_SMOKE=1`. With the stack running (`worker` up), set the broker credentials in the environment (do not echo them) and run:

```
LAMPROS_BROKER_SMOKE=1 RabbitMq__Host=localhost RabbitMq__Username=<RABBITMQ_USER> RabbitMq__Password=<RABBITMQ_PASSWORD> \
  dotnet test tests/LamprosInsights.Worker.Tests --filter BrokerSmokeTests
```

`RabbitMq__Host` defaults to `localhost`. The test never prints credentials. Without the variable it shows as skipped, and the regular `dotnet test LamprosInsights.sln` never needs a broker (the in-memory test harness is used).

## Connecting with SSMS

Server `localhost,14333`, SQL Server authentication, login `sa`, the password from `.env`, database `LamprosInsightsDb`. Tick "Trust server certificate".

## Troubleshooting

- `$'\r': command not found` when running the script: the file has CRLF line endings. `.gitattributes` forces LF for `*.sh`; re-checkout the file or run `sed -i 's/\r$//' scripts/dev.sh`.
- `db-init` failed: run `bash scripts/dev.sh logs db-init`. Typical causes are a password that breaks SQL Server complexity rules, or a stale volume created with a different `sa` password (run `reset`).
- The `lampros_app` password behaves like the read-only one: it is set only when `db-init` first creates the login. Changing `APP_DB_PASSWORD` later has no effect on an existing volume and causes login failures (error 18456, API 500). Run `bash scripts/dev.sh reset` (wipes local data; seed is recreated) or `ALTER LOGIN [lampros_app] WITH PASSWORD = '...'` as `sa` (may land in shell history).
- API fails to connect to the database (login failed for `lampros_query_reader`, error 18456) after changing `READONLY_PASSWORD` in `.env`: the read-only login's password is set only when `db-init` first creates the login, and it is not updated on later starts. Either restore the previous value, or run `bash scripts/dev.sh reset` (deletes the container database, which is then re-created and re-seeded) and `bash scripts/dev.sh up`. The same applies to `MSSQL_SA_PASSWORD`, which only takes effect on an empty volume.
- Port already in use (8080, 5080, 14333, 5672 or 15672): stop the other process, or change the host side of the port mapping in `docker-compose.yml`.
- Slow first start: the large image pull and the .NET build happen once; later runs use the Docker cache.

## Security notes

- The `sa` password is used only by the `db` container and the `db-init` job. This stack is for local development only.
- The `api` container receives only `ConnectionStrings__AnalyticsReadOnly` (the `lampros_query_reader` login), `ConnectionStrings__JobStore` (the `lampros_app` login: no access to business tables, no DELETE), `OpenAI__ApiKey` and the RabbitMQ credentials. The `worker` container receives only the RabbitMQ credentials. It never receives `sa` credentials or `DefaultConnection`.
- Local secrets (`.env`, `appsettings.Development.json`) are excluded from images by `.dockerignore`.
- TLS and production hardening are out of scope here and tracked in LAM-100 and LAM-96. Startup retries are not implemented; Compose ordering and the health check cover local development.
- The non-Docker workflow (`dotnet run`, `npm run dev`, migrations with `dotnet ef`) still works; see `CLAUDE.md`. The recommended variant is [Hybrid: database in Docker, API and UI on your machine](#hybrid-database-in-docker-api-and-ui-on-your-machine). For a manual database, run `seed.sql` after `dotnet ef database update`.

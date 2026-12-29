# 0004. Asynchronous processing with a message broker

## Status

Accepted

## Context

- Today the pipeline is synchronous: `POST /api/analytics/generate-sql` runs schema discovery, prompt building, the OpenAI call, SQL validation and SQL execution inside the HTTP request. A slow model call or a slow query holds the request open, and the caller has no way to come back to a result later.
- Epic LAM-124 moves long-running work off the request path: the API accepts a request and publishes a message, a separate worker process does the work, and the client observes job status.
- The epic also has an explicit learning/portfolio objective: to build and demonstrate a realistic asynchronous, message-driven architecture (publishing, consuming, outbox, retries, dead-lettering, idempotency).

## Decision

- Use **RabbitMQ** as the message broker, run as a container in the local Compose stack.
- Use **MassTransit 8.x** (open source, Apache-2.0) as the messaging library, with the exact version pinned (currently 8.5.13, `MassTransit.RabbitMQ`). Do not upgrade to 9.x without revisiting this ADR.
- Add a dedicated worker process, `LamprosInsights.Worker`, hosting the consumers. It is a separate container.
- MassTransit and RabbitMQ types are confined to `LamprosInsights.Infrastructure` and the host projects (`Api/Program.cs`, `Worker`). Application and Domain never reference them. Application will define its own publishing abstraction (LAM-128/129), implemented in Infrastructure.
- Message contracts and their versioning rules are covered by [ADR 0005](0005-message-contract-versioning.md).
- Both hosts register messaging through one extension, `AddLamprosMessaging`, and validate the RabbitMQ settings at startup.
- API readiness (`/health/ready`) stays database-only. The bus health check is tagged `broker`, not `ready`, so a broker outage does not take the API out of rotation.

## Alternatives considered

- **Stay synchronous with timeouts.** No new infrastructure. Still ties up a request per long-running question, offers no retry or back-pressure, and does not meet the epic.
- **SQL Server job table plus a .NET `BackgroundService` that polls.** On pure functional requirements this is the simplest option that meets the current needs: no broker, no extra container, and no dual-write problem because the job row and the business state commit in the same database transaction. Its costs (polling latency, hand-written retry/locking, no fan-out) are modest at the current scale. The broker is chosen mainly for the epic's learning/portfolio objective, not because the current workload requires it.
- **MassTransit 9 or later.** Commercial license. Not appropriate for a portfolio project without a funded license.
- **Wolverine.** MIT licensed, with a RabbitMQ transport and an EF Core/SQL Server outbox. A credible replacement and the likely fallback. Less widely used and documented than MassTransit; it favors a different, convention-heavy programming model.
- **Raw `RabbitMQ.Client`.** No framework dependency, but the outbox, retries, error queues, request/response and test harness would all be hand-built.

## Licensing and support risk

- Per the maintainers' 2025 announcement, MassTransit moved to a commercial model for v9 and later, while v8 remains open source with a support window announced as ending around the end of 2026. These terms should be verified against the current MassTransit announcements before relying on them.
- Mitigations: the exact version is pinned; MassTransit is confined to Infrastructure and the hosts, so replacing it is a bounded piece of work; the Application-level publishing abstraction hides the library from business code.

## Consequences

- One more container (RabbitMQ) and one more process (the worker) to run, secure and monitor. RabbitMQ credentials are required settings for both hosts; the broker ports are bound to localhost in Compose.
- Delivery is at-least-once, so consumers must be idempotent (LAM-131).
- Publishing a message and saving state are two separate writes (dual write); a transactional outbox is required (LAM-130).
- Retries and dead-lettering must be designed explicitly (LAM-132).
- Job status becomes eventually consistent (LAM-133/134).
- The API does not depend on the broker for readiness. When the broker is down the API stays up and MassTransit reconnects in the background; publishing during an outage must be handled by the outbox.
- Tests use the MassTransit in-memory test harness; one opt-in smoke test (`LAMPROS_BROKER_SMOKE=1`) exercises the real broker and worker.

## Revisit when

- MassTransit 8 receives no security fixes and a vulnerability affects us.
- The project becomes a production system: reconsider a commercial license, a move to Wolverine, or the SQL job table.
- The asynchronous path is removed or no longer needs a broker.

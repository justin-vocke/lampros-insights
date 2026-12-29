# Message contracts

Asynchronous messages are defined in the dependency-free project `LamprosInsights.Contracts` (namespace `LamprosInsights.Contracts.QueryExecution`). Versioning rules and rationale: [ADR 0005](../architecture/decisions/0005-message-contract-versioning.md).

## Catalogue

| Message | Fields | Producer | Consumer | Queue / exchange | Status |
| --- | --- | --- | --- | --- | --- |
| `QueryExecutionRequested` | `JobId` (Guid): stable job and idempotency id, also the envelope CorrelationId. `Question` (string): the user's question. `RequestedAtUtc` (DateTimeOffset): when it was requested. | API, via `IQueryExecutionPublisher` | Worker, `QueryExecutionRequestedConsumer` (placeholder: logs only) | Published to the message-type exchange; consumed from queue `query-execution` | Published by the publisher abstraction; no API endpoint calls it until LAM-129 |
| `QueryExecutionSucceeded` | `JobId` (Guid), `CompletedAtUtc` (DateTimeOffset), `RowCount` (int): rows returned, `DurationMs` (long): execution time. No result rows. | Worker | Not yet consumed | Published to the message-type exchange | Defined, published from LAM-129 |
| `QueryExecutionFailed` | `JobId` (Guid), `FailedAtUtc` (DateTimeOffset), `ErrorCode` (string): stable code, never exception text. | Worker | Not yet consumed | Published to the message-type exchange | Defined, published from LAM-129 |

## Versioning rules (summary)

- The namespace and type name are the wire identity (MassTransit URN, for example `urn:message:LamprosInsights.Contracts.QueryExecution:QueryExecutionRequested`). Never rename or move a contract type.
- Adding an optional field is allowed; consumers ignore unknown fields.
- Removing, renaming, retyping or changing the meaning of a field is breaking: add a `...V2` type, publish both during the migration, then delete the old one.
- No enums on the wire; use stable string codes.
- `JobId` is the idempotency key. `MessageId` is per publish and is for tracing only.
- Golden JSON and wire-identity tests live in `tests/LamprosInsights.Worker.Tests/Contracts`.

## Data handling

- `Question` is user input. It is carried in the message (a claim-check alternative is revisited in LAM-133) and must never be logged.
- Contracts must not contain credentials, connection strings, generated SQL or exception text.

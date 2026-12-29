# 0005. Message contract versioning

## Status

Accepted

## Context

- Epic LAM-124 introduces asynchronous query execution (ADR 0004). The API publishes messages and the worker consumes them. The two hosts are deployed separately, so during a rollout a producer and a consumer can run different builds at the same time.
- Messages are serialized to JSON and routed by MassTransit using the message type's namespace and name. Anything that changes either the shape or the identity of a message can silently break a running consumer or strand messages already sitting in a queue.
- Application and Domain must not reference MassTransit (ADR 0004), so the message types need a home that both hosts can reference without pulling the broker library into inner layers.

## Decision

- Message contracts live in a dedicated, dependency-free project, `LamprosInsights.Contracts` (no package references, no project references). Infrastructure references it; the API and Worker get it transitively. Application and Domain do not reference it; Application publishes through its own primitive-only abstraction (`IQueryExecutionPublisher`).
- Contracts are immutable, sealed records holding only primitives and `Guid`/`DateTimeOffset` values. No enums on the wire (use a stable string code), no credentials, connection strings or SQL, and no exception text.
- **Wire identity is namespace plus type name.** MassTransit derives the message URN from them, for example `urn:message:LamprosInsights.Contracts.QueryExecution:QueryExecutionRequested`. Renaming or moving a contract type is therefore a breaking change.
- **Additive, optional fields are allowed** without a new type. Consumers ignore unknown properties, and new fields must be nullable or have a safe default when absent.
- **Breaking changes** (removing, renaming or retyping a field, or changing its meaning) require a new type, for example `QueryExecutionRequestedV2`. During migration the producer publishes both types; the old type is deleted once no consumers or queued messages of it remain.
- There is no version field inside the message. The type name and the `messageType` envelope header carry the version.
- **Identifiers:** `JobId` is the stable business identifier and the idempotency key; it is also set as the envelope `CorrelationId`. `MessageId` is assigned per publish by MassTransit and may differ across redeliveries or republishes, so it is only for tracing, never for deduplication.
- **Publish, not Send.** Requests are published to the message type's exchange and routed to the consumer queue by topology, so the producer does not need to know queue names, and further consumers can be added without changing it. The worker's endpoint is named `query-execution`.
- For now the request message carries the question text. This is acceptable at the current size and keeps the worker independent of any shared store; a claim-check approach (message carries only the job id) is revisited in LAM-133.
- Golden JSON tests and wire-identity tests in `tests/LamprosInsights.Worker.Tests/Contracts` fail when a contract changes shape or moves.

## Alternatives considered

- **`[MessageUrn]` attribute to pin the identity.** Decouples the URN from the CLR name, but needs a MassTransit reference in the contracts project, which defeats a dependency-free contract assembly. Rejected; golden and identity tests guard the name instead.
- **Contracts in Infrastructure.** The worker and API already reference it, but contracts would sit next to broker code, and any future non-.NET or separate consumer would have to take all of Infrastructure. Rejected.
- **Contracts in Application.** Would make Application the owner of wire formats, tempt it into referencing MassTransit consumers and conflates internal DTOs with a public wire contract. Rejected.
- **A version number field in each message.** Duplicates what the type name already expresses and requires every consumer to branch on it. Rejected.

## Consequences

- One more small project in the solution. Changing a contract is a deliberate act with visible test failures.
- Producers may need to publish two message types for a while during a breaking change.
- The question text travels through the broker and is stored in queues; it is user input and must never be logged.
- Failure and success messages are defined now but published from LAM-129.

## Revisit when

- Messages must be consumed by non-.NET services or published as a package (consider a schema registry or explicit URN pinning).
- Message size or sensitivity makes carrying the question inappropriate (claim check, LAM-133).
- MassTransit is replaced (ADR 0004), since the URN-based identity is MassTransit specific.

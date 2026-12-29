namespace LamprosInsights.Contracts.QueryExecution;

/// <summary>
/// Asks the worker to answer a natural-language question. Published by the API.
/// </summary>
/// <remarks>
/// Wire identity: the namespace and type name form the MassTransit message URN
/// (<c>urn:message:LamprosInsights.Contracts.QueryExecution:QueryExecutionRequested</c>).
/// Do not rename or move this type; see ADR 0005 for versioning rules.
/// <see cref="JobId"/> is the stable business and idempotency identifier and is also used as the
/// envelope CorrelationId. Never put credentials, connection strings or SQL in a contract.
/// </remarks>
/// <param name="JobId">Stable identifier of the query job.</param>
/// <param name="Question">The user's question. User input: never log it.</param>
/// <param name="RequestedAtUtc">When the request was made (UTC).</param>
public sealed record QueryExecutionRequested(Guid JobId, string Question, DateTimeOffset RequestedAtUtc);

namespace LamprosInsights.Contracts.QueryExecution;

/// <summary>
/// Reports that a query job finished successfully. Published by the worker (from LAM-129).
/// Carries no result rows.
/// </summary>
/// <remarks>
/// Wire identity: the namespace and type name form the MassTransit message URN
/// (<c>urn:message:LamprosInsights.Contracts.QueryExecution:QueryExecutionSucceeded</c>).
/// Do not rename or move this type; see ADR 0005 for versioning rules.
/// <see cref="JobId"/> is the stable business and idempotency identifier and is also used as the
/// envelope CorrelationId. Never put credentials, connection strings or SQL in a contract.
/// </remarks>
/// <param name="JobId">Identifier of the query job.</param>
/// <param name="CompletedAtUtc">When the job completed (UTC).</param>
/// <param name="RowCount">Number of rows the query returned.</param>
/// <param name="DurationMs">Query execution duration in milliseconds.</param>
public sealed record QueryExecutionSucceeded(Guid JobId, DateTimeOffset CompletedAtUtc, int RowCount, long DurationMs);

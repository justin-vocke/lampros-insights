namespace LamprosInsights.Contracts.QueryExecution;

/// <summary>
/// Reports that a query job failed. Published by the worker (from LAM-129).
/// </summary>
/// <remarks>
/// Wire identity: the namespace and type name form the MassTransit message URN
/// (<c>urn:message:LamprosInsights.Contracts.QueryExecution:QueryExecutionFailed</c>).
/// Do not rename or move this type; see ADR 0005 for versioning rules.
/// <see cref="JobId"/> is the stable business and idempotency identifier and is also used as the
/// envelope CorrelationId. Never put credentials, connection strings or SQL in a contract.
/// </remarks>
/// <param name="JobId">Identifier of the query job.</param>
/// <param name="FailedAtUtc">When the job failed (UTC).</param>
/// <param name="ErrorCode">Stable machine-readable code. Never exception text. Not an enum, so new codes are not breaking.</param>
public sealed record QueryExecutionFailed(Guid JobId, DateTimeOffset FailedAtUtc, string ErrorCode);

namespace LamprosInsights.Application.Features.QueryJobs.Dtos;

/// <summary>Public view of a job. Deliberately has no question property.</summary>
public sealed class QueryJobStatusResponse
{
    public Guid JobId { get; init; }
    public string Status { get; init; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
    public DateTimeOffset? StartedAtUtc { get; init; }
    public DateTimeOffset? CompletedAtUtc { get; init; }
    public string? GeneratedSql { get; init; }
    public int? RowCount { get; init; }
    public long? DurationMs { get; init; }
    public QueryJobErrorResponse? Error { get; init; }
}

public sealed class QueryJobErrorResponse
{
    public string Code { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}

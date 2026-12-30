namespace LamprosInsights.Domain.QueryJobs;

public sealed class InvalidQueryJobTransitionException(
    Guid jobId,
    QueryJobStatus from,
    QueryJobStatus to)
    : InvalidOperationException($"Query job {jobId} cannot move from {from} to {to}.")
{
    public Guid JobId { get; } = jobId;
    public QueryJobStatus From { get; } = from;
    public QueryJobStatus To { get; } = to;
}

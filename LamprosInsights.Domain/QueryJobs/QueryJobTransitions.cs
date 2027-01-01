namespace LamprosInsights.Domain.QueryJobs;

/// <summary>Single source of truth for the query job state machine.</summary>
public static class QueryJobTransitions
{
    private static readonly QueryJobStatus[] None = [];
    private static readonly QueryJobStatus[] FromPending = [QueryJobStatus.Pending];
    private static readonly QueryJobStatus[] FromProcessing = [QueryJobStatus.Processing];
    private static readonly QueryJobStatus[] FromPendingOrProcessing =
        [QueryJobStatus.Pending, QueryJobStatus.Processing];

    /// <summary>States from which a job may move to <paramref name="target"/>.</summary>
    public static IReadOnlyList<QueryJobStatus> AllowedFrom(QueryJobStatus target) => target switch
    {
        QueryJobStatus.Processing => FromPending,
        QueryJobStatus.Succeeded => FromProcessing,
        QueryJobStatus.Failed => FromPendingOrProcessing,
        _ => None // Pending is only reachable through creation.
    };

    public static bool CanTransition(QueryJobStatus from, QueryJobStatus to) =>
        AllowedFrom(to).Contains(from);

    public static bool IsTerminal(QueryJobStatus status) =>
        status is QueryJobStatus.Succeeded or QueryJobStatus.Failed;
}

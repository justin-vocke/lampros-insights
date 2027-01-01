using LamprosInsights.Domain.QueryJobs;

namespace LamprosInsights.Application.Features.QueryJobs.Abstractions;

public interface IQueryJobStore
{
    Task CreateAsync(QueryJob job, CancellationToken cancellationToken = default);

    Task<QueryJob?> GetAsync(Guid jobId, CancellationToken cancellationToken = default);

    /// <summary>Atomically moves a job to Processing if it is currently allowed to.</summary>
    Task<QueryJobTransitionResult> TryMarkProcessingAsync(
        Guid jobId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    Task<QueryJobTransitionResult> TryMarkSucceededAsync(
        Guid jobId,
        DateTimeOffset now,
        string generatedSql,
        int rowCount,
        long durationMs,
        CancellationToken cancellationToken = default);

    Task<QueryJobTransitionResult> TryMarkFailedAsync(
        Guid jobId,
        DateTimeOffset now,
        string errorCode,
        string? generatedSql,
        CancellationToken cancellationToken = default);
}

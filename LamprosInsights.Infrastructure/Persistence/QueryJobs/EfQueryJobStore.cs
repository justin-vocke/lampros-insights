using LamprosInsights.Application.Features.QueryJobs;
using LamprosInsights.Application.Features.QueryJobs.Abstractions;
using LamprosInsights.Domain.QueryJobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LamprosInsights.Infrastructure.Persistence.QueryJobs;

/// <summary>
/// EF Core job store. Status transitions are single conditional UPDATE statements
/// (WHERE Id = @id AND Status IN (allowed sources)), so concurrent or redelivered
/// transitions cannot overwrite each other. Questions and SQL are never logged.
/// </summary>
public sealed class EfQueryJobStore(
    AnalyticsDbContext db,
    ILogger<EfQueryJobStore> logger) : IQueryJobStore
{
    public async Task CreateAsync(QueryJob job, CancellationToken cancellationToken = default)
    {
        db.QueryJobs.Add(job);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<QueryJob?> GetAsync(Guid jobId, CancellationToken cancellationToken = default) =>
        db.QueryJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);

    public async Task<QueryJobTransitionResult> TryMarkProcessingAsync(
        Guid jobId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var allowedFrom = AllowedFrom(QueryJobStatus.Processing);

        var affected = await db.QueryJobs
            .Where(j => j.Id == jobId && allowedFrom.Contains(j.Status))
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(j => j.Status, QueryJobStatus.Processing)
                    .SetProperty(j => j.StartedAtUtc, now)
                    .SetProperty(j => j.UpdatedAtUtc, now),
                cancellationToken);

        return await ResolveAsync(jobId, QueryJobStatus.Processing, affected, cancellationToken);
    }

    public async Task<QueryJobTransitionResult> TryMarkSucceededAsync(
        Guid jobId,
        DateTimeOffset now,
        string generatedSql,
        int rowCount,
        long durationMs,
        CancellationToken cancellationToken = default)
    {
        var allowedFrom = AllowedFrom(QueryJobStatus.Succeeded);

        var affected = await db.QueryJobs
            .Where(j => j.Id == jobId && allowedFrom.Contains(j.Status))
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(j => j.Status, QueryJobStatus.Succeeded)
                    .SetProperty(j => j.GeneratedSql, generatedSql)
                    .SetProperty(j => j.RowCount, rowCount)
                    .SetProperty(j => j.DurationMs, durationMs)
                    .SetProperty(j => j.CompletedAtUtc, now)
                    .SetProperty(j => j.UpdatedAtUtc, now),
                cancellationToken);

        return await ResolveAsync(jobId, QueryJobStatus.Succeeded, affected, cancellationToken);
    }

    public async Task<QueryJobTransitionResult> TryMarkFailedAsync(
        Guid jobId,
        DateTimeOffset now,
        string errorCode,
        string? generatedSql,
        CancellationToken cancellationToken = default)
    {
        var allowedFrom = AllowedFrom(QueryJobStatus.Failed);

        var affected = await db.QueryJobs
            .Where(j => j.Id == jobId && allowedFrom.Contains(j.Status))
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(j => j.Status, QueryJobStatus.Failed)
                    .SetProperty(j => j.ErrorCode, errorCode)
                    .SetProperty(j => j.GeneratedSql, generatedSql)
                    .SetProperty(j => j.CompletedAtUtc, now)
                    .SetProperty(j => j.UpdatedAtUtc, now),
                cancellationToken);

        return await ResolveAsync(jobId, QueryJobStatus.Failed, affected, cancellationToken);
    }

    private static List<QueryJobStatus> AllowedFrom(QueryJobStatus target) =>
        [.. QueryJobTransitions.AllowedFrom(target)];

    private async Task<QueryJobTransitionResult> ResolveAsync(
        Guid jobId,
        QueryJobStatus target,
        int affected,
        CancellationToken cancellationToken)
    {
        QueryJobTransitionResult result;
        if (affected > 0)
        {
            result = QueryJobTransitionResult.Applied;
        }
        else
        {
            var exists = await db.QueryJobs
                .AsNoTracking()
                .AnyAsync(j => j.Id == jobId, cancellationToken);
            result = exists ? QueryJobTransitionResult.Rejected : QueryJobTransitionResult.NotFound;
        }

        logger.LogInformation(
            "Query job transition. JobId: {JobId}, TargetStatus: {TargetStatus}, Result: {Result}",
            jobId, target, result);

        return result;
    }
}

using LamprosInsights.Application.Features.QueryJobs.Abstractions;
using LamprosInsights.Application.Features.QueryJobs.Dtos;
using LamprosInsights.Domain.QueryJobs;

namespace LamprosInsights.Application.Features.QueryJobs.Services;

public sealed class QueryJobService(IQueryJobStore store) : IQueryJobService
{
    public async Task<QueryJobStatusResponse?> GetStatusAsync(
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        var job = await store.GetAsync(jobId, cancellationToken);
        if (job is null)
        {
            return null;
        }

        var error = job.Status == QueryJobStatus.Failed
            ? new QueryJobErrorResponse
            {
                Code = job.ErrorCode ?? QueryJobErrorCodes.InternalError,
                Message = QueryJobErrorCodes.GetSafeMessage(job.ErrorCode)
            }
            : null;

        return new QueryJobStatusResponse
        {
            JobId = job.Id,
            Status = job.Status.ToString(),
            CreatedAtUtc = job.CreatedAtUtc,
            UpdatedAtUtc = job.UpdatedAtUtc,
            StartedAtUtc = job.StartedAtUtc,
            CompletedAtUtc = job.CompletedAtUtc,
            GeneratedSql = job.GeneratedSql,
            RowCount = job.RowCount,
            DurationMs = job.DurationMs,
            Error = error
        };
    }
}

using LamprosInsights.Application.Features.QueryJobs.Dtos;

namespace LamprosInsights.Application.Features.QueryJobs.Abstractions;

public interface IQueryJobService
{
    /// <summary>Returns the job's status, or null if it does not exist.</summary>
    Task<QueryJobStatusResponse?> GetStatusAsync(
        Guid jobId,
        CancellationToken cancellationToken = default);
}

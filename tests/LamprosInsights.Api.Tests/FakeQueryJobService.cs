using LamprosInsights.Application.Features.QueryJobs.Abstractions;
using LamprosInsights.Application.Features.QueryJobs.Dtos;

namespace LamprosInsights.Api.Tests;

public sealed class FakeQueryJobService : IQueryJobService
{
    public Dictionary<Guid, QueryJobStatusResponse> Jobs { get; } = [];

    public Task<QueryJobStatusResponse?> GetStatusAsync(
        Guid jobId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Jobs.GetValueOrDefault(jobId));
}

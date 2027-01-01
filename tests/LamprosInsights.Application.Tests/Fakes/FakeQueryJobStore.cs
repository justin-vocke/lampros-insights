using LamprosInsights.Application.Features.QueryJobs;
using LamprosInsights.Application.Features.QueryJobs.Abstractions;
using LamprosInsights.Domain.QueryJobs;

namespace LamprosInsights.Application.Tests.Fakes;

internal sealed class FakeQueryJobStore : IQueryJobStore
{
    public Dictionary<Guid, QueryJob> Jobs { get; } = [];
    public CancellationToken? ReceivedToken { get; private set; }

    public Task CreateAsync(QueryJob job, CancellationToken cancellationToken = default)
    {
        Jobs[job.Id] = job;
        return Task.CompletedTask;
    }

    public Task<QueryJob?> GetAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        ReceivedToken = cancellationToken;
        return Task.FromResult(Jobs.GetValueOrDefault(jobId));
    }

    public Task<QueryJobTransitionResult> TryMarkProcessingAsync(
        Guid jobId, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        Apply(jobId, j => j.MarkProcessing(now));

    public Task<QueryJobTransitionResult> TryMarkSucceededAsync(
        Guid jobId, DateTimeOffset now, string generatedSql, int rowCount, long durationMs,
        CancellationToken cancellationToken = default) =>
        Apply(jobId, j => j.MarkSucceeded(now, generatedSql, rowCount, durationMs));

    public Task<QueryJobTransitionResult> TryMarkFailedAsync(
        Guid jobId, DateTimeOffset now, string errorCode, string? generatedSql,
        CancellationToken cancellationToken = default) =>
        Apply(jobId, j => j.MarkFailed(now, errorCode, generatedSql));

    private Task<QueryJobTransitionResult> Apply(Guid jobId, Action<QueryJob> action)
    {
        if (!Jobs.TryGetValue(jobId, out var job))
        {
            return Task.FromResult(QueryJobTransitionResult.NotFound);
        }

        try
        {
            action(job);
            return Task.FromResult(QueryJobTransitionResult.Applied);
        }
        catch (InvalidQueryJobTransitionException)
        {
            return Task.FromResult(QueryJobTransitionResult.Rejected);
        }
    }
}

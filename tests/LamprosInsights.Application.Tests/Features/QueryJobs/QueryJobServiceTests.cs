using LamprosInsights.Application.Features.QueryJobs;
using LamprosInsights.Application.Features.QueryJobs.Services;
using LamprosInsights.Application.Tests.Fakes;
using LamprosInsights.Domain.QueryJobs;

namespace LamprosInsights.Application.Tests.Features.QueryJobs;

public class QueryJobServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly FakeQueryJobStore _store = new();
    private readonly QueryJobService _service;

    public QueryJobServiceTests() => _service = new QueryJobService(_store);

    private QueryJob Add()
    {
        var job = QueryJob.Create(Guid.NewGuid(), "secret question", Now);
        _store.Jobs[job.Id] = job;
        return job;
    }

    [Fact]
    public async Task UnknownJob_ReturnsNull() =>
        Assert.Null(await _service.GetStatusAsync(Guid.NewGuid()));

    [Fact]
    public async Task Pending_MapsWithoutErrorOrQuestion()
    {
        var job = Add();

        var result = await _service.GetStatusAsync(job.Id);

        Assert.NotNull(result);
        Assert.Equal(job.Id, result.JobId);
        Assert.Equal("Pending", result.Status);
        Assert.Null(result.Error);
        Assert.Null(result.GeneratedSql);
        Assert.Null(typeof(Application.Features.QueryJobs.Dtos.QueryJobStatusResponse).GetProperty("Question"));
    }

    [Fact]
    public async Task Succeeded_MapsMetadata()
    {
        var job = Add();
        job.MarkProcessing(Now.AddSeconds(1));
        job.MarkSucceeded(Now.AddSeconds(2), "SELECT 1", 3, 120);

        var result = await _service.GetStatusAsync(job.Id);

        Assert.Equal("Succeeded", result!.Status);
        Assert.Equal("SELECT 1", result.GeneratedSql);
        Assert.Equal(3, result.RowCount);
        Assert.Equal(120, result.DurationMs);
        Assert.Equal(Now.AddSeconds(1), result.StartedAtUtc);
        Assert.Equal(Now.AddSeconds(2), result.CompletedAtUtc);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task Failed_ReturnsCatalogueMessage()
    {
        var job = Add();
        job.MarkFailed(Now.AddSeconds(1), QueryJobErrorCodes.QueryTimeout);

        var result = await _service.GetStatusAsync(job.Id);

        Assert.Equal("Failed", result!.Status);
        Assert.Equal(QueryJobErrorCodes.QueryTimeout, result.Error!.Code);
        Assert.Equal(QueryJobErrorCodes.GetSafeMessage(QueryJobErrorCodes.QueryTimeout), result.Error.Message);
    }

    [Fact]
    public async Task Failed_WithUnknownCode_UsesGenericMessage()
    {
        var job = Add();
        job.MarkFailed(Now, "Server=prod;Password=x");

        var result = await _service.GetStatusAsync(job.Id);

        Assert.Equal(QueryJobErrorCodes.GetSafeMessage(null), result!.Error!.Message);
        Assert.DoesNotContain("Password", result.Error.Message);
    }

    [Fact]
    public async Task PropagatesCancellationToken()
    {
        var job = Add();
        using var cts = new CancellationTokenSource();

        await _service.GetStatusAsync(job.Id, cts.Token);

        Assert.Equal(cts.Token, _store.ReceivedToken);
    }

    [Theory]
    [InlineData(QueryJobErrorCodes.AiProviderUnavailable)]
    [InlineData(QueryJobErrorCodes.SqlValidationFailed)]
    [InlineData(QueryJobErrorCodes.QueryTimeout)]
    [InlineData(QueryJobErrorCodes.DataSourceError)]
    [InlineData(QueryJobErrorCodes.InternalError)]
    public void EveryCatalogueCode_HasNonEmptyMessage(string code) =>
        Assert.False(string.IsNullOrWhiteSpace(QueryJobErrorCodes.GetSafeMessage(code)));
}

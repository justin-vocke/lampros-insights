using System.Net;
using System.Text.Json;
using LamprosInsights.Application.Features.QueryJobs;
using LamprosInsights.Application.Features.QueryJobs.Dtos;

namespace LamprosInsights.Api.Tests;

public class QueryJobsEndpointTests : IClassFixture<ApiFactory>
{
    private const string ProblemJson = "application/problem+json";

    private readonly ApiFactory _factory;
    private readonly HttpClient _client;

    public QueryJobsEndpointTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.QueryJobs.Jobs.Clear();
        _client = factory.CreateClient(new() { AllowAutoRedirect = false });
    }

    private static QueryJobStatusResponse Job(Guid id, string status) => new()
    {
        JobId = id,
        Status = status,
        CreatedAtUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        UpdatedAtUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 5, TimeSpan.Zero)
    };

    [Fact]
    public async Task Get_KnownJob_Returns200WithExpectedShape()
    {
        var id = Guid.NewGuid();
        _factory.QueryJobs.Jobs[id] = new QueryJobStatusResponse
        {
            JobId = id,
            Status = "Succeeded",
            CreatedAtUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            UpdatedAtUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 5, TimeSpan.Zero),
            StartedAtUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 1, TimeSpan.Zero),
            CompletedAtUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 5, TimeSpan.Zero),
            GeneratedSql = "SELECT 1",
            RowCount = 3,
            DurationMs = 120
        };

        var response = await _client.GetAsync($"/api/query-jobs/{id}");
        var raw = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;
        Assert.Equal(id, root.GetProperty("jobId").GetGuid());
        Assert.Equal("Succeeded", root.GetProperty("status").GetString());
        Assert.Equal("SELECT 1", root.GetProperty("generatedSql").GetString());
        Assert.Equal(3, root.GetProperty("rowCount").GetInt32());
        Assert.Equal(120, root.GetProperty("durationMs").GetInt64());
        Assert.True(root.TryGetProperty("createdAtUtc", out _));
        Assert.True(root.TryGetProperty("updatedAtUtc", out _));
        Assert.True(root.TryGetProperty("startedAtUtc", out _));
        Assert.True(root.TryGetProperty("completedAtUtc", out _));
    }

    [Fact]
    public async Task Get_Response_NeverContainsQuestion()
    {
        var id = Guid.NewGuid();
        _factory.QueryJobs.Jobs[id] = Job(id, "Pending");

        var raw = await (await _client.GetAsync($"/api/query-jobs/{id}")).Content.ReadAsStringAsync();

        using var doc = JsonDocument.Parse(raw);
        Assert.False(doc.RootElement.TryGetProperty("question", out _));
        Assert.DoesNotContain("question", raw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Get_FailedJob_ShowsCatalogueMessageOnly()
    {
        var id = Guid.NewGuid();
        _factory.QueryJobs.Jobs[id] = new QueryJobStatusResponse
        {
            JobId = id,
            Status = "Failed",
            Error = new QueryJobErrorResponse
            {
                Code = QueryJobErrorCodes.QueryTimeout,
                Message = QueryJobErrorCodes.GetSafeMessage(QueryJobErrorCodes.QueryTimeout)
            }
        };

        var raw = await (await _client.GetAsync($"/api/query-jobs/{id}")).Content.ReadAsStringAsync();

        using var doc = JsonDocument.Parse(raw);
        var error = doc.RootElement.GetProperty("error");
        Assert.Equal("query_timeout", error.GetProperty("code").GetString());
        Assert.Equal(
            QueryJobErrorCodes.GetSafeMessage(QueryJobErrorCodes.QueryTimeout),
            error.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Get_UnknownJob_Returns404ProblemJson_WithTraceId()
    {
        var response = await _client.GetAsync($"/api/query-jobs/{Guid.NewGuid()}");
        var raw = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ProblemJson, response.Content.Headers.ContentType?.MediaType);
        using var doc = JsonDocument.Parse(raw);
        Assert.Equal(404, doc.RootElement.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task Get_NonGuidId_Returns404()
    {
        var response = await _client.GetAsync("/api/query-jobs/not-a-guid");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

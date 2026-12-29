using System.Text.Json;
using System.Text.Json.Nodes;
using LamprosInsights.Contracts.QueryExecution;
using MassTransit;
using MassTransit.Serialization;

namespace LamprosInsights.Worker.Tests.Contracts;

/// <summary>
/// Golden JSON for the message bodies. A failing test here means the wire format changed: follow
/// ADR 0005 (additive optional field, or a new V2 type) instead of just updating the fixture.
/// </summary>
public class ContractSerializationTests
{
    private static readonly Guid JobId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly DateTimeOffset At = new(2026, 3, 4, 5, 6, 7, TimeSpan.FromHours(2));

    // MassTransit's own System.Text.Json options, so the fixtures reflect what goes on the wire.
    private static JsonSerializerOptions Options => SystemTextJsonMessageSerializer.Options;

    private const string RequestedJson = """
        {"jobId":"11111111-2222-3333-4444-555555555555","question":"How many orders?","requestedAtUtc":"2026-03-04T05:06:07+02:00"}
        """;

    private const string SucceededJson = """
        {"jobId":"11111111-2222-3333-4444-555555555555","completedAtUtc":"2026-03-04T05:06:07+02:00","rowCount":42,"durationMs":1234}
        """;

    private const string FailedJson = """
        {"jobId":"11111111-2222-3333-4444-555555555555","failedAtUtc":"2026-03-04T05:06:07+02:00","errorCode":"sql_validation_failed"}
        """;

    private static void AssertJsonEqual(string expected, string actual) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)),
            $"Expected {expected} but was {actual}");

    [Fact]
    public void Requested_MatchesGoldenJson() =>
        AssertJsonEqual(RequestedJson,
            JsonSerializer.Serialize(new QueryExecutionRequested(JobId, "How many orders?", At), Options));

    [Fact]
    public void Succeeded_MatchesGoldenJson() =>
        AssertJsonEqual(SucceededJson,
            JsonSerializer.Serialize(new QueryExecutionSucceeded(JobId, At, 42, 1234), Options));

    [Fact]
    public void Failed_MatchesGoldenJson() =>
        AssertJsonEqual(FailedJson,
            JsonSerializer.Serialize(new QueryExecutionFailed(JobId, At, "sql_validation_failed"), Options));

    [Fact]
    public void Requested_RoundTrips_PreservingOffset()
    {
        var original = new QueryExecutionRequested(JobId, "How many orders?", At);

        var copy = JsonSerializer.Deserialize<QueryExecutionRequested>(JsonSerializer.Serialize(original, Options), Options);

        Assert.Equal(original, copy);
        Assert.Equal(At.Offset, copy!.RequestedAtUtc.Offset);
    }

    [Fact]
    public void Succeeded_RoundTrips()
    {
        var original = new QueryExecutionSucceeded(JobId, At, 42, 1234);

        var copy = JsonSerializer.Deserialize<QueryExecutionSucceeded>(JsonSerializer.Serialize(original, Options), Options);

        Assert.Equal(original, copy);
        Assert.Equal(At.Offset, copy!.CompletedAtUtc.Offset);
    }

    [Fact]
    public void Failed_RoundTrips()
    {
        var original = new QueryExecutionFailed(JobId, At, "sql_validation_failed");

        var copy = JsonSerializer.Deserialize<QueryExecutionFailed>(JsonSerializer.Serialize(original, Options), Options);

        Assert.Equal(original, copy);
        Assert.Equal(At.Offset, copy!.FailedAtUtc.Offset);
    }

    [Fact]
    public void Requested_IgnoresUnknownProperties()
    {
        var json = RequestedJson.Replace("{", "{\"futureField\":{\"x\":1},", StringComparison.Ordinal);

        var message = JsonSerializer.Deserialize<QueryExecutionRequested>(json, Options);

        Assert.Equal(new QueryExecutionRequested(JobId, "How many orders?", At), message);
    }

    [Fact]
    public void Succeeded_IgnoresUnknownProperties()
    {
        var json = SucceededJson.Replace("{", "{\"futureField\":\"x\",", StringComparison.Ordinal);

        Assert.Equal(new QueryExecutionSucceeded(JobId, At, 42, 1234),
            JsonSerializer.Deserialize<QueryExecutionSucceeded>(json, Options));
    }

    [Fact]
    public void Failed_IgnoresUnknownProperties()
    {
        var json = FailedJson.Replace("{", "{\"futureField\":1,", StringComparison.Ordinal);

        Assert.Equal(new QueryExecutionFailed(JobId, At, "sql_validation_failed"),
            JsonSerializer.Deserialize<QueryExecutionFailed>(json, Options));
    }

    [Theory]
    [InlineData(typeof(QueryExecutionRequested), "QueryExecutionRequested")]
    [InlineData(typeof(QueryExecutionSucceeded), "QueryExecutionSucceeded")]
    [InlineData(typeof(QueryExecutionFailed), "QueryExecutionFailed")]
    public void WireIdentity_IsPinned(Type contract, string name)
    {
        Assert.Equal("LamprosInsights.Contracts.QueryExecution", contract.Namespace);
        Assert.Equal(name, contract.Name);
    }
}

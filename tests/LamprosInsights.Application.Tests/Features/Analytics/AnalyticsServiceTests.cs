using LamprosInsights.Application.Features.Analytics.Exceptions;
using LamprosInsights.Application.Features.Analytics.Dtos;
using LamprosInsights.Application.Features.Analytics.Models;
using LamprosInsights.Application.Features.Analytics.Prompts;
using LamprosInsights.Application.Features.Analytics.Services;
using LamprosInsights.Application.Tests.Fakes;

namespace LamprosInsights.Application.Tests.Features.Analytics;

public class AnalyticsServiceTests
{
    private readonly FakeSchemaProvider _schemaProvider = new();
    private readonly FakeAIProvider _aiProvider = new();
    private readonly FakeSqlValidator _validator = new();
    private readonly FakeSqlExecutor _executor = new();

    private AnalyticsService CreateService() => new(
        _schemaProvider,
        _aiProvider,
        new AnalyticsPromptBuilder(),
        _validator,
        _executor);

    [Fact]
    public async Task GenerateSqlAsync_ValidSql_ExecutesAndReturnsResult()
    {
        var expected = new AnalyticsQueryResult { RowCount = 3 };
        _executor.ResultToReturn = expected;

        var response = await CreateService().GenerateSqlAsync("How many customers?");

        Assert.True(response.IsValid);
        Assert.Empty(response.ValidationErrors);
        Assert.Equal(_aiProvider.SqlToReturn, response.Sql);
        Assert.Same(expected, response.Result);
        Assert.Equal([_aiProvider.SqlToReturn], _executor.ExecutedSql);
    }

    [Fact]
    public async Task GenerateSqlAsync_InvalidSql_IsNotExecuted()
    {
        _aiProvider.SqlToReturn = "DROP TABLE Customers";
        _validator.ErrorsToReturn = ["SQL must begin with SELECT statement"];

        var response = await CreateService().GenerateSqlAsync("Delete everything");

        Assert.False(response.IsValid);
        Assert.Equal(["SQL must begin with SELECT statement"], response.ValidationErrors);
        Assert.Equal("DROP TABLE Customers", response.Sql);
        Assert.Null(response.Result);
        Assert.Empty(_executor.ExecutedSql);
    }

    [Fact]
    public async Task GenerateSqlAsync_ValidatesTheSqlReturnedByTheAIProvider()
    {
        await CreateService().GenerateSqlAsync("Top customers");

        Assert.Equal(_aiProvider.SqlToReturn, _validator.ReceivedSql);
    }

    [Fact]
    public async Task GenerateSqlAsync_SendsSchemaAndQuestionToAIProvider()
    {
        _schemaProvider.Schema = new DatabaseSchema
        {
            Tables =
            [
                new TableSchema
                {
                    SchemaName = "dbo",
                    Name = "Orders",
                    Columns =
                    [
                        new ColumnSchema { Name = "Id", DataType = "int" },
                        new ColumnSchema { Name = "Total", DataType = "decimal" }
                    ]
                }
            ]
        };

        await CreateService().GenerateSqlAsync("What is total revenue?");

        Assert.NotNull(_aiProvider.ReceivedPrompt);
        Assert.Contains("Table: Orders", _aiProvider.ReceivedPrompt);
        Assert.Contains("- Total (decimal)", _aiProvider.ReceivedPrompt);
        Assert.Contains("What is total revenue?", _aiProvider.ReceivedPrompt);
    }

    [Fact]
    public async Task GenerateSqlAsync_PassesCancellationTokenToSchemaAIProviderAndExecutor()
    {
        using var cts = new CancellationTokenSource();

        await CreateService().GenerateSqlAsync("Any question", cts.Token);

        Assert.Equal(cts.Token, _schemaProvider.ReceivedToken);
        Assert.Equal(cts.Token, _aiProvider.ReceivedToken);
        Assert.Equal(cts.Token, _executor.ReceivedToken);
    }

    [Fact]
    public async Task GenerateSqlAsync_FetchesSchemaOncePerRequest()
    {
        await CreateService().GenerateSqlAsync("Any question");

        Assert.Equal(1, _schemaProvider.CallCount);
    }

    [Fact]
    public async Task GenerateSqlAsync_PassesTheSameSchemaSnapshotToTheValidator()
    {
        await CreateService().GenerateSqlAsync("Any question");

        Assert.Same(_schemaProvider.Schema, _validator.ReceivedSchema);
    }

    [Fact]
    public async Task GenerateSqlAsync_AIProviderFails_RethrowsAndDoesNotExecute()
    {
        _aiProvider.ExceptionToThrow = new InvalidOperationException("provider down");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateService().GenerateSqlAsync("Any question"));

        Assert.Equal("provider down", ex.Message);
        Assert.Empty(_executor.ExecutedSql);
    }

    [Fact]
    public async Task GenerateSqlAsync_ExecutorTimesOut_PropagatesQueryTimeoutException()
    {
        var timeout = new QueryTimeoutException(30);
        _executor.ExceptionToThrow = timeout;

        var ex = await Assert.ThrowsAsync<QueryTimeoutException>(
            () => CreateService().GenerateSqlAsync("Any question"));

        Assert.Same(timeout, ex);
    }

    [Fact]
    public async Task GenerateSqlAsync_ExecutorFails_Rethrows()
    {
        _executor.ExceptionToThrow = new TimeoutException("query timed out");

        await Assert.ThrowsAsync<TimeoutException>(
            () => CreateService().GenerateSqlAsync("Any question"));
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LamprosInsights.Application.Features.Analytics.Dtos;
using LamprosInsights.Application.Features.Analytics.Exceptions;
using Microsoft.Extensions.Logging;

namespace LamprosInsights.Api.Tests;

public class ApiErrorHandlingTests : IClassFixture<ApiFactory>
{
    private const string ProblemJson = "application/problem+json";
    private const string GenerateSqlUrl = "/api/analytics/generate-sql";

    private readonly ApiFactory _factory;
    private readonly HttpClient _client;

    public ApiErrorHandlingTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Analytics.ExceptionToThrow = null;
        _factory.Logs.Clear();
        _client = factory.CreateClient(new() { AllowAutoRedirect = false });
    }

    private static StringContent Json(string body) =>
        new(body, Encoding.UTF8, "application/json");

    [Fact]
    public async Task UnhandledException_Returns500ProblemDetails_WithoutLeakingDetails()
    {
        _factory.Analytics.ExceptionToThrow =
            new InvalidOperationException("Password=secret;Server=prod-sql");

        var response = await _client.PostAsync(GenerateSqlUrl, Json("""{"question":"q"}"""));
        var raw = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(ProblemJson, response.Content.Headers.ContentType?.MediaType);

        using var doc = JsonDocument.Parse(raw);
        Assert.True(doc.RootElement.TryGetProperty("title", out _));
        Assert.Equal(500, doc.RootElement.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("traceId").GetString()));

        Assert.DoesNotContain("secret", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Password", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("prod-sql", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(nameof(InvalidOperationException), raw);
        Assert.DoesNotContain(" at ", raw);
    }

    [Fact]
    public async Task QueryTimeout_Returns504ProblemDetails_WithoutLeakingDetails()
    {
        _factory.Analytics.ExceptionToThrow =
            new QueryTimeoutException(30, new Exception("Server=prod-sql;Password=secret"));

        var response = await _client.PostAsync(GenerateSqlUrl, Json("""{"question":"q"}"""));
        var raw = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        Assert.Equal(ProblemJson, response.Content.Headers.ContentType?.MediaType);

        using var doc = JsonDocument.Parse(raw);
        Assert.Equal("The query took too long to run.", doc.RootElement.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("traceId").GetString()));

        Assert.DoesNotContain("secret", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Password", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("prod-sql", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(nameof(QueryTimeoutException), raw);
        Assert.DoesNotContain(" at ", raw);
    }

    [Fact]
    public async Task UnknownRoute_Returns404ProblemDetails()
    {
        var response = await _client.GetAsync("/api/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ProblemJson, response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    public async Task MalformedOrMissingBody_Returns400ProblemDetails_WithTraceId(string body)
    {
        var response = await _client.PostAsync(GenerateSqlUrl, Json(body));
        var raw = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ProblemJson, response.Content.Headers.ContentType?.MediaType);

        using var doc = JsonDocument.Parse(raw);
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task InvalidSql_Returns200WithValidationErrors_AndNoErrorMessageProperty()
    {
        _factory.Analytics.ResponseToReturn = new GenerateSqlResponse
        {
            Sql = "DROP TABLE x",
            IsValid = false,
            ValidationErrors = ["Only SELECT statements are allowed."]
        };

        var response = await _client.PostAsync(GenerateSqlUrl, Json("""{"question":"q"}"""));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(doc.RootElement.GetProperty("isValid").GetBoolean());
        Assert.Equal(1, doc.RootElement.GetProperty("validationErrors").GetArrayLength());
        Assert.False(doc.RootElement.TryGetProperty("errorMessage", out _));
    }

    private static readonly string[] Forbidden = ["secret", "Password", "prod-sql", "John Smith", "Login failed", "sk-secret"];

    private async Task<(HttpResponseMessage Response, string Raw)> PostWithAsync(Exception ex)
    {
        _factory.Analytics.ExceptionToThrow = ex;
        var response = await _client.PostAsync(GenerateSqlUrl, Json("""{"question":"q"}"""));
        return (response, await response.Content.ReadAsStringAsync());
    }

    private void AssertNothingSensitiveLogged()
    {
        var entries = _factory.Logs.Entries;
        Assert.NotEmpty(entries);
        foreach (var entry in entries)
        {
            Assert.Null(entry.Exception);
            foreach (var word in Forbidden)
            {
                Assert.DoesNotContain(word, entry.Everything, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    private CapturedLogEntry HandlerEntry() =>
        Assert.Single(_factory.Logs.Entries, e => e.Category.EndsWith(nameof(ErrorHandling.GlobalExceptionHandler)));

    [Fact]
    public async Task UnhandledException_LogsTypeAndTraceId_ButNoMessagesOrExceptionObjects()
    {
        var (_, raw) = await PostWithAsync(new InvalidOperationException(
            "Password=secret;Server=prod-sql; value 'John Smith'",
            new Exception("inner secret")));
        using var doc = JsonDocument.Parse(raw);
        var traceId = doc.RootElement.GetProperty("traceId").GetString()!;

        AssertNothingSensitiveLogged();
        var entry = HandlerEntry();
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("System.InvalidOperationException", entry.Everything);
        Assert.Contains(traceId, entry.Everything);
    }

    [Fact]
    public async Task DataSourceException_LogsErrorNumber_ButNotInnerMessage()
    {
        var (response, raw) = await PostWithAsync(
            new DataSourceException(18456, new Exception("Login failed for user 'secret-user'")));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        using var doc = JsonDocument.Parse(raw);
        Assert.Equal("An unexpected error occurred.", doc.RootElement.GetProperty("title").GetString());
        Assert.Equal("Quote the trace ID when reporting this issue.", doc.RootElement.GetProperty("detail").GetString());

        AssertNothingSensitiveLogged();
        Assert.DoesNotContain("secret-user", string.Join("\n", _factory.Logs.Entries.Select(e => e.Everything)));
        var entry = HandlerEntry();
        Assert.Contains("18456", entry.Everything);
        Assert.Contains("The data source returned an error.", entry.Everything);
    }

    [Fact]
    public async Task AIProviderException_LogsStatusCode_ButNotInnerMessage()
    {
        var (response, _) = await PostWithAsync(
            new AIProviderException(401, new Exception("Incorrect API key provided: sk-secret")));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        AssertNothingSensitiveLogged();
        var entry = HandlerEntry();
        Assert.Contains("401", entry.Everything);
        Assert.Contains("The AI provider returned an error.", entry.Everything);
    }

    [Fact]
    public async Task QueryTimeout_LogsNothingFromInnerException()
    {
        var (response, _) = await PostWithAsync(
            new QueryTimeoutException(30, new Exception("Server=prod-sql;Password=secret")));

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        AssertNothingSensitiveLogged();
    }
}

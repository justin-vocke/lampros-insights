using System.Net;
using System.Text.Json;
using LamprosInsights.Application.Features.QueryJobs.Abstractions;
using LamprosInsights.Application.Features.QueryJobs.Services;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LamprosInsights.Api.Tests;

/// <summary>
/// Drives the real QueryJobService/EfQueryJobStore against an unreachable database and proves no
/// logger (ours or EF Core's) writes vendor exception text, server names or credentials.
/// </summary>
public class QueryJobsLogLeakTests : IClassFixture<ApiFactory>
{
    // Connection refused on a closed local port fails immediately and offline; the short
    // Connect Timeout bounds the worst case. The password is a unique marker to search logs for.
    private const string UnreachableConnectionString =
        "Server=127.0.0.1,1;Database=LeakProbeDb;User ID=leak_probe_user;Password=LeakProbePwd-9f3a;Connect Timeout=1;Encrypt=False;";

    private readonly ApiFactory _factory;

    public QueryJobsLogLeakTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Get_WhenJobStoreUnreachable_Returns500AndLogsNoVendorExceptionText()
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:JobStore"] = UnreachableConnectionString
                }));

            builder.ConfigureTestServices(services =>
            {
                // Swap the fake back for the real service so the EF store is exercised.
                services.RemoveAll<IQueryJobService>();
                services.AddScoped<IQueryJobService, QueryJobService>();
            });
        });
        var client = factory.CreateClient(new() { AllowAutoRedirect = false });
        _factory.Logs.Clear();

        var response = await client.GetAsync($"/api/query-jobs/{Guid.NewGuid()}");
        var raw = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var doc = JsonDocument.Parse(raw);
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("traceId").GetString()));

        var entries = _factory.Logs.Entries;
        Assert.NotEmpty(entries); // our own handler entry must still be there

        string[] forbidden =
        [
            "Error Number:", "ClientConnectionId", "Login failed",
            "127.0.0.1", "LeakProbeDb", "leak_probe_user", "LeakProbePwd"
        ];
        var leaks = entries
            .SelectMany(e => forbidden
                .Where(f => e.Everything.Contains(f, StringComparison.OrdinalIgnoreCase))
                .Select(f => $"{e.Category} leaked '{f}'"))
            .Distinct()
            .ToList();
        Assert.True(leaks.Count == 0, string.Join("; ", leaks));
    }
}

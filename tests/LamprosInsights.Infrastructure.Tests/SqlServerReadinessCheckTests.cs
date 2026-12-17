using System.Diagnostics;
using LamprosInsights.Infrastructure.AI.OpenAI;
using LamprosInsights.Infrastructure.Persistence.Health;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LamprosInsights.Infrastructure.Tests;

public class SqlServerReadinessCheckTests
{
    private const string Secret = "SuperSecretPw123";

    private static IConfiguration Config(string? connectionString) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:AnalyticsReadOnly"] = connectionString
            })
            .Build();

    [Fact]
    public async Task UnreachableServer_ReturnsUnhealthy_Bounded_WithoutExceptionOrSecrets()
    {
        var check = new SqlServerReadinessCheck(
            Config($"Server=127.0.0.1,1;Database=x;User ID=u;Password={Secret};Connect Timeout=1;"),
            NullLogger<SqlServerReadinessCheck>.Instance,
            TimeSpan.FromSeconds(3));

        var sw = Stopwatch.StartNew();
        var result = await check.CheckHealthAsync(new HealthCheckContext());
        sw.Stop();

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Null(result.Exception);
        Assert.DoesNotContain(Secret, result.Description);
        Assert.DoesNotContain("127.0.0.1", result.Description);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"Took {sw.Elapsed}");
    }

    [Fact]
    public async Task MissingConnectionString_ReturnsUnhealthy()
    {
        var check = new SqlServerReadinessCheck(
            Config(null), NullLogger<SqlServerReadinessCheck>.Instance);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Null(result.Exception);
    }
}

public class OpenAIProviderTests
{
    [Fact]
    public void Constructs_FromOptions()
    {
        var provider = new OpenAIProvider(Options.Create(new OpenAIOptions { ApiKey = "dummy" }));

        Assert.NotNull(provider);
        Assert.Equal("gpt-4.1-mini", new OpenAIOptions().Model);
    }

    [Theory]
    [InlineData("", "gpt-4.1-mini", "OpenAI:ApiKey")]
    [InlineData("dummy", " ", "OpenAI:Model")]
    public void Throws_NamingTheSetting_WhenOptionMissing(string key, string model, string expected)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            new OpenAIProvider(Options.Create(new OpenAIOptions { ApiKey = key, Model = model })));

        Assert.Contains(expected, ex.Message);
    }
}

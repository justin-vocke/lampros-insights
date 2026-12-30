using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace LamprosInsights.Api.Tests;

public class HealthEndpointTests
{
    private sealed class FakeHealthCheck(HealthCheckResult result) : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(result);
    }

    private static HttpClient ClientWithReadiness(ApiFactory factory, HealthCheckResult result) =>
        factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.Configure<HealthCheckServiceOptions>(o =>
            {
                o.Registrations.Clear();
                o.Registrations.Add(new HealthCheckRegistration(
                    "database", new FakeHealthCheck(result), null, ["ready"]));
            }))).CreateClient();

    [Fact]
    public async Task Live_Returns200Healthy_WithoutRunningChecks()
    {
        // The only check fails, yet liveness must stay healthy.
        using var factory = new ApiFactory();
        using var client = ClientWithReadiness(factory, HealthCheckResult.Unhealthy("down"));

        var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Ready_Returns503Unhealthy_WithoutDetails_WhenCheckFails()
    {
        using var factory = new ApiFactory();
        using var client = ClientWithReadiness(
            factory, HealthCheckResult.Unhealthy("Password=secret", new InvalidOperationException("Server=prod")));

        var response = await client.GetAsync("/health/ready");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", body);
    }

    [Fact]
    public async Task Ready_Returns200Healthy_WhenCheckPasses()
    {
        using var factory = new ApiFactory();
        using var client = ClientWithReadiness(factory, HealthCheckResult.Healthy());

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("ConnectionStrings:AnalyticsReadOnly")]
    [InlineData("ConnectionStrings:JobStore")]
    [InlineData("OpenAI:ApiKey")]
    [InlineData("RabbitMq:Host")]
    [InlineData("RabbitMq:Username")]
    [InlineData("RabbitMq:Password")]
    public void Startup_Fails_NamingTheSetting_WhenRequiredSettingIsEmpty(string key)
    {
        const string otherSecret = "Password=do-not-leak-me";
        using var factory = new ApiFactory().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [key] = "",
                    ["ConnectionStrings:DefaultConnection"] = otherSecret
                })));

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var text = ex.ToString();
        Assert.Contains(key, text);
        Assert.DoesNotContain("do-not-leak-me", text);
        Assert.DoesNotContain("dummy-key", text);
    }
}

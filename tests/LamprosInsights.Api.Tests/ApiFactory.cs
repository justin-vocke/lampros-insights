using LamprosInsights.Application.Features.Analytics.Abstractions;
using LamprosInsights.Application.Features.QueryJobs.Abstractions;
using MassTransit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace LamprosInsights.Api.Tests;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public FakeAnalyticsService Analytics { get; } = new();

    public FakeQueryJobService QueryJobs { get; } = new();

    public CapturingLoggerProvider Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Development matches the environment where the developer exception page
        // would otherwise take over, so the tests prove problem+json wins there too.
        builder.UseEnvironment("Development");

        // Harmless dummy values; nothing in these tests touches a database or OpenAI.
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Server=localhost;Database=Dummy;Trusted_Connection=True;",
                ["ConnectionStrings:JobStore"] = "Server=localhost;Database=Dummy;User ID=dummy;Password=dummy;",
                ["ConnectionStrings:AnalyticsReadOnly"] = "Server=localhost;Database=Dummy;User ID=dummy;Password=dummy;",
                ["OpenAI:ApiKey"] = "dummy-key",
                ["RabbitMq:Host"] = "localhost",
                ["RabbitMq:Username"] = "dummy",
                ["RabbitMq:Password"] = "dummy"
            }));

        // Added after the app's own providers; the app's configured log filters still apply.
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAnalyticsService>();
            services.AddSingleton<IAnalyticsService>(Analytics);

            services.RemoveAll<IQueryJobService>();
            services.AddSingleton<IQueryJobService>(QueryJobs);

            // Replaces the RabbitMQ transport with the in-memory one: tests never reach a broker.
            services.AddMassTransitTestHarness();
        });
    }
}

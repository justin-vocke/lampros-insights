using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace LamprosInsights.Api.Tests;

public class MessagingRegistrationTests
{
    [Fact]
    public void Tests_UseTheInMemoryTransport_NotRabbitMq()
    {
        using var factory = new ApiFactory();
        using var scope = factory.Services.CreateScope();

        var bus = scope.ServiceProvider.GetRequiredService<IBus>();

        Assert.Equal("loopback", bus.Address.Scheme);
    }

    [Fact]
    public void BusHealthCheck_IsTaggedBroker_AndNeverReady()
    {
        using var factory = new ApiFactory();
        var registrations = factory.Services
            .GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;

        var database = Assert.Single(registrations, r => r.Name == "database");
        Assert.Contains("ready", database.Tags);

        var bus = Assert.Single(registrations, r => r.Tags.Contains("broker"));
        Assert.DoesNotContain("ready", bus.Tags);
        Assert.DoesNotContain(registrations, r => r.Name != "database" && r.Tags.Contains("ready"));
    }
}

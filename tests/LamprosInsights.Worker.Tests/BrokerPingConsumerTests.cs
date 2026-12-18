using LamprosInsights.Infrastructure.Messaging.Diagnostics;
using LamprosInsights.Worker.Consumers;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace LamprosInsights.Worker.Tests;

public class BrokerPingConsumerTests
{
    [Fact]
    public async Task Ping_IsAnsweredWithPong_CarryingTheSameCorrelationId()
    {
        await using var provider = new ServiceCollection()
            .AddLogging()
            .AddMassTransitTestHarness(x => x.AddConsumer<BrokerPingConsumer>())
            .BuildServiceProvider(true);

        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        var correlationId = Guid.NewGuid();
        var client = harness.GetRequestClient<BrokerPing>();

        var response = await client.GetResponse<BrokerPong>(new BrokerPing(correlationId, DateTimeOffset.UtcNow));

        Assert.Equal(correlationId, response.Message.CorrelationId);
        var consumed = 0;
        await foreach (var _ in harness.Consumed.SelectAsync<BrokerPing>())
        {
            consumed++;
        }
        Assert.Equal(1, consumed);
        Assert.True(await harness.GetConsumerHarness<BrokerPingConsumer>().Consumed.Any<BrokerPing>());
    }
}

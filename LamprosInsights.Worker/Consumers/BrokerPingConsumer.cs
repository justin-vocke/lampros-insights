using LamprosInsights.Infrastructure.Messaging.Diagnostics;
using MassTransit;

namespace LamprosInsights.Worker.Consumers;

/// <summary>Answers <see cref="BrokerPing"/> with a <see cref="BrokerPong"/> to prove the worker is consuming.</summary>
public sealed class BrokerPingConsumer(ILogger<BrokerPingConsumer> logger) : IConsumer<BrokerPing>
{
    public async Task Consume(ConsumeContext<BrokerPing> context)
    {
        logger.LogInformation("Received broker ping {CorrelationId}", context.Message.CorrelationId);

        await context.RespondAsync(new BrokerPong(context.Message.CorrelationId, DateTimeOffset.UtcNow));
    }
}

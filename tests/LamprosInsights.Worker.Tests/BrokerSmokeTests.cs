using LamprosInsights.Contracts.QueryExecution;
using LamprosInsights.Infrastructure.Messaging.Diagnostics;
using MassTransit;

namespace LamprosInsights.Worker.Tests;

/// <summary>Runs only when LAMPROS_BROKER_SMOKE=1 (needs the compose stack up).</summary>
public sealed class BrokerSmokeFactAttribute : FactAttribute
{
    public BrokerSmokeFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LAMPROS_BROKER_SMOKE") != "1")
        {
            Skip = "Set LAMPROS_BROKER_SMOKE=1 (and RabbitMq__Username/RabbitMq__Password) to run against a real broker.";
        }
    }
}

public class BrokerSmokeTests
{
    [BrokerSmokeFact]
    public async Task Ping_SentToTheBroker_IsAnsweredByTheRunningWorker()
    {
        var host = Environment.GetEnvironmentVariable("RabbitMq__Host") is { Length: > 0 } h ? h : "localhost";
        var username = Environment.GetEnvironmentVariable("RabbitMq__Username");
        var password = Environment.GetEnvironmentVariable("RabbitMq__Password");
        Assert.False(string.IsNullOrWhiteSpace(username), "RabbitMq__Username must be set.");
        Assert.False(string.IsNullOrWhiteSpace(password), "RabbitMq__Password must be set.");

        var bus = Bus.Factory.CreateUsingRabbitMq(cfg =>
            cfg.Host(host, "/", h =>
            {
                h.Username(username!);
                h.Password(password!);
            }));

        await bus.StartAsync(new CancellationTokenSource(TimeSpan.FromSeconds(15)).Token);
        try
        {
            var client = bus.CreateRequestClient<BrokerPing>(
                new Uri($"queue:{DiagnosticsEndpoint.Name}"), RequestTimeout.After(s: 15));
            var correlationId = Guid.NewGuid();

            var response = await client.GetResponse<BrokerPong>(new BrokerPing(correlationId, DateTimeOffset.UtcNow));

            Assert.Equal(correlationId, response.Message.CorrelationId);
        }
        finally
        {
            await bus.StopAsync();
        }
    }

    /// <summary>
    /// Publishes a real QueryExecutionRequested. Verify manually with `docker compose logs worker`
    /// (JobId logged, question not) and `rabbitmqctl list_queues name consumers` (query-execution: 1).
    /// </summary>
    [BrokerSmokeFact]
    public async Task QueryExecutionRequested_PublishedToTheBroker_IsAccepted()
    {
        var host = Environment.GetEnvironmentVariable("RabbitMq__Host") is { Length: > 0 } h ? h : "localhost";
        var username = Environment.GetEnvironmentVariable("RabbitMq__Username");
        var password = Environment.GetEnvironmentVariable("RabbitMq__Password");
        Assert.False(string.IsNullOrWhiteSpace(username), "RabbitMq__Username must be set.");
        Assert.False(string.IsNullOrWhiteSpace(password), "RabbitMq__Password must be set.");

        var bus = Bus.Factory.CreateUsingRabbitMq(cfg =>
            cfg.Host(host, "/", h =>
            {
                h.Username(username!);
                h.Password(password!);
            }));

        await bus.StartAsync(new CancellationTokenSource(TimeSpan.FromSeconds(15)).Token);
        try
        {
            var jobId = Guid.NewGuid();
            await bus.Publish(
                new QueryExecutionRequested(jobId, "smoke-test-question-do-not-log", DateTimeOffset.UtcNow),
                context => context.CorrelationId = jobId);

            Console.WriteLine($"Published QueryExecutionRequested JobId={jobId}");
        }
        finally
        {
            await bus.StopAsync();
        }
    }
}

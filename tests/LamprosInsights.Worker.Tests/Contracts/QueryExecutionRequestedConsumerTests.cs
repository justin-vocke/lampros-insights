using LamprosInsights.Contracts.QueryExecution;
using LamprosInsights.Worker.Consumers;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LamprosInsights.Worker.Tests.Contracts;

public class QueryExecutionRequestedConsumerTests
{
    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly List<string> _lines = [];

        public IReadOnlyList<string> Lines
        {
            get { lock (_lines) { return _lines.ToArray(); } }
        }

        public ILogger CreateLogger(string categoryName) => new Logger(this);

        public void Dispose()
        {
        }

        private sealed class Logger(CapturingLoggerProvider owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                var values = state is IEnumerable<KeyValuePair<string, object?>> pairs
                    ? string.Join(";", pairs.Select(p => $"{p.Key}={p.Value}"))
                    : string.Empty;
                lock (owner._lines)
                {
                    owner._lines.Add($"{formatter(state, exception)}|{values}|{exception}");
                }
            }
        }
    }

    [Fact]
    public async Task Consume_LogsJobId_ButNeverTheQuestion()
    {
        var logs = new CapturingLoggerProvider();
        await using var provider = new ServiceCollection()
            .AddLogging(b => b.AddProvider(logs))
            .AddMassTransitTestHarness(x => x.AddConsumer<QueryExecutionRequestedConsumer>())
            .BuildServiceProvider(true);

        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        var jobId = Guid.NewGuid();
        const string question = "secret-question-text revenue by region";
        await harness.Bus.Publish(new QueryExecutionRequested(jobId, question, DateTimeOffset.UtcNow));

        Assert.True(await harness.Consumed.Any<QueryExecutionRequested>());
        Assert.True(await harness.GetConsumerHarness<QueryExecutionRequestedConsumer>()
            .Consumed.Any<QueryExecutionRequested>());
        Assert.False(await harness.Published.Any<Fault<QueryExecutionRequested>>());

        var all = string.Join("\n", logs.Lines);
        Assert.Contains(jobId.ToString(), all);
        Assert.DoesNotContain("secret-question-text", all);
    }
}

using LamprosInsights.Contracts.QueryExecution;
using MassTransit;

namespace LamprosInsights.Worker.Consumers;

/// <summary>
/// Temporary placeholder: logs receipt and completes. LAM-129 replaces it with real execution.
/// Logs identifiers only; the question is user input and is never logged.
/// </summary>
public sealed class QueryExecutionRequestedConsumer(ILogger<QueryExecutionRequestedConsumer> logger)
    : IConsumer<QueryExecutionRequested>
{
    public Task Consume(ConsumeContext<QueryExecutionRequested> context)
    {
        logger.LogInformation(
            "Received query execution request for job {JobId} (message {MessageId})",
            context.Message.JobId,
            context.MessageId);

        return Task.CompletedTask;
    }
}

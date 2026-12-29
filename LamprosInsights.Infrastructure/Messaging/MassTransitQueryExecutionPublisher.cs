using LamprosInsights.Application.Features.Analytics.Abstractions;
using LamprosInsights.Contracts.QueryExecution;
using MassTransit;

namespace LamprosInsights.Infrastructure.Messaging;

/// <summary>
/// Publishes <see cref="QueryExecutionRequested"/> through MassTransit. Uses Publish (not Send) so
/// routing is by topology. Deliberately does not log the question (user input).
/// </summary>
public sealed class MassTransitQueryExecutionPublisher(
    IPublishEndpoint publishEndpoint,
    TimeProvider timeProvider) : IQueryExecutionPublisher
{
    public Task PublishQueryExecutionRequestedAsync(
        Guid jobId, string question, CancellationToken cancellationToken = default)
    {
        if (jobId == Guid.Empty)
        {
            throw new ArgumentException("Job id must not be empty.", nameof(jobId));
        }

        if (string.IsNullOrWhiteSpace(question))
        {
            throw new ArgumentException("Question must not be empty or whitespace.", nameof(question));
        }

        var message = new QueryExecutionRequested(jobId, question, timeProvider.GetUtcNow());

        return publishEndpoint.Publish(message, context => context.CorrelationId = jobId, cancellationToken);
    }
}

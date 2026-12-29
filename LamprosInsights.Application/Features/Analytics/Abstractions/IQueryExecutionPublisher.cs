namespace LamprosInsights.Application.Features.Analytics.Abstractions;

/// <summary>
/// Hands a question to the asynchronous query execution pipeline. Primitives only, so
/// Application stays independent of the message contracts and the broker library.
/// </summary>
public interface IQueryExecutionPublisher
{
    Task PublishQueryExecutionRequestedAsync(Guid jobId, string question, CancellationToken cancellationToken = default);
}

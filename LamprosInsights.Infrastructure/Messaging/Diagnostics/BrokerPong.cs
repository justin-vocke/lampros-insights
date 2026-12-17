namespace LamprosInsights.Infrastructure.Messaging.Diagnostics;

/// <summary>Reply to <see cref="BrokerPing"/>, carrying the same correlation id.</summary>
public sealed record BrokerPong(Guid CorrelationId, DateTimeOffset RepliedAt);

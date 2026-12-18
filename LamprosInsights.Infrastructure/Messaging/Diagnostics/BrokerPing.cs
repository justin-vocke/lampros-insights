namespace LamprosInsights.Infrastructure.Messaging.Diagnostics;

/// <summary>Diagnostic request used to prove publisher -> broker -> consumer connectivity.</summary>
public sealed record BrokerPing(Guid CorrelationId, DateTimeOffset SentAt);

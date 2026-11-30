namespace LamprosInsights.Infrastructure.Persistence;

public static class ConnectionStringNames
{
    /// <summary>Owner-level connection used by EF Core and migrations only.</summary>
    public const string DefaultConnection = "DefaultConnection";

    /// <summary>Read-only connection used for AI-generated SQL execution and schema discovery.</summary>
    public const string AnalyticsReadOnly = "AnalyticsReadOnly";
}

using LamprosInsights.Application.Features.Analytics.Exceptions;

namespace LamprosInsights.Api.ErrorHandling;

/// <summary>
/// Extracts only log-safe facts from an exception. Messages of vendor and framework
/// exceptions can contain customer data, SQL fragments or API keys, so they are never
/// returned; only <see cref="AnalyticsException"/> messages (fixed by contract) are.
/// </summary>
internal static class ExceptionLogDescriber
{
    public static string TypeName(Exception exception) =>
        exception.GetType().FullName ?? exception.GetType().Name;

    public static string? SafeMessage(Exception exception) =>
        exception is AnalyticsException ? exception.Message : null;

    public static int? ProviderErrorNumber(Exception exception) =>
        (exception as DataSourceException)?.ProviderErrorNumber;

    public static int? StatusCode(Exception exception) =>
        (exception as AIProviderException)?.StatusCode;

    /// <summary>Inner exception type names only, e.g. "A -> B"; null when there are none.</summary>
    public static string? InnerExceptionTypes(Exception exception)
    {
        var names = new List<string>();
        Collect(exception, names);
        return names.Count == 0 ? null : string.Join(" -> ", names);
    }

    private static void Collect(Exception exception, List<string> names)
    {
        if (exception is AggregateException aggregate)
        {
            foreach (var inner in aggregate.InnerExceptions)
            {
                names.Add(TypeName(inner));
                Collect(inner, names);
            }

            return;
        }

        if (exception.InnerException is { } single)
        {
            names.Add(TypeName(single));
            Collect(single, names);
        }
    }
}

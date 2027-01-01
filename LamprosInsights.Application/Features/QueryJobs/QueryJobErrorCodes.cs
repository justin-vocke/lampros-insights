namespace LamprosInsights.Application.Features.QueryJobs;

/// <summary>
/// Fixed catalogue of failure codes stored on a job. Messages are fixed and user-safe:
/// exception text is never persisted or returned.
/// </summary>
public static class QueryJobErrorCodes
{
    public const string AiProviderUnavailable = "ai_provider_unavailable";
    public const string SqlValidationFailed = "sql_validation_failed";
    public const string QueryTimeout = "query_timeout";
    public const string DataSourceError = "data_source_error";
    public const string InternalError = "internal_error";

    private const string GenericMessage = "An unexpected error occurred while processing the query.";

    public static string GetSafeMessage(string? code) => code switch
    {
        AiProviderUnavailable => "The AI service is currently unavailable. Please try again later.",
        SqlValidationFailed => "The generated query could not be validated and was not run.",
        QueryTimeout => "The query took too long to run and was stopped.",
        DataSourceError => "The data source returned an error while running the query.",
        InternalError => GenericMessage,
        _ => GenericMessage
    };
}

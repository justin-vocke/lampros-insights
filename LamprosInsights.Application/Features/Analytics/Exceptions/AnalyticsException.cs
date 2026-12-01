namespace LamprosInsights.Application.Features.Analytics.Exceptions
{
    /// <summary>
    /// Base type for application exceptions whose messages are safe to log.
    /// Subclasses must pass a FIXED message that never contains SQL, prompts, questions,
    /// query results, credentials, connection details or any other runtime data.
    /// Because of this contract the global exception handler logs these messages.
    /// Vendor and framework exception messages are never logged.
    /// </summary>
    public abstract class AnalyticsException : Exception
    {
        protected AnalyticsException(string safeMessage, Exception? innerException = null)
            : base(safeMessage, innerException)
        {
        }
    }
}

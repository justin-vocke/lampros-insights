namespace LamprosInsights.Application.Features.Analytics.Exceptions
{
    /// <summary>
    /// Thrown when the AI provider fails. The message is fixed; the HTTP status code is safe to log.
    /// </summary>
    public sealed class AIProviderException : AnalyticsException
    {
        public int StatusCode { get; }

        public AIProviderException(int statusCode, Exception? innerException = null)
            : base("The AI provider returned an error.", innerException)
        {
            StatusCode = statusCode;
        }
    }
}

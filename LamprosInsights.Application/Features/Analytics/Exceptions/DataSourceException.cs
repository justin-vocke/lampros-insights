namespace LamprosInsights.Application.Features.Analytics.Exceptions
{
    /// <summary>
    /// Thrown when the data source fails. The message is fixed; the vendor error number is safe to log.
    /// </summary>
    public sealed class DataSourceException : AnalyticsException
    {
        public int ProviderErrorNumber { get; }

        public DataSourceException(int providerErrorNumber, Exception? innerException = null)
            : base("The data source returned an error.", innerException)
        {
            ProviderErrorNumber = providerErrorNumber;
        }
    }
}

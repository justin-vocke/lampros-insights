using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;

namespace LamprosInsights.Infrastructure.Persistence.Health;

/// <summary>
/// Readiness probe: runs SELECT 1 over the read-only analytics connection with a short,
/// enforced timeout. Failures are logged as sanitized facts only (exception type and
/// SQL error number) and returned without the exception, so neither the connection
/// string nor vendor exception messages reach logs or responses.
/// </summary>
public sealed class SqlServerReadinessCheck : IHealthCheck
{
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    private readonly string? _connectionString;
    private readonly ILogger<SqlServerReadinessCheck> _logger;
    private readonly TimeSpan _timeout;

    public SqlServerReadinessCheck(
        IConfiguration configuration,
        ILogger<SqlServerReadinessCheck> logger)
        : this(configuration, logger, DefaultTimeout)
    {
    }

    internal SqlServerReadinessCheck(
        IConfiguration configuration,
        ILogger<SqlServerReadinessCheck> logger,
        TimeSpan timeout)
    {
        _connectionString = configuration.GetConnectionString(ConnectionStringNames.AnalyticsReadOnly);
        _logger = logger;
        _timeout = timeout;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_timeout);

        try
        {
            if (string.IsNullOrWhiteSpace(_connectionString))
            {
                throw new InvalidOperationException("Not configured.");
            }

            // Tighten timeouts on an in-memory copy only; the configured string is untouched.
            var seconds = Math.Max(1, (int)_timeout.TotalSeconds);
            var builder = new SqlConnectionStringBuilder(_connectionString)
            {
                ConnectTimeout = seconds,
                ConnectRetryCount = 0
            };

            // WaitAsync is a hard bound: SqlClient does not always honor cancellation
            // promptly (for example while a stopped host is being resolved or retried).
            // Task.Run keeps any synchronous work inside OpenAsync (e.g. name resolution) off this call path.
            var connectionString = builder.ConnectionString;
            await Task.Run(() => ProbeAsync(connectionString, seconds, timeoutCts.Token), CancellationToken.None)
                .WaitAsync(_timeout, cancellationToken);

            return HealthCheckResult.Healthy("Database reachable.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "Database readiness check failed. ExceptionType={ExceptionType} SqlErrorNumber={SqlErrorNumber} TimedOut={TimedOut}",
                ex.GetType().FullName,
                (ex as SqlException)?.Number,
                (ex is TimeoutException || timeoutCts.IsCancellationRequested) && !cancellationToken.IsCancellationRequested);

            // Deliberately no exception attached: the framework would log it with its message.
            return HealthCheckResult.Unhealthy("Database unavailable.");
        }
    }

    private static async Task ProbeAsync(string connectionString, int timeoutSeconds, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        command.CommandTimeout = timeoutSeconds;
        await command.ExecuteScalarAsync(cancellationToken);
    }
}

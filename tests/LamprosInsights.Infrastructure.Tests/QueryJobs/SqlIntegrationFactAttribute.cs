namespace LamprosInsights.Infrastructure.Tests.QueryJobs;

/// <summary>
/// Runs only when LAMPROS_SQL_INTEGRATION=1 (needs the Compose SQL Server with the app and reader principals).
/// Connection strings come from LAMPROS_TEST_APP_CONNECTION and LAMPROS_TEST_READER_CONNECTION;
/// LAMPROS_TEST_OWNER_CONNECTION is optional and only used to delete the rows the tests inserted.
/// </summary>
public sealed class SqlIntegrationFactAttribute : FactAttribute
{
    public SqlIntegrationFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LAMPROS_SQL_INTEGRATION") != "1")
        {
            Skip = "Set LAMPROS_SQL_INTEGRATION=1 plus LAMPROS_TEST_APP_CONNECTION and " +
                   "LAMPROS_TEST_READER_CONNECTION to run against a real SQL Server.";
        }
    }
}

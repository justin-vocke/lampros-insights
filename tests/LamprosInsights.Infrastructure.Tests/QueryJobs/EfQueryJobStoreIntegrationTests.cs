using LamprosInsights.Application.Features.QueryJobs;
using LamprosInsights.Domain.QueryJobs;
using LamprosInsights.Infrastructure.Persistence;
using LamprosInsights.Infrastructure.Persistence.QueryJobs;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace LamprosInsights.Infrastructure.Tests.QueryJobs;

/// <summary>
/// Opt-in tests against a real SQL Server (see <see cref="SqlIntegrationFactAttribute"/>).
/// The app principal cannot DELETE, so each test uses a fresh unique job id and leaves its row
/// behind unless LAMPROS_TEST_OWNER_CONNECTION is supplied, in which case rows inserted by this
/// class are deleted on dispose.
/// </summary>
public sealed class EfQueryJobStoreIntegrationTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private const int PermissionDenied = 229;

    private readonly List<Guid> _createdIds = [];

    private static string Required(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        Assert.False(string.IsNullOrWhiteSpace(value), $"{name} must be set.");
        return value!;
    }

    private static EfQueryJobStore NewStore()
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseSqlServer(Required("LAMPROS_TEST_APP_CONNECTION"))
            .Options;
        return new EfQueryJobStore(new AnalyticsDbContext(options), NullLogger<EfQueryJobStore>.Instance);
    }

    private async Task<(EfQueryJobStore Store, Guid Id)> CreateJobAsync()
    {
        var store = NewStore();
        var id = Guid.NewGuid();
        _createdIds.Add(id);
        await store.CreateAsync(QueryJob.Create(id, "integration test question", Now));
        return (store, id);
    }

    [SqlIntegrationFact]
    public async Task Create_Processing_Succeeded_PersistsEachStep()
    {
        var (store, id) = await CreateJobAsync();

        var pending = await NewStore().GetAsync(id);
        Assert.Equal(QueryJobStatus.Pending, pending!.Status);
        Assert.Equal("integration test question", pending.Question);

        Assert.Equal(QueryJobTransitionResult.Applied, await store.TryMarkProcessingAsync(id, Now.AddSeconds(1)));
        var processing = await NewStore().GetAsync(id);
        Assert.Equal(QueryJobStatus.Processing, processing!.Status);
        Assert.Equal(Now.AddSeconds(1), processing.StartedAtUtc);

        Assert.Equal(
            QueryJobTransitionResult.Applied,
            await store.TryMarkSucceededAsync(id, Now.AddSeconds(2), "SELECT 1", 7, 250));
        var done = await NewStore().GetAsync(id);
        Assert.Equal(QueryJobStatus.Succeeded, done!.Status);
        Assert.Equal("SELECT 1", done.GeneratedSql);
        Assert.Equal(7, done.RowCount);
        Assert.Equal(250, done.DurationMs);
        Assert.Equal(Now.AddSeconds(2), done.CompletedAtUtc);
        Assert.Null(done.ErrorCode);
    }

    [SqlIntegrationFact]
    public async Task Create_Failed_PersistsErrorCode()
    {
        var (store, id) = await CreateJobAsync();

        Assert.Equal(
            QueryJobTransitionResult.Applied,
            await store.TryMarkFailedAsync(id, Now.AddSeconds(1), QueryJobErrorCodes.QueryTimeout, "SELECT 1"));

        var job = await NewStore().GetAsync(id);
        Assert.Equal(QueryJobStatus.Failed, job!.Status);
        Assert.Equal(QueryJobErrorCodes.QueryTimeout, job.ErrorCode);
        Assert.Equal("SELECT 1", job.GeneratedSql);
    }

    [SqlIntegrationFact]
    public async Task LateMarkProcessing_AfterSucceeded_IsRejected_AndRowUnchanged()
    {
        var (store, id) = await CreateJobAsync();
        await store.TryMarkProcessingAsync(id, Now.AddSeconds(1));
        await store.TryMarkSucceededAsync(id, Now.AddSeconds(2), "SELECT 1", 1, 10);
        var before = await NewStore().GetAsync(id);

        var result = await store.TryMarkProcessingAsync(id, Now.AddSeconds(30));

        Assert.Equal(QueryJobTransitionResult.Rejected, result);
        var after = await NewStore().GetAsync(id);
        Assert.Equal(QueryJobStatus.Succeeded, after!.Status);
        Assert.Equal(before!.StartedAtUtc, after.StartedAtUtc);
        Assert.Equal(before.UpdatedAtUtc, after.UpdatedAtUtc);
    }

    [SqlIntegrationFact]
    public async Task ConcurrentSucceededAndFailed_ExactlyOneIsApplied()
    {
        var (store, id) = await CreateJobAsync();
        await store.TryMarkProcessingAsync(id, Now.AddSeconds(1));

        var succeeded = NewStore().TryMarkSucceededAsync(id, Now.AddSeconds(2), "SELECT 1", 1, 10);
        var failed = NewStore().TryMarkFailedAsync(id, Now.AddSeconds(2), QueryJobErrorCodes.InternalError, null);
        var results = await Task.WhenAll(succeeded, failed);

        Assert.Single(results, r => r == QueryJobTransitionResult.Applied);
        Assert.Single(results, r => r == QueryJobTransitionResult.Rejected);

        var job = await NewStore().GetAsync(id);
        Assert.Equal(
            results[0] == QueryJobTransitionResult.Applied ? QueryJobStatus.Succeeded : QueryJobStatus.Failed,
            job!.Status);
    }

    [SqlIntegrationFact]
    public async Task UnknownId_ReturnsNotFound_ForEveryTransition()
    {
        var store = NewStore();
        var id = Guid.NewGuid();

        Assert.Null(await store.GetAsync(id));
        Assert.Equal(QueryJobTransitionResult.NotFound, await store.TryMarkProcessingAsync(id, Now));
        Assert.Equal(QueryJobTransitionResult.NotFound, await store.TryMarkSucceededAsync(id, Now, "SELECT 1", 1, 1));
        Assert.Equal(QueryJobTransitionResult.NotFound, await store.TryMarkFailedAsync(id, Now, "internal_error", null));
    }

    [SqlIntegrationFact]
    public async Task ReaderPrincipal_CannotSelectQueryJobs()
    {
        await using var connection = new SqlConnection(Required("LAMPROS_TEST_READER_CONNECTION"));
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT TOP 1 Id FROM dbo.QueryJobs", connection);

        var ex = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteScalarAsync());

        Assert.Equal(PermissionDenied, ex.Number);
    }

    [SqlIntegrationFact]
    public async Task AppPrincipal_CannotDeleteQueryJobs_OrSelectBusinessTables()
    {
        var (_, id) = await CreateJobAsync();
        await using var connection = new SqlConnection(Required("LAMPROS_TEST_APP_CONNECTION"));
        await connection.OpenAsync();

        await using (var delete = new SqlCommand("DELETE FROM dbo.QueryJobs WHERE Id = @id", connection))
        {
            delete.Parameters.AddWithValue("@id", id);
            var ex = await Assert.ThrowsAsync<SqlException>(() => delete.ExecuteNonQueryAsync());
            Assert.Equal(PermissionDenied, ex.Number);
        }

        await using (var select = new SqlCommand("SELECT TOP 1 Id FROM dbo.Customers", connection))
        {
            var ex = await Assert.ThrowsAsync<SqlException>(() => select.ExecuteScalarAsync());
            Assert.Equal(PermissionDenied, ex.Number);
        }
    }

    public void Dispose()
    {
        var owner = Environment.GetEnvironmentVariable("LAMPROS_TEST_OWNER_CONNECTION");
        if (string.IsNullOrWhiteSpace(owner) || _createdIds.Count == 0)
        {
            return;
        }

        using var connection = new SqlConnection(owner);
        connection.Open();
        foreach (var id in _createdIds)
        {
            using var command = new SqlCommand("DELETE FROM dbo.QueryJobs WHERE Id = @id", connection);
            command.Parameters.AddWithValue("@id", id);
            command.ExecuteNonQuery();
        }
    }
}

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LamprosInsights.Infrastructure.Persistence;

/// <summary>
/// Used only by `dotnet ef`. Migrations need owner-level rights, so this reads
/// ConnectionStrings:DefaultConnection, while the running API uses the restricted
/// ConnectionStrings:JobStore.
/// Lookup order: the ConnectionStrings__DefaultConnection environment variable, then
/// LamprosInsights.Api/appsettings.Development.json, then appsettings.json. Files are read
/// with System.Text.Json so no configuration packages are needed; user secrets are not
/// supported for the same reason (they would require an extra package).
/// </summary>
public sealed class AnalyticsDbContextDesignTimeFactory : IDesignTimeDbContextFactory<AnalyticsDbContext>
{
    private const string ApiProjectName = "LamprosInsights.Api";
    private const string EnvironmentVariableName = "ConnectionStrings__DefaultConnection";

    public AnalyticsDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvironmentVariableName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            var apiDirectory = FindApiProjectDirectory();
            connectionString =
                ReadConnectionString(Path.Combine(apiDirectory, "appsettings.Development.json"))
                ?? ReadConnectionString(Path.Combine(apiDirectory, "appsettings.json"));
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection must be configured for EF Core design-time tools " +
                "(appsettings.Development.json in LamprosInsights.Api, or the " +
                $"{EnvironmentVariableName} environment variable).");
        }

        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new AnalyticsDbContext(options);
    }

    private static string? ReadConnectionString(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using var stream = File.OpenRead(path);
        using var document = JsonDocument.Parse(
            stream,
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

        if (document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("ConnectionStrings", out var section)
            && section.ValueKind == JsonValueKind.Object
            && section.TryGetProperty(ConnectionStringNames.DefaultConnection, out var value)
            && value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        return null;
    }

    private static string FindApiProjectDirectory()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, ApiProjectName);
                if (File.Exists(Path.Combine(candidate, "appsettings.json")))
                {
                    return candidate;
                }
            }
        }

        return Directory.GetCurrentDirectory();
    }
}

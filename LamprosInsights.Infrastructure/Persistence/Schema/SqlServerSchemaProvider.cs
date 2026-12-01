using System.Data;
using LamprosInsights.Application.Features.Analytics.Abstractions;
using LamprosInsights.Application.Features.Analytics.Exceptions;
using LamprosInsights.Application.Features.Analytics.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace LamprosInsights.Infrastructure.Persistence.Schema;

public class SqlServerSchemaProvider : ISchemaProvider
{
    private readonly string _connectionString;

    public SqlServerSchemaProvider(
        IConfiguration configuration)
    {
        _connectionString =
            configuration.GetConnectionString(ConnectionStringNames.AnalyticsReadOnly)
            ?? throw new InvalidOperationException(
                "Connection string 'ConnectionStrings:AnalyticsReadOnly' is not configured.");
    }

    public async Task<DatabaseSchema> GetSchemaAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                TABLE_SCHEMA,
                TABLE_NAME,
                COLUMN_NAME,
                DATA_TYPE
            FROM INFORMATION_SCHEMA.COLUMNS
            ORDER BY
                TABLE_NAME,
                ORDINAL_POSITION
            """;

        var schema = new DatabaseSchema();
        var tables = new Dictionary<(string Schema, string Name), TableSchema>();

        try
        {
            await using var connection =
                new SqlConnection(_connectionString);

            await connection.OpenAsync(cancellationToken);

            await using var command =
                new SqlCommand(sql, connection);

            await using var reader =
                await command.ExecuteReaderAsync(cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                var schemaName = reader.GetString(0);
                var tableName = reader.GetString(1);
                var columnName = reader.GetString(2);
                var dataType = reader.GetString(3);

                if (!tables.TryGetValue((schemaName, tableName), out var table))
                {
                    table = new TableSchema
                    {
                        SchemaName = schemaName,
                        Name = tableName
                    };
                    tables[(schemaName, tableName)] = table;
                    schema.Tables.Add(table);
                }

                table.Columns.Add(new ColumnSchema
                {
                    Name = columnName,
                    DataType = dataType
                });
            }
        }
        catch (SqlException ex) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("The schema request was cancelled.", ex, cancellationToken);
        }
        catch (SqlException ex)
        {
            throw new DataSourceException(ex.Number, ex);
        }

        return schema;
    }
}

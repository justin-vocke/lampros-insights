using System.Text;
using LamprosInsights.Application.Features.Analytics.Models;

namespace LamprosInsights.Application.Features.Analytics.Prompts;

public class AnalyticsPromptBuilder
{
    public string BuildSqlGenerationPrompt(
        DatabaseSchema schema,
        string userQuestion)
    {
        var schemaText = FormatSchema(schema);

        return $"""
            You are a senior SQL analytics assistant.

            Your task is to generate a valid SQL Server query.

            Rules:
            - ONLY generate SQL
            - DO NOT include markdown
            - DO NOT include explanations
            - ONLY generate SELECT statements, but don't allow SELECT * statements
            - NEVER generate UPDATE, DELETE, DROP, INSERT, or ALTER
            - Use TOP 100 unless explicitly requested otherwise
            - Use only tables and columns provided in the schema
            - Prefer readable aliases
            - Generate syntactically correct SQL Server syntax

            Database Schema:
            {schemaText}

            User Question:
            {userQuestion}

            Return ONLY the SQL query.
            """;
    }

    // Plain-text schema block. Table name only (no schema prefix); prompt text must stay stable.
    private static string FormatSchema(DatabaseSchema schema)
    {
        var sb = new StringBuilder();

        foreach (var table in schema.Tables)
        {
            sb.AppendLine($"Table: {table.Name}");

            foreach (var column in table.Columns)
            {
                sb.AppendLine($"- {column.Name} ({column.DataType})");
            }

            sb.AppendLine();
        }

        return sb.ToString();
    }
}

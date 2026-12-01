using LamprosInsights.Application.Features.Analytics.Models;
using LamprosInsights.Application.Features.Analytics.Prompts;

namespace LamprosInsights.Application.Tests.Features.Analytics;

public class AnalyticsPromptBuilderTests
{
    private readonly AnalyticsPromptBuilder _builder = new();

    private static TableSchema Table(string name, params (string Name, string Type)[] columns) => new()
    {
        SchemaName = "dbo",
        Name = name,
        Columns = columns.Select(c => new ColumnSchema { Name = c.Name, DataType = c.Type }).ToList()
    };

    private static DatabaseSchema SchemaOf(params TableSchema[] tables) => new() { Tables = tables.ToList() };

    [Fact]
    public void BuildSqlGenerationPrompt_IncludesSchemaAndQuestion()
    {
        var prompt = _builder.BuildSqlGenerationPrompt(
            SchemaOf(Table("Products", ("Id", "int"), ("Price", "decimal"))),
            "Which products cost more than 50?");

        Assert.Contains("Table: Products", prompt);
        Assert.Contains("- Price (decimal)", prompt);
        Assert.Contains("Which products cost more than 50?", prompt);
    }

    [Fact]
    public void BuildSqlGenerationPrompt_RestrictsOutputToReadOnlySqlServerSelects()
    {
        var prompt = _builder.BuildSqlGenerationPrompt(new DatabaseSchema(), "question");

        Assert.Contains("SQL Server", prompt);
        Assert.Contains("ONLY generate SELECT statements", prompt);
        Assert.Contains("NEVER generate UPDATE, DELETE, DROP, INSERT, or ALTER", prompt);
    }

    [Fact]
    public void BuildSqlGenerationPrompt_FormatsTablesAndColumnsAsPlainText()
    {
        var nl = Environment.NewLine;
        var schema = SchemaOf(
            Table("A", ("x", "int")),
            Table("B", ("y", "nvarchar"), ("z", "date")));

        var prompt = _builder.BuildSqlGenerationPrompt(schema, "question");

        var expected =
            $"Table: A{nl}- x (int){nl}{nl}" +
            $"Table: B{nl}- y (nvarchar){nl}- z (date){nl}{nl}";
        Assert.Contains("Database Schema:" + nl + expected, prompt);
    }

    [Fact]
    public void BuildSqlGenerationPrompt_EmptySchema_DoesNotThrow()
    {
        var prompt = _builder.BuildSqlGenerationPrompt(new DatabaseSchema(), "question");

        Assert.Contains("Database Schema:", prompt);
        Assert.Contains("question", prompt);
    }
}

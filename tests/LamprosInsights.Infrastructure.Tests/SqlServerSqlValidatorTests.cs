using LamprosInsights.Infrastructure.Persistence.SqlValidation;

namespace LamprosInsights.Infrastructure.Tests;

public class SqlServerSqlValidatorTests
{
    private readonly SqlServerSqlValidator _validator = new();

    [Theory]
    [InlineData("SELECT TOP 100 Name FROM Customers")]
    [InlineData("select Name from Customers")]
    [InlineData("   SELECT Name FROM Customers   ")]
    [InlineData("SELECT c.Name, COUNT(o.Id) AS OrderCount FROM Customers c JOIN Orders o ON o.CustomerId = c.Id GROUP BY c.Name")]
    public void Validate_ReadOnlySelect_IsValid(string sql)
    {
        var result = _validator.Validate(sql);

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EmptySql_IsInvalid(string? sql)
    {
        var result = _validator.Validate(sql!);

        Assert.False(result.IsValid);
        Assert.Single(result.Errors);
    }

    [Theory]
    [InlineData("WITH x AS (SELECT 1 AS n) SELECT n FROM x")]
    // ScriptDom parses this as a statement, so the interim string rule rejects it.
    [InlineData("SHOW TABLES")]
    public void Validate_NotStartingWithSelect_IsInvalid(string sql)
    {
        var result = _validator.Validate(sql);

        Assert.Contains("SQL must begin with SELECT statement", result.Errors);
    }

    [Theory]
    [InlineData("DROP TABLE Customers", "DROP")]
    [InlineData("DELETE FROM Customers", "DELETE")]
    [InlineData("UPDATE Customers SET Name = 'x'", "UPDATE")]
    [InlineData("INSERT INTO Customers (Name) VALUES ('x')", "INSERT")]
    [InlineData("ALTER TABLE Customers ADD Foo int", "ALTER")]
    [InlineData("TRUNCATE TABLE Customers", "TRUNCATE")]
    [InlineData("EXEC sp_who", "EXEC")]
    public void Validate_WriteOrExecStatement_IsInvalid(string sql, string keyword)
    {
        var result = _validator.Validate(sql);

        Assert.False(result.IsValid);
        Assert.Contains($"SQL cannot contain {keyword}", result.Errors);
    }

    [Fact]
    public void Validate_SelectFollowedByWriteStatement_IsInvalid()
    {
        var result = _validator.Validate("SELECT 1; DROP TABLE Customers");

        Assert.False(result.IsValid);
        Assert.Contains("Only a single SQL statement is allowed.", result.Errors);
    }

    [Theory]
    [InlineData("SELECT Name FROM Customers -- comment")]
    [InlineData("SELECT Name /* comment */ FROM Customers")]
    public void Validate_Comments_AreInvalid(string sql)
    {
        var result = _validator.Validate(sql);

        Assert.Contains("SQL comments are not allowed", result.Errors);
    }

    [Theory]
    [InlineData("SELEC Name FROM Customers")]
    [InlineData("SELECT Name FROM")]
    [InlineData("SELECT Name FROM [Customers")]
    [InlineData("SELECT 'abc FROM Customers")]
    [InlineData("SELECT (1 FROM Customers")]
    public void Validate_SyntaxError_IsInvalid(string sql)
    {
        var result = _validator.Validate(sql);

        Assert.False(result.IsValid);
        Assert.All(result.Errors, e => Assert.StartsWith("The generated SQL has a syntax error at line", e));
        Assert.Contains("column", result.Errors[0]);
    }

    [Fact]
    public void Validate_ManySyntaxErrors_AreCapped()
    {
        var result = _validator.Validate("SELECT FROM WHERE GROUP HAVING ORDER BY ) ) ) ) )");

        Assert.False(result.IsValid);
        Assert.True(result.Errors.Count <= 4);
    }

    [Theory]
    [InlineData("SELECT 1; SELECT 2")]
    [InlineData("SELECT 1\nGO\nSELECT 2")]
    public void Validate_MultipleStatementsOrBatches_IsInvalid(string sql)
    {
        var result = _validator.Validate(sql);

        Assert.False(result.IsValid);
        Assert.Contains("Only a single SQL statement is allowed.", result.Errors);
    }

    [Fact]
    public void Validate_OnlySemicolon_IsInvalid()
    {
        var result = _validator.Validate(";");

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validate_TrailingSemicolon_IsValid()
    {
        var result = _validator.Validate("SELECT Name FROM Customers;");

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public void Validate_MarkdownWrappedSql_IsInvalid()
    {
        var result = _validator.Validate("```sql\nSELECT 1\n```");

        Assert.False(result.IsValid);
    }

    // Known limitation of the interim string rules; to be fixed by the AST policy in LAM-66.

    [Fact(Skip = "Known limitation: keyword matching rejects identifiers like UpdatedAt. Fix in LAM-66.")]
    public void Validate_IdentifierContainingKeyword_IsValid()
    {
        var result = _validator.Validate("SELECT UpdatedAt FROM Orders");

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }
}

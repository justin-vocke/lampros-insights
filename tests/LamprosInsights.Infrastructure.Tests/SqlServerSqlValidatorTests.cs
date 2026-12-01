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
    [InlineData("SELECT UpdatedAt FROM Orders")]
    [InlineData("SELECT IsDeleted FROM Orders")]
    [InlineData("SELECT 'Execute plan' AS Note")]
    [InlineData("SELECT 'DROP TABLE x' AS Text")]
    [InlineData("WITH x AS (SELECT 1 AS n) SELECT n FROM x")]
    [InlineData("SELECT Name FROM Customers UNION SELECT Name FROM Regions")]
    [InlineData("SELECT Name FROM Customers WHERE Id IN (SELECT CustomerId FROM Orders)")]
    [InlineData("SELECT Name FROM Customers -- comment")]
    [InlineData("SELECT Name /* comment */ FROM Customers")]
    [InlineData("SELECT 1 -- ; DROP TABLE x")]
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
    [InlineData("INSERT INTO Customers (Name) VALUES ('x')")]
    [InlineData("UPDATE Customers SET Name = 'x'")]
    [InlineData("DELETE FROM Customers")]
    [InlineData("MERGE Customers AS t USING Regions AS s ON t.Id = s.Id WHEN MATCHED THEN DELETE;")]
    [InlineData("DROP TABLE Customers")]
    [InlineData("ALTER TABLE Customers ADD Foo int")]
    [InlineData("TRUNCATE TABLE Customers")]
    [InlineData("CREATE TABLE Foo (Id int)")]
    [InlineData("CREATE VIEW v AS SELECT 1 AS n")]
    [InlineData("EXEC sp_who")]
    [InlineData("EXECUTE sp_who")]
    [InlineData("sp_who")]
    [InlineData("SHOW TABLES")]
    [InlineData("DECLARE @x INT")]
    [InlineData("SET NOCOUNT ON")]
    [InlineData("WAITFOR DELAY '00:00:05'")]
    [InlineData("GRANT SELECT ON Customers TO public")]
    [InlineData("BACKUP DATABASE LamprosInsightsDb TO DISK = 'x.bak'")]
    [InlineData("USE master")]
    [InlineData("WITH x AS (SELECT Id FROM Customers) DELETE FROM Customers WHERE Id IN (SELECT Id FROM x)")]
    public void Validate_NonSelectStatement_IsInvalid(string sql)
    {
        var result = _validator.Validate(sql);

        Assert.False(result.IsValid);
        Assert.Contains("Only SELECT queries are allowed.", result.Errors);
    }

    [Theory]
    [InlineData("SELECT * INTO NewTable FROM Orders")]
    [InlineData("SELECT Id INTO #tmp FROM Orders")]
    public void Validate_SelectInto_IsInvalid(string sql)
    {
        var result = _validator.Validate(sql);

        Assert.False(result.IsValid);
        Assert.Contains("SELECT ... INTO is not allowed because it creates a table.", result.Errors);
    }

    [Theory]
    [InlineData("SELECT * FROM OPENROWSET('SQLNCLI', 'Server=x;Trusted_Connection=yes;', 'SELECT 1')")]
    [InlineData("SELECT * FROM OPENROWSET(BULK 'C:\\data.csv', SINGLE_CLOB) AS t")]
    [InlineData("SELECT * FROM OPENDATASOURCE('SQLNCLI', 'Data Source=x;Integrated Security=SSPI').db.dbo.t")]
    [InlineData("SELECT * FROM OPENQUERY(Srv, 'SELECT 1')")]
    [InlineData("SELECT * FROM Orders WHERE Id IN (SELECT Id FROM OPENQUERY(Srv, 'SELECT 1 AS Id'))")]
    public void Validate_ExternalDataAccess_IsInvalid(string sql)
    {
        var result = _validator.Validate(sql);

        Assert.False(result.IsValid);
        Assert.Contains("Access to external data sources is not allowed.", result.Errors);
    }

    [Fact]
    public void Validate_LinkedServerName_IsInvalid()
    {
        var result = _validator.Validate("SELECT * FROM Srv.LamprosInsightsDb.dbo.Orders");

        Assert.False(result.IsValid);
        Assert.Contains("Linked-server references are not allowed.", result.Errors);
    }

    [Fact]
    public void Validate_RepeatedExternalAccess_ReportsErrorOnce()
    {
        var result = _validator.Validate("SELECT * FROM OPENQUERY(A, 'SELECT 1') UNION SELECT * FROM OPENQUERY(B, 'SELECT 1')");

        Assert.Single(result.Errors);
    }

    [Fact]
    public void Validate_CommentCannotHideSecondStatement_IsInvalid()
    {
        var result = _validator.Validate("SELECT 1 /* x */; DROP TABLE x");

        Assert.False(result.IsValid);
        Assert.Contains("Only a single SQL statement is allowed.", result.Errors);
    }

    [Fact]
    public void Validate_SelectFollowedByWriteStatement_IsInvalid()
    {
        var result = _validator.Validate("SELECT 1; DROP TABLE Customers");

        Assert.False(result.IsValid);
        Assert.Contains("Only a single SQL statement is allowed.", result.Errors);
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
}

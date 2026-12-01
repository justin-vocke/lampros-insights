using LamprosInsights.Application.Features.Analytics.Models;
using LamprosInsights.Infrastructure.Persistence.SqlValidation;

namespace LamprosInsights.Infrastructure.Tests;

public class SqlServerSqlValidatorTests
{
    private readonly SqlServerSqlValidator _validator = new();

    private static DatabaseSchema Schema => TestSchema.Create();

    private static class TestSchema
    {
        public static DatabaseSchema Create() => new()
        {
            Tables =
            [
                Table("Customers", "Id", "Name", "RegionId"),
                Table("Orders", "Id", "CustomerId", "Total", "OrderDate", "UpdatedAt", "IsDeleted"),
                Table("OrderItems", "Id", "OrderId", "ProductId", "Quantity"),
                Table("Regions", "Id", "Name"),
                Table("Products", "Id", "Name", "Price")
            ]
        };

        private static TableSchema Table(string name, params string[] columns) => new()
        {
            SchemaName = "dbo",
            Name = name,
            Columns = columns.Select(c => new ColumnSchema { Name = c, DataType = "int" }).ToList()
        };
    }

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
        var result = _validator.Validate(sql, Schema);

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EmptySql_IsInvalid(string? sql)
    {
        var result = _validator.Validate(sql!, Schema);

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
        var result = _validator.Validate(sql, Schema);

        Assert.False(result.IsValid);
        Assert.Contains("Only SELECT queries are allowed.", result.Errors);
    }

    [Theory]
    [InlineData("SELECT * INTO NewTable FROM Orders")]
    [InlineData("SELECT Id INTO #tmp FROM Orders")]
    public void Validate_SelectInto_IsInvalid(string sql)
    {
        var result = _validator.Validate(sql, Schema);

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
        var result = _validator.Validate(sql, Schema);

        Assert.False(result.IsValid);
        Assert.Contains("Access to external data sources is not allowed.", result.Errors);
    }

    [Fact]
    public void Validate_LinkedServerName_IsInvalid()
    {
        var result = _validator.Validate("SELECT * FROM Srv.LamprosInsightsDb.dbo.Orders", Schema);

        Assert.False(result.IsValid);
        Assert.Contains("Linked-server references are not allowed.", result.Errors);
    }

    [Fact]
    public void Validate_RepeatedExternalAccess_ReportsErrorOnce()
    {
        var result = _validator.Validate("SELECT * FROM OPENQUERY(A, 'SELECT 1') UNION SELECT * FROM OPENQUERY(B, 'SELECT 1')", Schema);

        Assert.Single(result.Errors);
    }

    [Fact]
    public void Validate_CommentCannotHideSecondStatement_IsInvalid()
    {
        var result = _validator.Validate("SELECT 1 /* x */; DROP TABLE x", Schema);

        Assert.False(result.IsValid);
        Assert.Contains("Only a single SQL statement is allowed.", result.Errors);
    }

    [Fact]
    public void Validate_SelectFollowedByWriteStatement_IsInvalid()
    {
        var result = _validator.Validate("SELECT 1; DROP TABLE Customers", Schema);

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
        var result = _validator.Validate(sql, Schema);

        Assert.False(result.IsValid);
        Assert.All(result.Errors, e => Assert.StartsWith("The generated SQL has a syntax error at line", e));
        Assert.Contains("column", result.Errors[0]);
    }

    [Fact]
    public void Validate_ManySyntaxErrors_AreCapped()
    {
        var result = _validator.Validate("SELECT FROM WHERE GROUP HAVING ORDER BY ) ) ) ) )", Schema);

        Assert.False(result.IsValid);
        Assert.True(result.Errors.Count <= 4);
    }

    [Theory]
    [InlineData("SELECT 1; SELECT 2")]
    [InlineData("SELECT 1\nGO\nSELECT 2")]
    public void Validate_MultipleStatementsOrBatches_IsInvalid(string sql)
    {
        var result = _validator.Validate(sql, Schema);

        Assert.False(result.IsValid);
        Assert.Contains("Only a single SQL statement is allowed.", result.Errors);
    }

    [Fact]
    public void Validate_OnlySemicolon_IsInvalid()
    {
        var result = _validator.Validate(";", Schema);

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validate_TrailingSemicolon_IsValid()
    {
        var result = _validator.Validate("SELECT Name FROM Customers;", Schema);

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public void Validate_MarkdownWrappedSql_IsInvalid()
    {
        var result = _validator.Validate("```sql\nSELECT 1\n```", Schema);

        Assert.False(result.IsValid);
    }

    [Theory]
    [InlineData("SELECT Name FROM dbo.Customers")]
    [InlineData("SELECT c.Name FROM Customers AS c")]
    [InlineData("SELECT c.Name, SUM(o.Total) AS Revenue FROM Customers c JOIN Orders o ON o.CustomerId = c.Id GROUP BY c.Name ORDER BY Revenue DESC")]
    [InlineData("SELECT COUNT(*) AS Cnt FROM Orders ORDER BY Cnt")]
    [InlineData("WITH recent AS (SELECT Id, Total FROM Orders) SELECT Total FROM recent")]
    [InlineData("SELECT DATEADD(day, 1, OrderDate) FROM Orders")]
    [InlineData("SELECT value FROM STRING_SPLIT('a,b', ',')")]
    // Unqualified columns are only checked in single-table queries, so this made-up column is
    // left for SQL Server to reject (by design: never reject when resolution is uncertain).
    [InlineData("SELECT Nmae FROM Customers c JOIN Orders o ON o.CustomerId = c.Id")]
    [InlineData("SELECT name FROM customers")]
    public void Validate_SchemaAwareValidQueries_AreValid(string sql)
    {
        var result = _validator.Validate(sql, Schema);

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Theory]
    [InlineData("SELECT * FROM sys.objects", "Unknown table 'sys.objects'.")]
    [InlineData("SELECT * FROM INFORMATION_SCHEMA.TABLES", "Unknown table 'INFORMATION_SCHEMA.TABLES'.")]
    [InlineData("SELECT * FROM master.sys.databases", "Cross-database references are not allowed.")]
    [InlineData("SELECT * FROM OtherDb.dbo.Orders", "Cross-database references are not allowed.")]
    [InlineData("SELECT * FROM #tmp", "Unknown table '#tmp'.")]
    [InlineData("SELECT * FROM Ordrs", "Unknown table 'Ordrs'.")]
    [InlineData("SELECT * FROM sales.Orders", "Unknown table 'sales.Orders'.")]
    [InlineData("SELECT dbo.fnX(Total) FROM Orders", "Only built-in functions are allowed.")]
    [InlineData("SELECT * FROM dbo.tvf()", "Only built-in functions are allowed.")]
    [InlineData("SELECT NEXT VALUE FOR dbo.Seq", "Sequence functions are not allowed.")]
    [InlineData("SELECT Name FROM Customers WITH (NOLOCK)", "Table and query hints are not allowed.")]
    [InlineData("SELECT Name FROM Customers OPTION (MAXDOP 1)", "Table and query hints are not allowed.")]
    [InlineData("SELECT o.Totl FROM Orders o", "Unknown column 'o.Totl'.")]
    [InlineData("SELECT Nmae FROM Customers", "Unknown column 'Nmae'.")]
    public void Validate_SchemaAwareViolations_AreInvalid(string sql, string expectedError)
    {
        var result = _validator.Validate(sql, Schema);

        Assert.False(result.IsValid);
        Assert.Contains(expectedError, result.Errors);
    }

    [Fact]
    public void Validate_RepeatedUnknownTable_ReportsErrorOnce()
    {
        var result = _validator.Validate("SELECT a.Id FROM Ordrs a JOIN Ordrs b ON a.Id = b.Id", Schema);

        Assert.Single(result.Errors, "Unknown table 'Ordrs'.");
    }

    [Fact]
    public void Validate_ManyUnknownTables_AreCapped()
    {
        var result = _validator.Validate(
            "SELECT 1 FROM T1 JOIN T2 ON 1=1 JOIN T3 ON 1=1 JOIN T4 ON 1=1 JOIN T5 ON 1=1 JOIN T6 ON 1=1 JOIN T7 ON 1=1",
            Schema);

        Assert.False(result.IsValid);
        Assert.Equal(5, result.Errors.Count);
    }

    [Fact]
    public void Validate_WriteStatementOnUnknownTable_ReportsOnlyReadOnlyError()
    {
        var result = _validator.Validate("DELETE FROM Ordrs", Schema);

        Assert.Equal(["Only SELECT queries are allowed."], result.Errors);
    }

    [Fact]
    public void Validate_NullSchema_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => _validator.Validate("SELECT 1", null!));
    }
}

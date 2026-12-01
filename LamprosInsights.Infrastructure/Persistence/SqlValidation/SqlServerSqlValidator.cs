using LamprosInsights.Application.Features.Analytics.Dtos;
using LamprosInsights.Application.Features.Analytics.Validation;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace LamprosInsights.Infrastructure.Persistence.SqlValidation;

/// <summary>
/// Validates AI-generated SQL for SQL Server. The SQL is parsed with the official
/// T-SQL parser (ScriptDom, SQL Server 2022 grammar) and rejected on syntax errors
/// or when it is not exactly one statement in one batch. The remaining string rules
/// are interim and will be replaced by an AST-based policy (LAM-66).
/// </summary>
public sealed class SqlServerSqlValidator : ISqlValidator
{
    private const int MaxReportedSyntaxErrors = 3;

    private delegate string? SqlRule(string sql);

    private static readonly string[] Forbidden =
    {
        "DROP", "DELETE", "UPDATE", "INSERT", "ALTER", "TRUNCATE", "EXEC", "EXECUTE"
    };

    // Interim string rules, retained unchanged until LAM-66 replaces them with an AST allow-list.
    private readonly List<SqlRule> _rules;

    public SqlServerSqlValidator()
    {
        _rules = new List<SqlRule>
        {
            MustStartWithSelect,
            MustNotContainForbiddenKeywords,
            MustNotContainComments
        };
    }

    public SqlValidationResult Validate(string sql)
    {
        var result = new SqlValidationResult();

        if (string.IsNullOrWhiteSpace(sql))
        {
            result.Errors.Add("The resulting SQL is invalid. Please try a new request");
            return result;
        }

        // A new parser per call: parser instances are not shared across requests.
        var parser = new TSql160Parser(initialQuotedIdentifiers: true);
        TSqlFragment fragment;
        IList<ParseError> errors;
        using (var reader = new StringReader(sql))
        {
            fragment = parser.Parse(reader, out errors);
        }

        if (errors.Count > 0)
        {
            foreach (var error in errors.Take(MaxReportedSyntaxErrors))
            {
                result.Errors.Add(
                    $"The generated SQL has a syntax error at line {error.Line}, column {error.Column}: {error.Message}");
            }

            if (errors.Count > MaxReportedSyntaxErrors)
            {
                result.Errors.Add($"...and {errors.Count - MaxReportedSyntaxErrors} more syntax errors.");
            }

            return result;
        }

        if (fragment is not TSqlScript script
            || script.Batches.Count != 1
            || script.Batches[0].Statements.Count != 1)
        {
            result.Errors.Add("Only a single SQL statement is allowed.");
            return result;
        }

        var normalized = NormalizeSql(sql);

        foreach (var rule in _rules)
        {
            var error = rule(normalized);
            if (error != null)
                result.Errors.Add(error);
        }

        return result;
    }

    private static string NormalizeSql(string sql)
        => sql.Trim().ToUpperInvariant();

    private static string? MustStartWithSelect(string sql)
    {
        return sql.StartsWith("SELECT")
            ? null
            : "SQL must begin with SELECT statement";
    }

    private static string? MustNotContainForbiddenKeywords(string sql)
    {
        foreach (var keyword in Forbidden)
        {
            //TODO: Want a more robust check that doesn't use Contains, as this could become a false positive based on
            //incoming SQL.
            if (sql.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                return $"SQL cannot contain {keyword}";
        }

        return null;
    }

    private static string? MustNotContainComments(string sql)
    {
        if (sql.Contains("--") || sql.Contains("/*") || sql.Contains("*/"))
            return "SQL comments are not allowed";

        return null;
    }
}

using LamprosInsights.Application.Features.Analytics.Dtos;
using LamprosInsights.Application.Features.Analytics.Models;
using LamprosInsights.Application.Features.Analytics.Validation;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace LamprosInsights.Infrastructure.Persistence.SqlValidation;

/// <summary>
/// Validates AI-generated SQL for SQL Server. The SQL is parsed with the official
/// T-SQL parser (ScriptDom, SQL Server 2022 grammar), then rejected on syntax errors,
/// when it is not exactly one statement in one batch, or when it violates the read-only
/// policy (<see cref="SqlServerReadOnlyPolicy"/>). If the read-only policy passes, the schema-aware
/// reference policy (<see cref="SqlServerReferencePolicy"/>) checks referenced tables, functions,
/// hints and (where certain) columns against the supplied <see cref="DatabaseSchema"/>.
/// Comments are allowed because the parser treats them as trivia.
/// </summary>
public sealed class SqlServerSqlValidator : ISqlValidator
{
    private const int MaxReportedSyntaxErrors = 3;

    public SqlValidationResult Validate(string sql, DatabaseSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);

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

        var statement = script.Batches[0].Statements[0];

        var readOnlyErrors = SqlServerReadOnlyPolicy.Evaluate(statement);
        if (readOnlyErrors.Count > 0)
        {
            result.Errors.AddRange(readOnlyErrors);
            return result;
        }

        // The read-only policy only passes SelectStatement.
        result.Errors.AddRange(SqlServerReferencePolicy.Evaluate((SelectStatement)statement, schema));

        return result;
    }
}

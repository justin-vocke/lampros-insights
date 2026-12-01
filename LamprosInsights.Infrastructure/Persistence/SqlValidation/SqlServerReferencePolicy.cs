using LamprosInsights.Application.Features.Analytics.Models;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace LamprosInsights.Infrastructure.Persistence.SqlValidation;

/// <summary>
/// Schema-aware policy applied to a parsed SELECT after the read-only policy passed.
/// The AI may only reference objects it was shown: tables from the supplied
/// <see cref="DatabaseSchema"/> (and CTEs defined in the statement), built-in functions,
/// no cross-database names, no sequences, no table or query hints. Columns are checked
/// only where resolution is certain; anything uncertain is left to SQL Server (and to
/// database permissions, ADR 0002). Identifier matching is case-insensitive, which
/// assumes a case-insensitive database collation. Messages may name identifiers taken
/// from the generated SQL (the user already sees that SQL), are deduplicated and capped.
/// </summary>
internal sealed class SqlServerReferencePolicy : TSqlFragmentVisitor
{
    internal const string CrossDatabaseNotAllowed = "Cross-database references are not allowed.";
    internal const string OnlyBuiltInFunctions = "Only built-in functions are allowed.";
    internal const string SequenceNotAllowed = "Sequence functions are not allowed.";
    internal const string HintsNotAllowed = "Table and query hints are not allowed.";
    internal const int MaxErrors = 5;

    private static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;

    // Functions whose first argument is a datepart keyword that ScriptDom parses as a column reference.
    private static readonly HashSet<string> DatePartFunctions = new(Comparer)
    {
        "DATEADD", "DATEDIFF", "DATEDIFF_BIG", "DATEPART", "DATENAME", "DATETRUNC", "DATE_BUCKET"
    };

    private readonly DatabaseSchema _schema;
    private readonly List<string> _errors = new();

    // Collected during the visit, used by the column pass.
    private readonly HashSet<string> _cteNames = new(Comparer);
    private readonly Dictionary<string, TableSchema?> _aliasMap = new(Comparer);
    private readonly HashSet<string> _ambiguousKeys = new(Comparer);
    private readonly List<ColumnReferenceExpression> _columnRefs = new();
    private readonly HashSet<ColumnReferenceExpression> _skippedColumnRefs = new();
    private readonly HashSet<string> _selectAliases = new(Comparer);
    private readonly List<TableSchema> _matchedTables = new();
    private int _querySpecificationCount;
    private bool _hasComplexShape;

    private SqlServerReferencePolicy(DatabaseSchema schema)
    {
        _schema = schema;
    }

    internal static IReadOnlyList<string> Evaluate(SelectStatement statement, DatabaseSchema schema)
    {
        var policy = new SqlServerReferencePolicy(schema);

        var ctes = statement.WithCtesAndXmlNamespaces?.CommonTableExpressions;
        if (ctes != null)
        {
            foreach (var cte in ctes)
            {
                policy._cteNames.Add(cte.ExpressionName.Value);
            }

            if (ctes.Count > 0)
                policy._hasComplexShape = true;
        }

        if (statement.OptimizerHints is { Count: > 0 })
            policy.Add(HintsNotAllowed);

        // Table pass (visitor callbacks), then the column pass once the alias map is complete.
        statement.Accept(policy);
        policy.CheckColumns();

        return policy._errors;
    }

    private void Add(string error)
    {
        if (_errors.Count >= MaxErrors || _errors.Contains(error))
            return;

        _errors.Add(error);
    }

    // ---- Table pass -------------------------------------------------------------------

    public override void Visit(NamedTableReference node)
    {
        var name = node.SchemaObject;
        var alias = node.Alias?.Value;
        TableSchema? matched = null;

        if (name.DatabaseIdentifier != null)
        {
            // Server-qualified names are reported by SqlServerReadOnlyPolicy.
            if (name.ServerIdentifier == null)
                Add(CrossDatabaseNotAllowed);
            _hasComplexShape = true;
        }
        else if (name.SchemaIdentifier == null && _cteNames.Contains(name.BaseIdentifier.Value))
        {
            // CTE reference.
        }
        else
        {
            matched = FindTable(name);
            if (matched == null)
            {
                Add($"Unknown table '{DisplayName(name)}'.");
                _hasComplexShape = true;
            }
            else
            {
                _matchedTables.Add(matched);
            }
        }

        if (node.TableHints.Count > 0)
            Add(HintsNotAllowed);

        RegisterAlias(alias ?? name.BaseIdentifier.Value, matched);
    }

    public override void Visit(SchemaObjectFunctionTableReference node)
    {
        Add(OnlyBuiltInFunctions);
        MarkComplexSource(node.Alias?.Value);
    }

    public override void Visit(QueryDerivedTable node) => MarkComplexSource(node.Alias?.Value);

    public override void Visit(InlineDerivedTable node) => MarkComplexSource(node.Alias?.Value);

    public override void Visit(GlobalFunctionTableReference node) => MarkComplexSource(node.Alias?.Value);

    public override void Visit(BuiltInFunctionTableReference node) => MarkComplexSource(node.Alias?.Value);

    public override void Visit(OpenJsonTableReference node) => MarkComplexSource(node.Alias?.Value);

    public override void Visit(VariableTableReference node) => MarkComplexSource(node.Alias?.Value);

    public override void Visit(PivotedTableReference node) => MarkComplexSource(node.Alias?.Value);

    public override void Visit(UnpivotedTableReference node) => MarkComplexSource(node.Alias?.Value);

    public override void Visit(FunctionCall node)
    {
        if (node.CallTarget != null)
            Add(OnlyBuiltInFunctions);

        if (DatePartFunctions.Contains(node.FunctionName.Value)
            && node.Parameters.Count > 0
            && node.Parameters[0] is ColumnReferenceExpression datePart)
        {
            _skippedColumnRefs.Add(datePart);
        }
    }

    public override void Visit(NextValueForExpression node) => Add(SequenceNotAllowed);

    public override void Visit(QuerySpecification node) => _querySpecificationCount++;

    public override void Visit(BinaryQueryExpression node) => _hasComplexShape = true;

    public override void Visit(ScalarSubquery node) => _hasComplexShape = true;

    public override void Visit(SelectScalarExpression node)
    {
        if (node.ColumnName?.Value is { } columnAlias)
            _selectAliases.Add(columnAlias);
    }

    public override void Visit(ColumnReferenceExpression node) => _columnRefs.Add(node);

    private TableSchema? FindTable(SchemaObjectName name)
    {
        var baseName = name.BaseIdentifier.Value;
        var schemaName = name.SchemaIdentifier?.Value;

        foreach (var table in _schema.Tables)
        {
            if (Comparer.Equals(table.Name, baseName)
                && (schemaName == null || Comparer.Equals(table.SchemaName, schemaName)))
            {
                return table;
            }
        }

        return null;
    }

    private static string DisplayName(SchemaObjectName name)
        => name.SchemaIdentifier == null
            ? name.BaseIdentifier.Value
            : $"{name.SchemaIdentifier.Value}.{name.BaseIdentifier.Value}";

    private void MarkComplexSource(string? alias)
    {
        _hasComplexShape = true;
        if (alias != null)
            RegisterAlias(alias, null);
    }

    private void RegisterAlias(string key, TableSchema? target)
    {
        if (_aliasMap.TryGetValue(key, out var existing))
        {
            if (!ReferenceEquals(existing, target))
                _ambiguousKeys.Add(key);
        }
        else
        {
            _aliasMap[key] = target;
        }
    }

    // ---- Column pass ------------------------------------------------------------------
    // Conservative by design: a column is rejected only when the table it belongs to is
    // certain. Qualified references resolve through a non-ambiguous alias/table name that
    // maps to exactly one schema table. Unqualified references are checked only when the
    // whole statement has a single table source. Everything else is skipped.

    private void CheckColumns()
    {
        var singleTable = SingleTableOrNull();

        foreach (var column in _columnRefs)
        {
            if (column.ColumnType != ColumnType.Regular || _skippedColumnRefs.Contains(column))
                continue;

            var parts = column.MultiPartIdentifier?.Identifiers;
            if (parts == null || parts.Count == 0)
                continue;

            var columnName = parts[^1].Value;
            if (columnName.StartsWith('$'))
                continue;

            if (parts.Count >= 2)
                CheckQualifiedColumn(parts[^2].Value, columnName);
            else if (singleTable != null)
                CheckUnqualifiedColumn(singleTable, columnName);
        }
    }

    private void CheckQualifiedColumn(string qualifier, string columnName)
    {
        if (_ambiguousKeys.Contains(qualifier)
            || !_aliasMap.TryGetValue(qualifier, out var table)
            || table == null)
        {
            return;
        }

        if (!HasColumn(table, columnName))
            Add($"Unknown column '{qualifier}.{columnName}'.");
    }

    private void CheckUnqualifiedColumn(TableSchema table, string columnName)
    {
        if (!HasColumn(table, columnName) && !_selectAliases.Contains(columnName))
            Add($"Unknown column '{columnName}'.");
    }

    private TableSchema? SingleTableOrNull()
    {
        if (_hasComplexShape || _querySpecificationCount != 1 || _matchedTables.Count != 1)
            return null;

        return _matchedTables[0];
    }

    private static bool HasColumn(TableSchema table, string columnName)
        => table.Columns.Any(c => Comparer.Equals(c.Name, columnName));
}

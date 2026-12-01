using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace LamprosInsights.Infrastructure.Persistence.SqlValidation;

/// <summary>
/// Read-only policy applied to the single parsed statement of AI-generated SQL.
/// Statement level: allow-list (only <see cref="SelectStatement"/>, which covers CTEs and
/// set operations). Inside the SELECT: a targeted deny-list of constructs that create tables,
/// reach external data, or cross linked servers. Messages are fixed text and never echo SQL.
/// Database permissions (ADR 0002) remain the final defense for anything not listed here.
/// </summary>
internal sealed class SqlServerReadOnlyPolicy : TSqlFragmentVisitor
{
    internal const string OnlySelectAllowed = "Only SELECT queries are allowed.";
    internal const string SelectIntoNotAllowed = "SELECT ... INTO is not allowed because it creates a table.";
    internal const string ExternalDataNotAllowed = "Access to external data sources is not allowed.";
    internal const string LinkedServerNotAllowed = "Linked-server references are not allowed.";

    // Insertion-ordered, deduplicated.
    private readonly List<string> _errors = new();

    private SqlServerReadOnlyPolicy()
    {
    }

    internal static IReadOnlyList<string> Evaluate(TSqlStatement statement)
    {
        if (statement is not SelectStatement select)
            return new[] { OnlySelectAllowed };

        var policy = new SqlServerReadOnlyPolicy();

        if (select.Into != null)
            policy.Add(SelectIntoNotAllowed);

        select.Accept(policy);
        return policy._errors;
    }

    private void Add(string error)
    {
        if (!_errors.Contains(error))
            _errors.Add(error);
    }

    public override void Visit(OpenRowsetTableReference node) => Add(ExternalDataNotAllowed);

    public override void Visit(BulkOpenRowset node) => Add(ExternalDataNotAllowed);

    public override void Visit(OpenRowsetCosmos node) => Add(ExternalDataNotAllowed);

    public override void Visit(InternalOpenRowset node) => Add(ExternalDataNotAllowed);

    public override void Visit(AdHocTableReference node) => Add(ExternalDataNotAllowed);

    public override void Visit(AdHocDataSource node) => Add(ExternalDataNotAllowed);

    public override void Visit(OpenQueryTableReference node) => Add(ExternalDataNotAllowed);

    public override void Visit(SchemaObjectName node)
    {
        if (node.ServerIdentifier != null)
            Add(LinkedServerNotAllowed);
    }
}

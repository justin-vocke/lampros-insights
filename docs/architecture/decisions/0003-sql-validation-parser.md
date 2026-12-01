# 0003. SQL validation parser

## Status

Accepted

## Context

- The keyword/string-based `SqlValidator` had false positives (identifiers such as `UpdatedAt`, comment markers inside string literals), missed constructs not on its list (`SELECT INTO`, `MERGE`, `OPENROWSET`), and did not detect multiple statements.
- LAM-64 requires dialect-aware parser/AST validation of generated SQL before execution, and `CLAUDE.md` requires validation that accounts for SQL syntax and statement structure.

## Decision

- Use `Microsoft.SqlServer.TransactSql.ScriptDom`, the official Microsoft T-SQL parser used by SSDT, DacFx and SqlPackage (MIT licensed, open source, no transitive dependencies), with `TSql160Parser` to match SQL Server 2022.
- The validator lives in Infrastructure as `SqlServerSqlValidator` because the parser is dialect-specific. Application keeps the `ISqlValidator` abstraction.
- A new parser instance is created per call; no parser state is shared.
- Syntax errors are returned as safe, actionable messages (line, column, parser message). They only quote the generated SQL the user already sees. At most 3 errors are reported.
- Exactly one batch containing exactly one statement is required.
- The interim string rules (must start with SELECT, forbidden keywords, no comments) are retained until LAM-66 replaces them with an AST allow-list.
- Database permissions (ADR 0002) remain the final defense.

## Alternatives considered

- **ANTLR with a community T-SQL grammar**: adds a runtime and generated code, with lower T-SQL fidelity.
- **Multi-dialect parsers**: weaker T-SQL support, and only SQL Server is supported today.
- **Server-side parsing (`SET PARSEONLY`, `sp_describe_first_result_set`)**: sends untrusted SQL to the database, costs a round trip, and provides no AST for policy. May still be useful for LAM-67 column checks.
- **Improved regex/tokenizer**: rejected by the LAM-64 acceptance criteria.
- **Parser and rules in Application**: would couple Application to a SQL Server-specific library; a dialect-neutral AST abstraction is unjustified for a single dialect.

## Consequences

- New dependency (a few MB).
- Validator tests live in `LamprosInsights.Infrastructure.Tests`.
- The parser version must track the target SQL Server version.
- Keyword false positives remain until LAM-66.

## Revisit when

- A second SQL dialect or data source type is added (LAM-33): consider per-dialect validators or separating policy from parsing.
- The target SQL Server version changes: update the parser class.
- LAM-66/67 extend the policy on the AST.

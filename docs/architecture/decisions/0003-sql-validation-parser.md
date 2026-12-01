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
- The interim string rules (must start with SELECT, forbidden keywords, no comments) were retained after LAM-65 (superseded by the LAM-66 amendment below).
- (Amendment, LAM-66.) The interim string rules are removed and replaced by `SqlServerReadOnlyPolicy`: an allow-list at statement level (only `SelectStatement`, covering CTEs and set operations; everything else, including procedure calls without `EXEC`, is rejected) plus a targeted deny-list inside the SELECT (`SELECT ... INTO`, OPENROWSET/BULK, OPENDATASOURCE, OPENQUERY, linked-server four-part names). Comments are allowed because the parser treats them as trivia. A full node-type allow-list was rejected as brittle (hundreds of expression types), and a pure deny-list would have the same weakness as keyword matching. Database permissions (ADR 0002) backstop anything the inner deny-list misses.
- (Amendment, LAM-67.) Validation is schema-aware. `AnalyticsService` fetches one structured `DatabaseSchema` snapshot per request (from `INFORMATION_SCHEMA` as the read-only principal, so it contains only granted tables) and uses it for both the prompt and validation, so the AI may reference only what it was shown. `SqlServerReferencePolicy` rejects cross-database names, tables not in the schema or CTEs (catalog views, temp tables, unknown tables), user-defined functions, `NEXT VALUE FOR`, all table/query hints, and unknown columns where resolution is certain (qualified via a known alias/table, or unqualified in single-table queries). Uncertain cases are left to SQL Server. Messages may name identifiers from the generated SQL (which the user already sees), are deduplicated and capped at 5. Identifier matching assumes a case-insensitive collation.
- Database permissions (ADR 0002) remain the final defense.

## Alternatives considered

- **ANTLR with a community T-SQL grammar**: adds a runtime and generated code, with lower T-SQL fidelity.
- **Multi-dialect parsers**: weaker T-SQL support, and only SQL Server is supported today.
- **Server-side parsing (`SET PARSEONLY`, `sp_describe_first_result_set`)**: sends untrusted SQL to the database, costs a round trip, and provides no AST for policy. May still be useful for LAM-67 column checks.
- **(LAM-67) Two schema calls**: double round trip and possibly inconsistent snapshots.
- **(LAM-67) Configuration allow-list of tables**: drifts from the database grants (LAM-70).
- **(LAM-67) Server-side `sp_describe_first_result_set`**: DB round trip, makes the validator async and database-dependent.
- **(LAM-67) Full static name resolver**: complex, and prone to false positives.
- **Improved regex/tokenizer**: rejected by the LAM-64 acceptance criteria.
- **Parser and rules in Application**: would couple Application to a SQL Server-specific library; a dialect-neutral AST abstraction is unjustified for a single dialect.

## Consequences

- New dependency (a few MB).
- Validator tests live in `LamprosInsights.Infrastructure.Tests`.
- The parser version must track the target SQL Server version.
- Keyword false positives are eliminated: identifiers, string literals and comments are no longer matched textually.
- Constructs inside a SELECT are deny-listed; new dangerous constructs must be added to the policy.
- (LAM-67) `ISqlValidator.Validate` now takes the `DatabaseSchema`; `ISchemaProvider.GetSchemaContextAsync` was removed and prompt formatting moved to `AnalyticsPromptBuilder` (prompt text unchanged). Some invalid columns still surface as SQL Server errors.

## Revisit when

- A second SQL dialect or data source type is added (LAM-33): consider per-dialect validators or separating policy from parsing.
- The target SQL Server version changes: update the parser class.
- LAM-43/39/44 extend the schema DTO (views, keys, compact context).
- A case-sensitive collation is used.
- A second SQL dialect is added (LAM-33).

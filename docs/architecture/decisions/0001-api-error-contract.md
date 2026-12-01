# 0001. API error contract

## Status

Accepted

## Context

- Unhandled exceptions were returned as the HTML developer exception page in Development and an empty `500` otherwise.
- Exception messages can contain connection strings, SQL Server details, or partial API keys. Returning them to clients is a leak risk.
- The frontend (LAM-27) needs one predictable error shape.

## Decision

- All API errors use RFC 9457 / 7807 ProblemDetails (`application/problem+json`) in every environment, via `AddProblemDetails`, an `IExceptionHandler` (`GlobalExceptionHandler`), and `UseStatusCodePages`.
- Unhandled exceptions become a generic `500` with a fixed title and detail, plus a `traceId` for log correlation. Exception details appear only in server logs, and only in the sanitized form described below (logged once, without the question, prompts, SQL, or query string values).
- A request aborted by the client is logged at Information and answered with `499` and no body.
- A query timeout (`QueryTimeoutException`) maps to `504` ProblemDetails with a fixed title ("The query took too long to run."), a fixed detail naming the timeout in seconds, and a `traceId`. Logged at Warning without the SQL. (Amendment, LAM-71.)
- Exception messages are never logged for vendor or framework exceptions, because they can contain customer data, SQL fragments or partial API keys. The exception object is never passed to the logger; only the type name, inner exception type names, stack trace and safe codes (SQL Server error number, AI provider HTTP status) are logged. Application exceptions deriving from `AnalyticsException` have fixed, data-free messages, and those messages are logged. Infrastructure translates `SqlException` to `DataSourceException` and OpenAI `ClientResultException` to `AIProviderException` (original kept as inner exception); both still return the generic `500`. ASP.NET Core's `ExceptionHandlerMiddleware` logs the full exception before our handler runs, so that category is suppressed with a log filter (`"None"` in `appsettings.json`). (Amendment, LAM-73.)
- SQL validation failure is a domain outcome (`200`, `isValid: false`), not an error.
- `GenerateSqlResponse.ErrorMessage` is removed so there is a single error channel.

## Alternatives considered

- **Bare `{ "message": "..." }`**: non-standard, no correlation id, no extensibility.
- **`success` / `data` / `error` envelope**: often returns `200` for errors, which breaks HTTP semantics and tooling.
- **Vendor formats** (Azure / Google `{ "error": { "code", "message" } }`): non-standard for ASP.NET, and ProblemDetails is built in.
- **Exception-type mapping to 502 / 504 now**: initially deferred; the query timeout `504` was added with LAM-71.
- **Showing exception details in Development**: rejected; the frontend would get HTML or an inconsistent shape in dev.

## Consequences

- The UI cannot yet distinguish failure causes; every server failure is the same `500`.
- Debugging relies on server logs, the `traceId`, and error numbers / status codes instead of exception messages. SQL Server's own error log still holds the full reason for database failures.

## Revisit when

The UX needs to distinguish more failure causes than the query timeout. Then introduce a stable machine-readable `code` / `type`, so clients never branch on message text.

If debugging without messages proves too costly: an explicit, Development-only, opt-in diagnostic flag (per CLAUDE.md requirements).

# Lampros Insights Review Checklist

## Plan and scope
- [ ] All planned items are implemented
- [ ] No unplanned changes
- [ ] Deviations are explained and justified

## Architecture
- [ ] Api -> Application -> Domain boundaries respected
- [ ] Infrastructure implements Application abstractions
- [ ] No SQL Server or OpenAI types in Application
- [ ] Controllers are thin
- [ ] DI wiring only in `Program.cs`

## AI-to-SQL security
- [ ] Generated SQL is always validated before execution
- [ ] Validation is parser/AST-based, not keyword-only
- [ ] Read-only `AnalyticsReadOnly` connection is used for execution and schema reads
- [ ] Query timeouts and row limits are intact
- [ ] No fallback to `DefaultConnection`

## Errors and logging
- [ ] ProblemDetails contract unchanged unless planned
- [ ] No exception messages from vendor exceptions are logged
- [ ] No prompts, SQL, results, or credentials are logged
- [ ] `traceId` is present in error responses and logs

## Secrets and config
- [ ] No secrets committed
- [ ] `appsettings.Development.json` and `settings.local.json` untouched
- [ ] Example config updated when configuration changes

## Tests
- [ ] Tests added or updated for the new behavior
- [ ] Negative cases covered
- [ ] Tests were actually executed (counts reported)
- [ ] Skipped tests are justified
- [ ] No tests weakened to make them pass

## Dependencies
- [ ] New packages are justified, pinned, and in the correct project

## Docs
- [ ] ADR created or amended for significant decisions
- [ ] `CLAUDE.md` updated when architecture, configuration, or commands change

## Git hygiene
- [ ] Only ticket files staged
- [ ] No `.claude/` or unrelated changes included
- [ ] No co-author trailer in commit messages
- [ ] Feature branch created from up-to-date `main`

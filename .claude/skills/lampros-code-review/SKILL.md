---
name: lampros-code-review
description: Reviews a completed Lampros Insights implementation against its approved plan. Use after the developer reports completion and before reporting results or committing.
---

# Lampros Code Review

## When to use

After the developer reports an implementation as complete, and before reporting results to the user or committing anything.

## Inputs

- Jira key
- The approved implementation plan
- The branch
- The developer's completion report

## Procedure

1. Read the actual changed files. Never rely only on the completion report.
2. Compare each planned item against the code. Mark each as ✅ or as a deviation.
3. Walk `review-checklist.md` in this folder.
4. Check tests: were they actually run, what were the counts, which tests are skipped and why, and do new tests prove the behavior (not just pass)?
5. Identify deviations, risks, and follow-ups. Distinguish "must fix before commit" from "carry into a later ticket".
6. Verify nothing outside the approved scope was changed (compare the changed-file list with the plan).

## Output format

1. One-line verdict (approve / approve with follow-ups / changes required).
2. "Planned vs result" table (planned item, status, evidence or file reference).
3. Findings grouped as:
   - Must fix
   - Should consider
   - Follow-up (with the ticket it belongs to)
4. Manual verification steps for the user.
5. Next step (for example, a request to commit).

## Example

Ticket LAM-73 (custom exception handler). The plan said the handler would log only exception type and traceId. The developer's tests passed.

Finding (Must fix): tests that captured all log entries showed ASP.NET Core's `ExceptionHandlerMiddleware` logging the full exception (message and stack trace) before the custom handler ran. This could leak vendor exception text, which the plan prohibited.

Evidence: the captured log list contained an entry from category `Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware` containing the exception message.

Fix: raise the minimum log level for that category in configuration (and assert in a test that no captured entry from it contains the exception message), rather than only testing the custom handler's own log call.

## Reference

See `review-checklist.md` for the checklist to walk during step 3.

---
name: lampros-feature-planning
description: Produces a bounded implementation plan for a Lampros Insights Jira ticket or feature request. Use when picking up a ticket, before any implementation.
---

# Lampros Feature Planning

## When to use

When picking up a Jira ticket or a significant change, before any implementation begins.

## Inputs

- Jira key: summary, description, acceptance criteria, comments, parent story/epic, related subtasks
- Relevant code

## Procedure

1. Jira intake. Read the ticket, the parent's acceptance criteria, and sibling subtasks to understand how scope is split.
2. Investigate existing code. Distinguish existing from proposed behavior. Verify; do not assume.
3. Identify gaps, risks, and ambiguities.
4. Evaluate 2-4 options with trade-offs. Recommend the simplest that satisfies the requirements. Justify any new dependency.
5. Decide whether an ADR is needed (a new one or an amendment to an existing one).
6. List explicit questions for the user, each with a recommendation.
7. Wait for explicit approval. Never implement.

## Plan template

1. Requirement summary
2. Existing implementation, with file references
3. Recommended approach
4. Alternatives and trade-offs
5. Decisions and rationale
6. Files expected to change (table: file, change)
7. Implementation steps, in order
8. Testing strategy (automated and manual)
9. Security and reliability considerations
10. Risks, dependencies, and open questions

## Rules

- Keep scope to the ticket.
- Note deferred items together with the ticket they belong to.
- No implementation during planning.
- No Jira changes unless asked.

## Example (excerpt)

Ticket LAM-70, read-only database principal for analytics execution.

Options considered:

- A. Docs only: document that a read-only login should be used. Cheapest, but nothing enforces it.
- B. Separate `AnalyticsReadOnly` connection string plus a SQL script that creates the principal. Enforces least privilege for execution and schema reads; the script is applied manually.
- C. Create the principal through an EF migration. Automated, but migrations run with elevated rights and mix app schema with login management.
- D. Runtime verification that the connection is read-only at startup. Useful as a guard, but adds complexity and does not create the principal.

Recommendation: B. It is the simplest option that actually enforces read-only access, keeps `DefaultConnection` for EF only, and avoids privileged migrations. Option D can be a later follow-up. Open question for the user: should startup fail if `AnalyticsReadOnly` is missing (recommended: yes, no fallback to `DefaultConnection`)?

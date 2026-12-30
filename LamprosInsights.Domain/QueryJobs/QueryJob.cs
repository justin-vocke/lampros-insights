namespace LamprosInsights.Domain.QueryJobs;

public class QueryJob
{
    public const int MaxQuestionLength = 2000;
    public const int MaxErrorCodeLength = 64;

    // For EF Core.
    private QueryJob() { }

    public Guid Id { get; private set; }
    public string Question { get; private set; } = string.Empty;
    public QueryJobStatus Status { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public DateTimeOffset? StartedAtUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public string? GeneratedSql { get; private set; }
    public int? RowCount { get; private set; }
    public long? DurationMs { get; private set; }
    public string? ErrorCode { get; private set; }

    public static QueryJob Create(Guid id, string question, DateTimeOffset now)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Job id must not be empty.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(question))
        {
            throw new ArgumentException("Question must not be blank.", nameof(question));
        }

        if (question.Length > MaxQuestionLength)
        {
            throw new ArgumentException(
                $"Question must not exceed {MaxQuestionLength} characters.", nameof(question));
        }

        return new QueryJob
        {
            Id = id,
            Question = question,
            Status = QueryJobStatus.Pending,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }

    public void MarkProcessing(DateTimeOffset now)
    {
        Transition(QueryJobStatus.Processing);
        StartedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void MarkSucceeded(DateTimeOffset now, string generatedSql, int rowCount, long durationMs)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(generatedSql);
        ArgumentOutOfRangeException.ThrowIfNegative(rowCount);
        ArgumentOutOfRangeException.ThrowIfNegative(durationMs);

        Transition(QueryJobStatus.Succeeded);
        GeneratedSql = generatedSql;
        RowCount = rowCount;
        DurationMs = durationMs;
        CompletedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void MarkFailed(DateTimeOffset now, string errorCode, string? generatedSql = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        if (errorCode.Length > MaxErrorCodeLength)
        {
            throw new ArgumentException(
                $"Error code must not exceed {MaxErrorCodeLength} characters.", nameof(errorCode));
        }

        Transition(QueryJobStatus.Failed);
        ErrorCode = errorCode;
        GeneratedSql = generatedSql;
        CompletedAtUtc = now;
        UpdatedAtUtc = now;
    }

    private void Transition(QueryJobStatus target)
    {
        if (!QueryJobTransitions.CanTransition(Status, target))
        {
            throw new InvalidQueryJobTransitionException(Id, Status, target);
        }

        Status = target;
    }
}

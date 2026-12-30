using LamprosInsights.Domain.QueryJobs;

namespace LamprosInsights.Application.Tests.Domain.QueryJobs;

// Domain unit tests live here rather than in a new project: Application references Domain,
// and this avoids another test project for a small, dependency-free assembly.
public class QueryJobTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T1 = T0.AddSeconds(1);
    private static readonly DateTimeOffset T2 = T0.AddSeconds(2);

    private static QueryJob NewJob() => QueryJob.Create(Guid.NewGuid(), "How many customers?", T0);

    [Fact]
    public void Create_StartsPending()
    {
        var job = NewJob();

        Assert.Equal(QueryJobStatus.Pending, job.Status);
        Assert.Equal(T0, job.CreatedAtUtc);
        Assert.Equal(T0, job.UpdatedAtUtc);
        Assert.Null(job.StartedAtUtc);
        Assert.Null(job.CompletedAtUtc);
    }

    [Fact]
    public void Create_RejectsEmptyId() =>
        Assert.Throws<ArgumentException>(() => QueryJob.Create(Guid.Empty, "q", T0));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_RejectsBlankQuestion(string question) =>
        Assert.Throws<ArgumentException>(() => QueryJob.Create(Guid.NewGuid(), question, T0));

    [Fact]
    public void Create_RejectsTooLongQuestion() =>
        Assert.Throws<ArgumentException>(() =>
            QueryJob.Create(Guid.NewGuid(), new string('a', QueryJob.MaxQuestionLength + 1), T0));

    [Fact]
    public void Create_AcceptsMaxLengthQuestion() =>
        QueryJob.Create(Guid.NewGuid(), new string('a', QueryJob.MaxQuestionLength), T0);

    [Fact]
    public void HappyPath_PendingToProcessingToSucceeded()
    {
        var job = NewJob();

        job.MarkProcessing(T1);
        Assert.Equal(QueryJobStatus.Processing, job.Status);
        Assert.Equal(T1, job.StartedAtUtc);

        job.MarkSucceeded(T2, "SELECT 1", 5, 42);
        Assert.Equal(QueryJobStatus.Succeeded, job.Status);
        Assert.Equal("SELECT 1", job.GeneratedSql);
        Assert.Equal(5, job.RowCount);
        Assert.Equal(42, job.DurationMs);
        Assert.Equal(T2, job.CompletedAtUtc);
        Assert.Equal(T2, job.UpdatedAtUtc);
        Assert.Null(job.ErrorCode);
    }

    [Fact]
    public void Fail_FromPending_Allowed()
    {
        var job = NewJob();
        job.MarkFailed(T1, QueryJobErrorCodeSample, "SELECT 1");

        Assert.Equal(QueryJobStatus.Failed, job.Status);
        Assert.Equal(QueryJobErrorCodeSample, job.ErrorCode);
        Assert.Equal("SELECT 1", job.GeneratedSql);
        Assert.Equal(T1, job.CompletedAtUtc);
    }

    private const string QueryJobErrorCodeSample = "internal_error";

    [Fact]
    public void Fail_FromProcessing_Allowed()
    {
        var job = NewJob();
        job.MarkProcessing(T1);
        job.MarkFailed(T2, QueryJobErrorCodeSample);

        Assert.Equal(QueryJobStatus.Failed, job.Status);
    }

    [Fact]
    public void Succeed_FromPending_Throws()
    {
        var job = NewJob();
        Assert.Throws<InvalidQueryJobTransitionException>(() => job.MarkSucceeded(T1, "SELECT 1", 1, 1));
    }

    [Fact]
    public void Processing_FromProcessing_Throws()
    {
        var job = NewJob();
        job.MarkProcessing(T1);
        Assert.Throws<InvalidQueryJobTransitionException>(() => job.MarkProcessing(T2));
    }

    [Fact]
    public void TerminalStates_RejectEveryTransition()
    {
        var succeeded = NewJob();
        succeeded.MarkProcessing(T1);
        succeeded.MarkSucceeded(T2, "SELECT 1", 1, 1);

        var failed = NewJob();
        failed.MarkFailed(T1, QueryJobErrorCodeSample);

        foreach (var job in new[] { succeeded, failed })
        {
            Assert.Throws<InvalidQueryJobTransitionException>(() => job.MarkProcessing(T2));
            Assert.Throws<InvalidQueryJobTransitionException>(() => job.MarkSucceeded(T2, "SELECT 2", 1, 1));
            Assert.Throws<InvalidQueryJobTransitionException>(() => job.MarkFailed(T2, QueryJobErrorCodeSample));
        }
    }

    [Fact]
    public void FailedTransition_LeavesStateUnchanged()
    {
        var job = NewJob();
        job.MarkFailed(T1, QueryJobErrorCodeSample);

        Assert.ThrowsAny<Exception>(() => job.MarkSucceeded(T2, "SELECT 1", 1, 1));

        Assert.Equal(QueryJobStatus.Failed, job.Status);
        Assert.Null(job.GeneratedSql);
        Assert.Equal(T1, job.UpdatedAtUtc);
    }

    [Fact]
    public void MarkFailed_RejectsBlankOrTooLongCode()
    {
        Assert.Throws<ArgumentException>(() => NewJob().MarkFailed(T1, " "));
        Assert.Throws<ArgumentException>(() => NewJob().MarkFailed(T1, new string('x', 65)));
    }

    [Fact]
    public void Transitions_TableMatchesDesign()
    {
        Assert.Equal([QueryJobStatus.Pending], QueryJobTransitions.AllowedFrom(QueryJobStatus.Processing));
        Assert.Equal([QueryJobStatus.Processing], QueryJobTransitions.AllowedFrom(QueryJobStatus.Succeeded));
        Assert.Equal(
            [QueryJobStatus.Pending, QueryJobStatus.Processing],
            QueryJobTransitions.AllowedFrom(QueryJobStatus.Failed));
        Assert.Empty(QueryJobTransitions.AllowedFrom(QueryJobStatus.Pending));

        Assert.True(QueryJobTransitions.IsTerminal(QueryJobStatus.Succeeded));
        Assert.True(QueryJobTransitions.IsTerminal(QueryJobStatus.Failed));
        Assert.False(QueryJobTransitions.IsTerminal(QueryJobStatus.Pending));
        Assert.False(QueryJobTransitions.IsTerminal(QueryJobStatus.Processing));
    }
}

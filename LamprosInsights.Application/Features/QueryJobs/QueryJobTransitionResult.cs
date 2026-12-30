namespace LamprosInsights.Application.Features.QueryJobs;

public enum QueryJobTransitionResult
{
    /// <summary>The job was in an allowed state and has been updated.</summary>
    Applied,

    /// <summary>No job with that id exists.</summary>
    NotFound,

    /// <summary>The job exists but its current state does not allow the transition.</summary>
    Rejected
}

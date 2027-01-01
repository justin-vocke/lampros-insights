using LamprosInsights.Application.Features.QueryJobs.Abstractions;
using LamprosInsights.Application.Features.QueryJobs.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace LamprosInsights.Api.Controllers;

[ApiController]
[Route("api/query-jobs")]
public class QueryJobsController(IQueryJobService queryJobService) : ControllerBase
{
    [HttpGet("{jobId:guid}")]
    [ProducesResponseType(typeof(QueryJobStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<QueryJobStatusResponse>> GetStatus(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var status = await queryJobService.GetStatusAsync(jobId, cancellationToken);

        // ProblemDetailsFactory adds the traceId extension (ADR 0001).
        return status is null
            ? Problem(statusCode: StatusCodes.Status404NotFound, title: "Query job not found.")
            : Ok(status);
    }
}

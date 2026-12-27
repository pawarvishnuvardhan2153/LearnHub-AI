using LearnHubAI.Application.Features.Workflows;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using LearnHubAI.Application.Features.Approvals;
using LearnHubAI.Infrastructure.Persistence;

namespace LearnHubAI.Api.Controllers;

[ApiController, Authorize, Route("api/workflows")]
public sealed class WorkflowsController(StudyPlanWorkflow workflow, IStudyPlanStore store, IApprovalService approvals) : ControllerBase
{
    private Guid UserId => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpPost("study-plan"), EnableRateLimiting("chat"), RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> StudyPlan([FromBody] StudyPlanRequest request)
    {
        try { return Ok(await workflow.RunAsync(UserId, Request.Headers["Idempotency-Key"].ToString(), request, HttpContext.RequestAborted)); }
        catch (WorkflowValidationException ex) { return StatusCode(400, new ProblemDetails { Status = 400, Title = "Invalid study plan", Detail = ex.Message }); }
        catch (WorkflowConflictException) { return StatusCode(409, new ProblemDetails { Status = 409, Title = "Duplicate request", Detail = "This idempotency key was already used." }); }
        catch (OperationCanceledException) when (!HttpContext.RequestAborted.IsCancellationRequested) { return StatusCode(504, new ProblemDetails { Status = 504, Title = "Workflow timed out", Detail = "The study plan took too long." }); }
        catch (Exception) { return StatusCode(503, new ProblemDetails { Status = 503, Title = "Study plan unavailable", Detail = "Unable to generate the plan." }); }
    }
    [HttpGet]
    public Task<IReadOnlyList<WorkflowSummary>> List(CancellationToken token) => store.ListAsync(UserId, token);
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken token) => await store.GetAsync(UserId, id, token) is { } result ? Ok(result)
        : StatusCode(404, new ProblemDetails { Status = 404, Title = "Workflow not found", Detail = "The workflow was not found." });
    [HttpGet("{id:guid}/checkpoints")]
    public async Task<IActionResult> Checkpoints(Guid id, CancellationToken token)
    {
        try { return Ok(new { workflowId = id, checkpoints = await store.ListCheckpointsAsync(UserId, id, token) }); }
        catch (KeyNotFoundException) { return NotFound(); }
    }
    [HttpPost("{id:guid}/resume"), EnableRateLimiting("chat")]
    public async Task<IActionResult> Resume(Guid id, CancellationToken token)
    {
        if (await store.GetAsync(UserId, id, token) is null) return NotFound();
        try { return Ok(await workflow.ResumeAsync(UserId, id, token)); }
        catch (WorkflowConflictException) { return Conflict(new ProblemDetails { Status = 409, Title = "Workflow cannot resume" }); }
        catch (WorkflowValidationException) { return Conflict(new ProblemDetails { Status = 409, Title = "Invalid checkpoint" }); }
    }
    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken token)
    {
        if (await store.GetAsync(UserId, id, token) is null) return NotFound();
        return await store.CancelAsync(UserId, id, token) ? Ok(new { id, status = "cancelled" })
            : Conflict(new ProblemDetails { Status = 409, Title = "Workflow cannot be cancelled" });
    }
    [HttpPost("{id:guid}/approval-requests")]
    public async Task<IActionResult> CreateApproval(Guid id, [FromBody] CreateApprovalRequest request, CancellationToken token)
    {
        try
        {
            var result = await approvals.CreateAsync(UserId, id, request.ActionType, token);
            return result is null ? NotFound() : Created($"/api/approvals/{result.Id}", result);
        }
        catch (ApprovalValidationException ex) { return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid proposal", Detail = ex.Message }); }
        catch (ApprovalConflictException) { return Conflict(new ProblemDetails { Status = 409, Title = "Proposal already exists" }); }
    }
}

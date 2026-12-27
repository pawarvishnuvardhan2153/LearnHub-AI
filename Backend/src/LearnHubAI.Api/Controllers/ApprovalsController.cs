using LearnHubAI.Application.Features.Approvals;
using LearnHubAI.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LearnHubAI.Api.Controllers;

[ApiController, Authorize, Route("api/approvals")]
public sealed class ApprovalsController(IApprovalService service) : ControllerBase
{
    private Guid UserId => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet]
    public Task<IReadOnlyList<ApprovalSummary>> List(CancellationToken token) => service.ListAsync(UserId, token);
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken token) => await service.GetAsync(UserId, id, token) is { } result ? Ok(result) : NotFound();
    [HttpPost("{id:guid}/approve")]
    public Task<IActionResult> Approve(Guid id, CancellationToken token) => Decide(() => service.ApproveAsync(UserId, id, token));
    [HttpPost("{id:guid}/reject")]
    public Task<IActionResult> Reject(Guid id, CancellationToken token) => Decide(() => service.RejectAsync(UserId, id, token));
    private async Task<IActionResult> Decide(Func<Task<ApprovalDto?>> action)
    {
        try { return await action() is { } result ? Ok(result) : NotFound(); }
        catch (ApprovalConflictException) { return Conflict(new ProblemDetails { Status = 409, Title = "Approval state changed" }); }
        catch (ApprovalValidationException) { return Conflict(new ProblemDetails { Status = 409, Title = "Invalid proposal" }); }
    }
}

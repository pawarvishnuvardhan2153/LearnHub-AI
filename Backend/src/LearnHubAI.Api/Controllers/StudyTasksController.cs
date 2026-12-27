using LearnHubAI.Application.Features.Approvals;
using LearnHubAI.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LearnHubAI.Api.Controllers;

[ApiController, Authorize, Route("api/study-tasks")]
public sealed class StudyTasksController(IApprovalService service) : ControllerBase
{
    private Guid UserId => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet]
    public Task<IReadOnlyList<StudyTaskDto>> List(CancellationToken token) => service.ListTasksAsync(UserId, token);
    [HttpPatch("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateStudyTaskRequest request, CancellationToken token)
    {
        try { return await service.SetTaskStatusAsync(UserId, id, request.Status, token) is { } task ? Ok(task) : NotFound(); }
        catch (ApprovalValidationException ex) { return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid task status", Detail = ex.Message }); }
    }
}

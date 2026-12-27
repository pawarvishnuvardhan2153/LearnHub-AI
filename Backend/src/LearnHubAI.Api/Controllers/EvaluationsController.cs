using LearnHubAI.Application.Features.Evaluations;
using LearnHubAI.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LearnHubAI.Api.Controllers;

[ApiController, Authorize, Route("api/evaluations")]
public sealed class EvaluationsController(IEvaluationService service) : ControllerBase
{
    private Guid UserId => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpPost("cases"), RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> CreateCase([FromBody] EvaluationCaseRequest request, CancellationToken token)
    {
        try { var result = await service.CreateCaseAsync(UserId, request, token); return Created($"/api/evaluations/cases/{result.Id}", result); }
        catch (EvaluationValidationException ex) { return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid case", Detail = ex.Message }); }
    }
    [HttpGet("cases")]
    public Task<IReadOnlyList<EvaluationCaseDto>> Cases(CancellationToken token) => service.ListCasesAsync(UserId, token);
    [HttpGet("cases/{id:guid}")]
    public async Task<IActionResult> Case(Guid id, CancellationToken token) => await service.GetCaseAsync(UserId, id, token) is { } item ? Ok(item) : NotFound();
    [HttpPatch("cases/{id:guid}"), RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> UpdateCase(Guid id, [FromBody] EvaluationCaseRequest request, CancellationToken token)
    {
        try { return await service.UpdateCaseAsync(UserId, id, request, token) is { } item ? Ok(item) : NotFound(); }
        catch (EvaluationValidationException ex) { return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid case", Detail = ex.Message }); }
    }
    [HttpDelete("cases/{id:guid}")]
    public async Task<IActionResult> DeleteCase(Guid id, CancellationToken token) => await service.DeleteCaseAsync(UserId, id, token) ? NoContent() : NotFound();
    [HttpPost("runs"), EnableRateLimiting("evaluation"), RequestSizeLimit(8 * 1024)]
    public async Task<IActionResult> Run([FromBody] EvaluationRunRequest request, CancellationToken token)
    {
        try { return Ok(await service.RunAsync(UserId, request, token)); }
        catch (EvaluationValidationException ex) { return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid evaluation run", Detail = ex.Message }); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return StatusCode(504, new ProblemDetails { Status = 504, Title = "Evaluation timed out" }); }
    }
    [HttpGet("runs")]
    public Task<IReadOnlyList<EvaluationRunDto>> Runs(CancellationToken token) => service.ListRunsAsync(UserId, token);
    [HttpGet("runs/{id:guid}")]
    public async Task<IActionResult> Run(Guid id, CancellationToken token) => await service.GetRunAsync(UserId, id, token) is { } item ? Ok(item) : NotFound();
}

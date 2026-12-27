using LearnHubAI.Application.Features.Semantic;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LearnHubAI.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/search/semantic")]
public sealed class SemanticSearchController(SemanticService semantic) : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(16 * 1024)]
    [EnableRateLimiting("semantic-search")]
    [ProducesResponseType<SemanticSearchResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search([FromBody] SemanticSearchRequest request)
    {
        try { return Ok(await semantic.SearchAsync(Guid.Parse(User.FindFirst("sub")!.Value), request, HttpContext.RequestAborted)); }
        catch (SemanticRequestException ex) { return StatusCode(400, new ProblemDetails { Status = 400, Title = "Invalid search", Detail = ex.Message }); }
        catch (DocumentIndexNotFoundException) { return StatusCode(404, new ProblemDetails { Status = 404, Title = "Document not found", Detail = "The document was not found." }); }
        catch (EmbeddingModelUnavailableException) { return StatusCode(503, new ProblemDetails { Status = 503, Title = "Embedding model unavailable", Detail = "The local embedding model is unavailable." }); }
    }
}

using LearnHubAI.Application.Features.Documents;
using LearnHubAI.Application.Features.Semantic;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LearnHubAI.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/documents")]
public sealed class DocumentsController(DocumentService documents, SemanticService semantic, IOptions<DocumentOptions> options, ILogger<DocumentsController> logger) : ControllerBase
{
    private Guid CurrentUserId => Guid.Parse(User.FindFirst("sub")!.Value);

    [HttpPost]
    [Consumes("multipart/form-data")]
    [EnableRateLimiting("upload")]
    [ProducesResponseType<DocumentSummaryDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Upload([FromForm] IFormFile? file)
    {
        if (file is null) return ProblemResponse(400, "Invalid document", "A file form field is required.");
        var maxBytes = options.Value.MaxFileBytes;
        if (file.Length > maxBytes) return ProblemResponse(413, "File too large", "The file exceeds the upload limit.");
        try
        {
            await using var input = file.OpenReadStream();
            using var buffer = new MemoryStream((int)Math.Min(file.Length, maxBytes));
            var chunk = new byte[64 * 1024];
            int read;
            while ((read = await input.ReadAsync(chunk, HttpContext.RequestAborted)) != 0)
            {
                if (buffer.Length + read > maxBytes) return ProblemResponse(413, "File too large", "The file exceeds the upload limit.");
                await buffer.WriteAsync(chunk.AsMemory(0, read), HttpContext.RequestAborted);
            }
            var result = await documents.UploadAsync(CurrentUserId, file.FileName, file.ContentType, buffer.ToArray(), HttpContext.RequestAborted);
            return CreatedAtAction(nameof(Get), new { id = result.Id }, result);
        }
        catch (DocumentInputException ex) { return ProblemResponse(400, "Invalid document", ex.Message); }
        catch (DbUpdateException)
        {
            logger.LogWarning("Document storage failed during upload.");
            return ProblemResponse(503, "Document storage unavailable", "The document could not be saved.");
        }
    }

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DocumentSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List() => Ok(await documents.ListAsync(CurrentUserId, HttpContext.RequestAborted));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<DocumentDetailsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id)
    {
        var document = await documents.GetAsync(CurrentUserId, id, HttpContext.RequestAborted);
        return document is null ? ProblemResponse(404, "Document not found", "The document was not found.") : Ok(document);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id) => await documents.DeleteAsync(CurrentUserId, id, HttpContext.RequestAborted)
        ? NoContent() : ProblemResponse(404, "Document not found", "The document was not found.");

    [HttpPost("{id:guid}/index")]
    [EnableRateLimiting("index")]
    [ProducesResponseType<IndexDocumentResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Index(Guid id)
    {
        try { return Ok(await semantic.IndexAsync(CurrentUserId, id, HttpContext.RequestAborted)); }
        catch (DocumentIndexNotFoundException) { return ProblemResponse(404, "Document not found", "The document was not found."); }
        catch (DocumentIndexInProgressException) { return ProblemResponse(409, "Indexing in progress", "This document is already being indexed."); }
        catch (SemanticRequestException ex) { return ProblemResponse(400, "Cannot index document", ex.Message); }
        catch (EmbeddingModelUnavailableException) { return ProblemResponse(503, "Embedding model unavailable", "The local embedding model is unavailable."); }
    }

    [HttpGet("{id:guid}/index-status")]
    [ProducesResponseType<DocumentIndexStatusDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> IndexStatus(Guid id)
    {
        var status = await semantic.GetStatusAsync(CurrentUserId, id, HttpContext.RequestAborted);
        return status is null ? ProblemResponse(404, "Document not found", "The document was not found.") : Ok(status);
    }

    private ObjectResult ProblemResponse(int status, string title, string detail) => StatusCode(status, new ProblemDetails { Status = status, Title = title, Detail = detail });
}

using System.Text.Json;
using LearnHubAI.Application.Features.Chat;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LearnHubAI.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/chat")]
public sealed class ChatController(ChatService chat, ILogger<ChatController> logger) : ControllerBase
{
    [HttpPost("stream")]
    [RequestSizeLimit(64 * 1024)]
    [EnableRateLimiting("chat")]
    public async Task<IActionResult> Stream([FromBody] ChatRequest request)
    {
        try { chat.Validate(request); }
        catch (ChatValidationException ex) { return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid chat request", Detail = ex.Message }); }
        Response.StatusCode = 200;
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers.Connection = "keep-alive";
        try
        {
            await foreach (var chunk in chat.StreamAsync(request, HttpContext.RequestAborted)) await WriteEvent("delta", new { content = chunk });
            await WriteEvent("done", new { });
        }
        catch (OperationCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Chat stream failed.");
            if (!Response.HasStarted) return StatusCode(503, new ProblemDetails { Status = 503, Title = "Chat service unavailable", Detail = "Unable to complete the response." });
            try { await WriteEvent("error", new { message = "Unable to complete the response." }); } catch (OperationCanceledException) { }
        }
        return new EmptyResult();
    }

    private async Task WriteEvent(string name, object data)
    {
        await Response.WriteAsync($"event: {name}\ndata: {JsonSerializer.Serialize(data, new JsonSerializerOptions(JsonSerializerDefaults.Web))}\n\n", HttpContext.RequestAborted);
        await Response.Body.FlushAsync(HttpContext.RequestAborted);
    }
}

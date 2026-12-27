using System.Text.Json;
using LearnHubAI.Application.Abstractions.Conversations;
using LearnHubAI.Application.Features.Conversations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;

namespace LearnHubAI.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/conversations")]
public sealed class ConversationsController(ConversationService conversations, ILogger<ConversationsController> logger) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<ConversationSummaryDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] CreateConversationRequest request)
    {
        try
        {
            var conversation = await conversations.CreateAsync(CurrentUserId, request.Title, HttpContext.RequestAborted);
            return CreatedAtAction(nameof(Get), new { id = conversation.Id }, conversation);
        }
        catch (ConversationRequestException ex) { return ProblemResponse(400, "Invalid conversation", ex.Message); }
    }

    [HttpGet]
    [ProducesResponseType<ConversationListDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int? pageSize = null)
    {
        try { return Ok(await conversations.ListAsync(CurrentUserId, page, pageSize, HttpContext.RequestAborted)); }
        catch (ConversationRequestException ex) { return ProblemResponse(400, "Invalid pagination", ex.Message); }
        catch (OverflowException) { return ProblemResponse(400, "Invalid pagination", "The requested page is too large."); }
    }

    [HttpGet("{id}")]
    [ProducesResponseType<ConversationDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id)
    {
        var conversation = await conversations.GetAsync(CurrentUserId, id, HttpContext.RequestAborted);
        return conversation is null ? ProblemResponse(404, "Conversation not found", "The conversation was not found.") : Ok(conversation);
    }

    [HttpPatch("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Rename(Guid id, [FromBody] RenameConversationRequest request)
    {
        try
        {
            return await conversations.RenameAsync(CurrentUserId, id, request.Title, HttpContext.RequestAborted)
                ? NoContent()
                : ProblemResponse(404, "Conversation not found", "The conversation was not found.");
        }
        catch (ConversationRequestException ex) { return ProblemResponse(400, "Invalid title", ex.Message); }
    }

    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id)
    {
        try
        {
            return await conversations.DeleteAsync(CurrentUserId, id, HttpContext.RequestAborted)
                ? NoContent()
                : ProblemResponse(404, "Conversation not found", "The conversation was not found.");
        }
        catch (ConversationGenerationInProgressException) { return ProblemResponse(409, "Generation already in progress", "A response is being generated for this conversation."); }
    }

    [HttpPost("{id}/messages/stream")]
    [RequestSizeLimit(64 * 1024)]
    [EnableRateLimiting("chat")]
    [Produces("text/event-stream")]
    public async Task<IActionResult> StreamMessage(Guid id, [FromBody] StreamConversationMessageRequest request)
    {
        Response.StatusCode = StatusCodes.Status200OK;
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers.Connection = "keep-alive";
        try
        {
            await foreach (var item in conversations.StreamMessageAsync(CurrentUserId, id, request.Content, request.Mode, request.DocumentIds, request.ToolsEnabled, HttpContext.RequestAborted))
            {
                switch (item.Type)
                {
                    case "message_saved":
                        await WriteEvent("message_saved", new { userMessageId = item.UserMessageId, assistantMessageId = item.AssistantMessageId });
                        break;
                    case "delta":
                        await WriteEvent("delta", new { content = item.Content });
                        break;
                    case "sources":
                        await WriteEvent("sources", new { sources = item.Sources });
                        break;
                    case "tool_started":
                        await WriteEvent("tool_started", new { executionId = item.ToolActivity!.ExecutionId, toolName = item.ToolActivity.ToolName });
                        break;
                    case "tool_finished":
                        await WriteEvent("tool_finished", new { executionId = item.ToolActivity!.ExecutionId, toolName = item.ToolActivity.ToolName, status = item.ToolActivity.Status, durationMs = item.ToolActivity.DurationMs });
                        break;
                    case "done":
                        await WriteEvent("done", new { });
                        break;
                }
            }
        }
        catch (OperationCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested) { }
        catch (ConversationRequestException ex) when (!Response.HasStarted) { return ProblemResponse(400, "Invalid message", ex.Message); }
        catch (ConversationNotFoundException) when (!Response.HasStarted) { return ProblemResponse(404, "Conversation not found", "The conversation was not found."); }
        catch (ConversationGenerationInProgressException) when (!Response.HasStarted) { return ProblemResponse(409, "Generation already in progress", "A response is already being generated for this conversation."); }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Conversation stream failed for {ConversationId}.", id);
            if (!Response.HasStarted) return ProblemResponse(503, "Chat service unavailable", "Unable to complete the response.");
            try { await WriteEvent("error", new { message = "Unable to complete the response." }); }
            catch (OperationCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested) { }
        }
        return new EmptyResult();
    }

    private async Task WriteEvent(string name, object data)
    {
        var json = JsonSerializer.Serialize(data, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        await Response.WriteAsync($"event: {name}\ndata: {json}\n\n", HttpContext.RequestAborted);
        await Response.Body.FlushAsync(HttpContext.RequestAborted);
    }

    private ObjectResult ProblemResponse(int status, string title, string detail) => StatusCode(status, new ProblemDetails { Status = status, Title = title, Detail = detail });
    private Guid CurrentUserId => Guid.Parse(User.FindFirst("sub")!.Value);
}

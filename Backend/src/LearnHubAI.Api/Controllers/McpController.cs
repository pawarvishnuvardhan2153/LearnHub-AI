using LearnHubAI.Infrastructure.Mcp;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LearnHubAI.Api.Controllers;

[ApiController, Authorize, Route("api/mcp")]
public sealed class McpController(McpClientService client) : ControllerBase
{
    [HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken token)
    {
        if (!client.Enabled) return Ok(new McpStatus(false, false, "LearnHubAI.McpServer", 0));
        try { var tools = await client.ListAsync(token); return Ok(new McpStatus(true, true, "LearnHubAI.McpServer", tools.Count)); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { return Ok(new McpStatus(true, false, "LearnHubAI.McpServer", 0)); }
    }
    [HttpGet("tools")]
    public async Task<IActionResult> Tools(CancellationToken token)
    {
        if (!client.Enabled) return Ok(new { tools = Array.Empty<McpToolInfo>() });
        try { return Ok(new { tools = await client.ListAsync(token) }); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { return Ok(new { tools = Array.Empty<McpToolInfo>() }); }
    }
}

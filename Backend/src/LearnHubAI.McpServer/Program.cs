using System.ComponentModel;
using System.Text.Json;
using LearnHubAI.Application.Features.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services.AddMcpServer().WithStdioServerTransport().WithToolsFromAssembly();
await builder.Build().RunAsync();

[McpServerToolType]
public static class StudyTools
{
    [McpServerTool, Description("Calculate a bounded basic arithmetic expression.")]
    public static Task<string> calculate([Description("Arithmetic expression, at most 200 characters.")] string expression, CancellationToken cancellationToken)
    {
        using var args = JsonDocument.Parse(JsonSerializer.Serialize(new { expression }));
        return new CalculateTool().ExecuteAsync(Guid.Empty, args.RootElement, cancellationToken);
    }

    [McpServerTool, Description("Get the current date and time in a validated timezone, defaulting to UTC.")]
    public static async Task<string> get_current_datetime([Description("IANA or system timezone identifier.")] string? timezone = null, CancellationToken cancellationToken = default)
    {
        using var args = JsonDocument.Parse(JsonSerializer.Serialize(new { timezone = timezone ?? "UTC" }));
        var timestamp = await new DateTimeTool().ExecuteAsync(Guid.Empty, args.RootElement, cancellationToken);
        return JsonSerializer.Serialize(new { timestamp, timezone = timezone ?? "UTC" });
    }
}

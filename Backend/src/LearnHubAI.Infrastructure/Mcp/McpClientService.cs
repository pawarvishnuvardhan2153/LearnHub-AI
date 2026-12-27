using System.Text.Json;
using LearnHubAI.Application.Features.Tools;
using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Client;

namespace LearnHubAI.Infrastructure.Mcp;

public sealed class McpServerOptions
{
    public bool Enabled { get; set; }
    public string Command { get; set; } = "dotnet";
    public string ServerAssembly { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 10;
}

public sealed record McpStatus(bool Enabled, bool Connected, string ServerName, int ToolCount);
public sealed record McpToolInfo(string Name, string Description, string Source = "mcp");

public sealed class McpClientService(IConfiguration configuration)
{
    private static readonly Dictionary<string, string> Approved = new(StringComparer.Ordinal)
    {
        ["mcp_calculate"] = "calculate",
        ["mcp_get_current_datetime"] = "get_current_datetime"
    };
    private readonly McpServerOptions settings = configuration.GetSection("Mcp").Get<McpServerOptions>() ?? new();
    public bool Enabled => settings.Enabled;

    private static bool ApprovedSchema(McpClientTool tool)
    {
        if (!Approved.Values.Contains(tool.Name, StringComparer.Ordinal)) return false;
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(tool.JsonSchema));
        var root = json.RootElement;
        if (!root.TryGetProperty("type", out var type) || type.GetString() != "object"
            || !root.TryGetProperty("properties", out var properties) || properties.ValueKind != JsonValueKind.Object) return false;
        var field = tool.Name == "calculate" ? "expression" : "timezone";
        if (!properties.TryGetProperty(field, out var value) || !value.TryGetProperty("type", out var fieldType)) return false;
        return fieldType.ValueKind == JsonValueKind.String && fieldType.GetString() == "string"
            || fieldType.ValueKind == JsonValueKind.Array && fieldType.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && x.GetString() == "string");
    }

    private async Task<(McpClient Client, CancellationTokenSource Timeout)> ConnectAsync(CancellationToken token)
    {
        if (!settings.Enabled || !string.Equals(settings.Command, "dotnet", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(settings.ServerAssembly) || !Path.IsPathFullyQualified(settings.ServerAssembly)
            || !settings.ServerAssembly.EndsWith("LearnHubAI.McpServer.dll", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(settings.ServerAssembly)
            || settings.TimeoutSeconds is < 1 or > 30)
            throw new InvalidOperationException("MCP is unavailable.");
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        try
        {
            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Command = settings.Command,
                Arguments = [settings.ServerAssembly],
                InheritEnvironmentVariables = false,
                EnvironmentVariables = StdioClientTransportOptions.GetDefaultEnvironmentVariables()
            });
            var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
            return (client, timeout);
        }
        catch { timeout.Dispose(); throw; }
    }

    public async Task<IReadOnlyList<McpToolInfo>> ListAsync(CancellationToken token)
    {
        var (client, timeout) = await ConnectAsync(token);
        using (timeout)
        await using (client)
        {
            var discovered = await client.ListToolsAsync(cancellationToken: timeout.Token);
            return discovered.Where(ApprovedSchema)
                .Select(x => new McpToolInfo(Approved.Single(p => p.Value == x.Name).Key,
                    x.Name == "calculate" ? "Calculate an arithmetic expression" : "Get the current date and time"))
                .ToArray();
        }
    }

    public async Task<string> CallAsync(string name, JsonElement arguments, CancellationToken token)
    {
        if (!Approved.TryGetValue(name, out var remoteName)) throw new ArgumentException("Unknown MCP tool.");
        if (remoteName == "calculate") { ToolArguments.Only(arguments, "expression"); ToolArguments.String(arguments, "expression", 200, true); }
        else { ToolArguments.Only(arguments, "timezone"); ToolArguments.String(arguments, "timezone", 100); }
        var (client, timeout) = await ConnectAsync(token);
        using (timeout)
        await using (client)
        {
            var tools = await client.ListToolsAsync(cancellationToken: timeout.Token);
            if (!tools.Any(x => x.Name == remoteName && ApprovedSchema(x))) throw new InvalidOperationException("MCP tool unavailable.");
            var args = JsonSerializer.Deserialize<Dictionary<string, object?>>(arguments.GetRawText()) ?? [];
            var result = await client.CallToolAsync(remoteName, args, cancellationToken: timeout.Token);
            if (result.IsError == true) throw new InvalidOperationException("MCP tool failed.");
            var serialized = JsonSerializer.Serialize(result.Content);
            if (serialized.Length > 4096) throw new InvalidOperationException("MCP result exceeded its size limit.");
            return serialized;
        }
    }
}

public sealed class McpToolAdapter(McpClientService client, string name) : IChatTool
{
    public ToolDefinition Definition => name == "mcp_calculate"
        ? new(name, "Calculate arithmetic through the approved local MCP server.", new { type = "object", properties = new { expression = new { type = "string" } }, required = new[] { "expression" }, additionalProperties = false })
        : new(name, "Get the current date and time through the approved local MCP server.", new { type = "object", properties = new { timezone = new { type = "string" } }, additionalProperties = false });
    public Task<string> ExecuteAsync(Guid userId, JsonElement arguments, CancellationToken token) => client.CallAsync(name, arguments, token);
}

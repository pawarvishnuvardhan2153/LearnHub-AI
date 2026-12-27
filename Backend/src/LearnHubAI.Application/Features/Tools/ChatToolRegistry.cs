using System.Globalization;
using System.Text.Json;
using LearnHubAI.Application.Abstractions.Conversations;
using LearnHubAI.Application.Features.Documents;
using LearnHubAI.Application.Features.Semantic;

namespace LearnHubAI.Application.Features.Tools;

public sealed class ChatToolRegistry(IEnumerable<IChatTool> tools)
{
    private readonly Dictionary<string, IChatTool> registered = tools.ToDictionary(x => x.Definition.Name, StringComparer.Ordinal);
    public IReadOnlyList<ToolDefinition> Definitions => registered.Values.Select(x => x.Definition).ToArray();
    public bool TryGet(string name, out IChatTool? tool) => registered.TryGetValue(name, out tool);
}

public static class ToolArguments
{
    public static void Only(JsonElement root, params string[] allowed)
    {
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Any(x => !allowed.Contains(x.Name, StringComparer.Ordinal)))
            throw new ArgumentException("Invalid tool arguments.");
    }
    public static string? String(JsonElement root, string name, int maxLength, bool required = false)
    {
        if (!root.TryGetProperty(name, out var item)) { if (required) throw new ArgumentException("Missing tool argument."); return null; }
        if (item.ValueKind != JsonValueKind.String) throw new ArgumentException("Invalid tool argument.");
        var value = item.GetString()?.Trim();
        if ((required && string.IsNullOrWhiteSpace(value)) || value?.Length > maxLength) throw new ArgumentException("Invalid tool argument.");
        return value;
    }
}

public sealed class CalculateTool : IChatTool
{
    public ToolDefinition Definition => new("calculate", "Evaluate basic arithmetic.", new { type = "object", properties = new { expression = new { type = "string" } }, required = new[] { "expression" }, additionalProperties = false });
    public Task<string> ExecuteAsync(Guid userId, JsonElement args, CancellationToken token)
    {
        ToolArguments.Only(args, "expression");
        var expression = ToolArguments.String(args, "expression", 200, true)!;
        var parser = new Arithmetic(expression);
        return Task.FromResult(parser.Parse().ToString(CultureInfo.InvariantCulture));
    }
    private sealed class Arithmetic(string text)
    {
        private int index;
        public decimal Parse() { var result = Sum(); Skip(); if (index != text.Length) throw new ArgumentException("Invalid expression."); return result; }
        private decimal Sum() { var value = Product(); while (true) { Skip(); if (Take('+')) value = checked(value + Product()); else if (Take('-')) value = checked(value - Product()); else return value; } }
        private decimal Product() { var value = Atom(); while (true) { Skip(); if (Take('*')) value = checked(value * Atom()); else if (Take('/')) { var divisor = Atom(); if (divisor == 0) throw new ArgumentException("Division by zero."); value /= divisor; } else return value; } }
        private decimal Atom() { Skip(); if (Take('+')) return Atom(); if (Take('-')) return -Atom(); if (Take('(')) { var value = Sum(); Skip(); if (!Take(')')) throw new ArgumentException("Invalid expression."); return value; } var start = index; while (index < text.Length && (char.IsAsciiDigit(text[index]) || text[index] == '.')) index++; if (start == index || !decimal.TryParse(text[start..index], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)) throw new ArgumentException("Invalid expression."); return number; }
        private bool Take(char value) { if (index >= text.Length || text[index] != value) return false; index++; return true; }
        private void Skip() { while (index < text.Length && char.IsWhiteSpace(text[index])) index++; }
    }
}

public sealed class DateTimeTool : IChatTool
{
    public ToolDefinition Definition => new("get_current_datetime", "Get the current date and time in a timezone.", new { type = "object", properties = new { timezone = new { type = "string" } }, additionalProperties = false });
    public Task<string> ExecuteAsync(Guid userId, JsonElement args, CancellationToken token)
    {
        ToolArguments.Only(args, "timezone");
        var zone = ToolArguments.String(args, "timezone", 100) ?? "UTC";
        try { var info = TimeZoneInfo.FindSystemTimeZoneById(zone); return Task.FromResult(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, info).ToString("O")); }
        catch (TimeZoneNotFoundException) { throw new ArgumentException("Invalid timezone."); }
    }
}

public sealed class ListMyDocumentsTool(DocumentService documents) : IChatTool
{
    public ToolDefinition Definition => new("list_my_documents", "List my document names and IDs.", new { type = "object", properties = new { }, additionalProperties = false });
    public async Task<string> ExecuteAsync(Guid userId, JsonElement args, CancellationToken token)
    { ToolArguments.Only(args); return JsonSerializer.Serialize((await documents.ListAsync(userId, token)).Take(20).Select(x => new { x.Id, x.FileName, x.PageCount })); }
}

public sealed class ListMyConversationsTool(IConversationStore conversations) : IChatTool
{
    public ToolDefinition Definition => new("list_my_conversations", "List my conversation titles and IDs.", new { type = "object", properties = new { }, additionalProperties = false });
    public async Task<string> ExecuteAsync(Guid userId, JsonElement args, CancellationToken token)
    { ToolArguments.Only(args); return JsonSerializer.Serialize((await conversations.ListAsync(userId, 1, 20, token)).Items.Select(x => new { x.Id, x.Title })); }
}

public sealed class SearchMyDocumentsTool(SemanticService search) : IChatTool
{
    public ToolDefinition Definition => new("search_my_documents", "Search my indexed documents for short passages.", new { type = "object", properties = new { query = new { type = "string" }, topK = new { type = "integer" } }, required = new[] { "query" }, additionalProperties = false });
    public async Task<string> ExecuteAsync(Guid userId, JsonElement args, CancellationToken token)
    {
        ToolArguments.Only(args, "query", "topK");
        var query = ToolArguments.String(args, "query", 500, true)!;
        var topK = 5;
        if (args.TryGetProperty("topK", out var count)) { if (count.ValueKind != JsonValueKind.Number || !count.TryGetInt32(out topK)) throw new ArgumentException("Invalid topK."); }
        if (topK is < 1 or > 5) throw new ArgumentException("Invalid topK.");
        var hits = await search.SearchAsync(userId, new(query, topK), token);
        return JsonSerializer.Serialize(hits.Results.Select(x => new { x.DocumentId, x.FileName, x.PageNumber, excerpt = x.Content[..Math.Min(500, x.Content.Length)], x.Similarity }));
    }
}

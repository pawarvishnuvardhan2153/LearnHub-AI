using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using LearnHubAI.Domain.Entities;

namespace LearnHubAI.Application.Features.Tools;

public sealed record ToolStreamEvent(string Type, string? Content = null, ToolActivity? Activity = null);

public sealed class ToolCallingOrchestrator(IToolChatProvider provider, ChatToolRegistry registry, IToolAuditStore audit)
{
    public async IAsyncEnumerable<ToolStreamEvent> RunAsync(Guid userId, Guid messageId, IReadOnlyList<object> initialMessages, bool ragMode,
        [EnumeratorCancellation] CancellationToken token)
    {
        var messages = initialMessages.ToList();
        var allowed = registry.Definitions.Where(x => !ragMode || x.Name is "calculate" or "get_current_datetime" or "mcp_calculate" or "mcp_get_current_datetime").ToArray();
        var total = 0;
        for (var round = 0; round < 3; round++)
        {
            token.ThrowIfCancellationRequested();
            var choice = await provider.SelectAsync(messages, allowed, token);
            if (choice.Calls.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(choice.Content)) yield return new("delta", choice.Content);
                yield break;
            }
            if (choice.Calls.Count > 5 - total) throw new InvalidOperationException("Tool execution limit reached.");
            messages.Add(choice.AssistantMessage);
            foreach (var call in choice.Calls)
            {
                token.ThrowIfCancellationRequested();
                var id = Guid.NewGuid();
                var name = call.Name.Length <= 80 ? call.Name : "unknown";
                var entry = new ToolExecution(id, userId, messageId, name, "running", 0, DateTimeOffset.UtcNow);
                await audit.StartAsync(entry, token);
                yield return new("tool_started", Activity: new(id, name, "running", 0));
                var timer = Stopwatch.StartNew();
                var status = "completed";
                string result;
                try
                {
                    if (call.Arguments.Length > 2048 || !allowed.Any(x => x.Name == call.Name) || !registry.TryGet(call.Name, out var tool) || tool is null)
                        throw new ArgumentException("Tool unavailable.");
                    using var args = JsonDocument.Parse(call.Arguments);
                    if (args.RootElement.ValueKind != JsonValueKind.Object || args.RootElement.TryGetProperty("userId", out _)) throw new ArgumentException("Invalid tool arguments.");
                    result = await tool.ExecuteAsync(userId, args.RootElement, token);
                    if (result.Length > 4000) result = result[..4000];
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    timer.Stop();
                    using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await audit.FinishAsync(id, "failed", timer.ElapsedMilliseconds, cleanup.Token);
                    throw;
                }
                catch (Exception) { status = "failed"; result = "{\"error\":\"Tool request could not be completed.\"}"; }
                timer.Stop();
                using (var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5))) await audit.FinishAsync(id, status, timer.ElapsedMilliseconds, cleanup.Token);
                yield return new("tool_finished", Activity: new(id, name, status, timer.ElapsedMilliseconds));
                messages.Add(new { role = "tool", tool_call_id = call.Id, content = result });
                total++;
            }
        }
        await foreach (var chunk in provider.StreamFinalAsync(messages, token).WithCancellation(token)) yield return new("delta", chunk);
    }
}

using System.Text.Json;
using LearnHubAI.Domain.Entities;

namespace LearnHubAI.Application.Features.Tools;

public sealed record ToolDefinition(string Name, string Description, object Parameters);
public sealed record ProposedToolCall(string Id, string Name, string Arguments);
public sealed record ToolSelection(string? Content, IReadOnlyList<ProposedToolCall> Calls, JsonElement AssistantMessage);
public sealed record ToolActivity(Guid ExecutionId, string ToolName, string Status, long DurationMs);

public interface IToolChatProvider
{
    Task<ToolSelection> SelectAsync(IReadOnlyList<object> messages, IReadOnlyList<ToolDefinition> definitions, CancellationToken token);
    IAsyncEnumerable<string> StreamFinalAsync(IReadOnlyList<object> messages, CancellationToken token);
}

public interface IToolAuditStore
{
    Task StartAsync(ToolExecution execution, CancellationToken token);
    Task FinishAsync(Guid executionId, string status, long durationMs, CancellationToken token);
    Task<IReadOnlyList<ToolExecution>> ListAsync(Guid userId, IReadOnlyCollection<Guid> messageIds, CancellationToken token);
}

public interface IChatTool
{
    ToolDefinition Definition { get; }
    Task<string> ExecuteAsync(Guid userId, JsonElement arguments, CancellationToken token);
}

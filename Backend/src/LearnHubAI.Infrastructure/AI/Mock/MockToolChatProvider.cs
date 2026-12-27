using System.Text.Json;
using LearnHubAI.Application.Features.Tools;

namespace LearnHubAI.Infrastructure.AI.Mock;

public sealed class MockToolChatProvider : IToolChatProvider
{
    public Task<ToolSelection> SelectAsync(IReadOnlyList<object> messages, IReadOnlyList<ToolDefinition> definitions, CancellationToken token)
    {
        using var json = JsonDocument.Parse("{\"role\":\"assistant\",\"content\":\"Mock answer.\"}");
        return Task.FromResult(new ToolSelection("Mock answer.", [], json.RootElement.Clone()));
    }
    public async IAsyncEnumerable<string> StreamFinalAsync(IReadOnlyList<object> messages, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    { await Task.Yield(); yield return "Mock answer."; }
}

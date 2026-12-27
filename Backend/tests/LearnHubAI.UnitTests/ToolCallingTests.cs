using System.Text.Json;
using LearnHubAI.Application.Features.Tools;
using LearnHubAI.Domain.Entities;

namespace LearnHubAI.UnitTests;

public sealed class ToolCallingTests
{
    [Theory]
    [InlineData("125 * 48", "6000")]
    [InlineData("2 + 3 * 4", "14")]
    [InlineData("(2 + 3) * 4", "20")]
    public async Task CalculatorParsesArithmetic(string expression, string expected)
    {
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(new { expression }));
        Assert.Equal(expected, await new CalculateTool().ExecuteAsync(Guid.NewGuid(), json.RootElement, CancellationToken.None));
    }

    [Fact]
    public async Task CalculatorRejectsInvalidAndDivisionByZero()
    {
        using var zero = JsonDocument.Parse("{\"expression\":\"1 / 0\"}");
        using var invalid = JsonDocument.Parse("{\"expression\":\"Console.WriteLine(1)\"}");
        await Assert.ThrowsAsync<ArgumentException>(() => new CalculateTool().ExecuteAsync(Guid.NewGuid(), zero.RootElement, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => new CalculateTool().ExecuteAsync(Guid.NewGuid(), invalid.RootElement, CancellationToken.None));
    }

    [Fact]
    public async Task TimezoneRejectsInvalidIdentifier()
    {
        using var json = JsonDocument.Parse("{\"timezone\":\"not-a-timezone\"}");
        await Assert.ThrowsAsync<ArgumentException>(() => new DateTimeTool().ExecuteAsync(Guid.NewGuid(), json.RootElement, CancellationToken.None));
    }

    [Fact]
    public async Task OrchestratorPreservesToolCallIdsAndAuditsActivity()
    {
        var provider = new FakeToolProvider();
        var audit = new FakeAudit();
        var orchestrator = new ToolCallingOrchestrator(provider, new ChatToolRegistry([new CalculateTool()]), audit);
        var events = new List<ToolStreamEvent>();
        await foreach (var item in orchestrator.RunAsync(Guid.NewGuid(), Guid.NewGuid(), [new { role = "user", content = "Calculate 2+2" }], false, CancellationToken.None)) events.Add(item);
        Assert.Equal(new[] { "tool_started", "tool_finished", "delta" }, events.Select(x => x.Type));
        Assert.Equal("completed", events[1].Activity!.Status);
        Assert.Equal("The answer is 4.", events[2].Content);
        Assert.Equal("call_1", provider.LastToolResultId);
        Assert.Single(audit.Rows);
    }

    private sealed class FakeToolProvider : IToolChatProvider
    {
        private int calls;
        public string? LastToolResultId { get; private set; }
        public Task<ToolSelection> SelectAsync(IReadOnlyList<object> messages, IReadOnlyList<ToolDefinition> definitions, CancellationToken token)
        {
            calls++;
            if (calls == 1)
            {
                using var json = JsonDocument.Parse("{\"role\":\"assistant\",\"tool_calls\":[{\"id\":\"call_1\",\"type\":\"function\",\"function\":{\"name\":\"calculate\",\"arguments\":\"{\\\"expression\\\":\\\"2+2\\\"}\"}}]}");
                return Task.FromResult(new ToolSelection(null, [new("call_1", "calculate", "{\"expression\":\"2+2\"}")], json.RootElement.Clone()));
            }
            using var result = JsonSerializer.SerializeToDocument(messages[^1]);
            LastToolResultId = result.RootElement.GetProperty("tool_call_id").GetString();
            using var answer = JsonDocument.Parse("{\"role\":\"assistant\",\"content\":\"The answer is 4.\"}");
            return Task.FromResult(new ToolSelection("The answer is 4.", [], answer.RootElement.Clone()));
        }
        public async IAsyncEnumerable<string> StreamFinalAsync(IReadOnlyList<object> messages, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token) { await Task.Yield(); yield break; }
    }

    private sealed class FakeAudit : IToolAuditStore
    {
        public List<ToolExecution> Rows { get; } = [];
        public Task StartAsync(ToolExecution execution, CancellationToken token) { Rows.Add(execution); return Task.CompletedTask; }
        public Task FinishAsync(Guid id, string status, long durationMs, CancellationToken token) { Rows.Single(x => x.Id == id).Finish(status, durationMs); return Task.CompletedTask; }
        public Task<IReadOnlyList<ToolExecution>> ListAsync(Guid userId, IReadOnlyCollection<Guid> messageIds, CancellationToken token) => Task.FromResult<IReadOnlyList<ToolExecution>>([]);
    }
}

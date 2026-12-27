using LearnHubAI.Application.Abstractions.AI;
using LearnHubAI.Application.Features.Chat;
using LearnHubAI.Domain.Entities;
using LearnHubAI.Infrastructure.AI.Mock;

namespace LearnHubAI.UnitTests;

public sealed class ChatServiceTests
{
    private static ChatRequest Valid(params ClientChatMessage[] messages) => new(messages);

    [Fact]
    public void AcceptsValidUserMessageAndAddsSystemPrompt()
    {
        var service = new ChatService(new CapturingProvider());
        var result = service.Validate(Valid(new ClientChatMessage("user", "Hello")));
        Assert.Equal(2, result.Count);
        Assert.Equal("System", result[0].Role.ToString());
    }

    [Fact] public void RejectsEmptyMessages() => Assert.Throws<ChatValidationException>(() => new ChatService(new CapturingProvider()).Validate(new(null)));
    [Fact] public void RejectsSystemRole() => Assert.Throws<ChatValidationException>(() => new ChatService(new CapturingProvider()).Validate(Valid(new ClientChatMessage("system", "No"))));
    [Fact] public void RejectsUnknownAndNumericRoles() => Assert.Throws<ChatValidationException>(() => new ChatService(new CapturingProvider()).Validate(Valid(new ClientChatMessage("0", "No"))));
    [Fact] public void RejectsOversizedContent() => Assert.Throws<ChatValidationException>(() => new ChatService(new CapturingProvider()).Validate(Valid(new ClientChatMessage("user", new string('x', 4001)))));
    [Fact] public void RejectsHistoryBeyondLimit() => Assert.Throws<ChatValidationException>(() => new ChatService(new CapturingProvider()).Validate(new(Enumerable.Repeat(new ClientChatMessage("user", "x"), 21).ToArray())));

    [Fact]
    public async Task MockProviderStreamsDeterministicChunks()
    {
        var provider = new MockChatProvider();
        var chunks = new List<string>();
        await foreach (var chunk in provider.StreamAsync(Array.Empty<ChatMessage>(), CancellationToken.None)) chunks.Add(chunk);
        Assert.Equal("This is a deterministic mock response from LearnHub AI. Configure Groq to receive generated answers.", string.Concat(chunks));
    }

    [Fact]
    public async Task CancellationIsPropagated()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in new ChatService(new MockChatProvider()).StreamAsync(Valid(new ClientChatMessage("user", "Hello")), cts.Token)) { }
        });
    }

    [Fact]
    public async Task ProviderFailureIsPropagated()
    {
        var service = new ChatService(new FailingProvider());
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in service.StreamAsync(Valid(new ClientChatMessage("user", "Hello")), CancellationToken.None)) { }
        });
    }

    private sealed class CapturingProvider : IChatProvider
    {
        public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatMessage> messages, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken) { await Task.Yield(); yield return "ok"; }
    }
    private sealed class FailingProvider : IChatProvider
    {
        public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatMessage> messages, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            throw new InvalidOperationException("provider failed");
            #pragma warning disable CS0162
            yield break;
        }
    }
}

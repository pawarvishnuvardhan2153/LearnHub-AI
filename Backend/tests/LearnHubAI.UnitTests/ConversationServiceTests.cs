using System.Runtime.CompilerServices;
using System.Text;
using LearnHubAI.Application.Abstractions.AI;
using LearnHubAI.Application.Abstractions.Conversations;
using LearnHubAI.Application.Abstractions.Semantic;
using LearnHubAI.Application.Features.Semantic;
using LearnHubAI.Application.Features.Tools;
using LearnHubAI.Application.Features.Conversations;
using LearnHubAI.Domain.Entities;
using LearnHubAI.Domain.Enums;
using LearnHubAI.Infrastructure.AI.Mock;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LearnHubAI.UnitTests;

public sealed class ConversationServiceTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    [Fact]
    public async Task RagUsesSelectedDocumentsAndPersistsValidatedCitations()
    {
        var store = new FakeConversationStore();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var vectors = new FakeVectors();
        vectors.Hits.Add(new(Guid.NewGuid(), first, "one.pdf", 2, "Dependency injection supplies dependencies.", .91));
        vectors.Hits.Add(new(Guid.NewGuid(), second, "two.pdf", 3, "Interfaces allow replacement in tests.", .83));
        var provider = new StaticProvider("Use dependencies [S1] and interfaces [S2]. Unknown [S9].");
        var service = new ConversationService(store, provider, new FakeEmbeddings(), vectors, new FakeMemories(), FakeToolOrchestrator(), new FakeToolAudit(), Options.Create(new ConversationOptions()), Options.Create(new SemanticOptions()), NullLogger<ConversationService>.Instance);
        var conversation = await service.CreateAsync(UserId, null, CancellationToken.None);
        var events = await Collect(service.StreamMessageAsync(UserId, conversation.Id, "How does DI help?", "rag", [first, second], CancellationToken.None));
        Assert.Equal(new[] { "message_saved", "sources", "delta", "done" }, events.Select(x => x.Type));
        Assert.Equal(new[] { "S1", "S2" }, events[1].Sources!.Select(x => x.Label));
        Assert.DoesNotContain("[S9]", events[2].Content);
        Assert.Equal(2, store.Citations.Count);
        Assert.Equal(new[] { "S1", "S2" }, store.Citations.Select(x => x.SourceLabel));
        var details = await service.GetAsync(UserId, conversation.Id, CancellationToken.None);
        Assert.Equal(2, details!.Messages[^1].Citations!.Count);
        Assert.Contains("untrusted data", provider.LastMessages![0].Content);
    }

    [Fact]
    public async Task RagWithoutRelevantChunksSkipsProvider()
    {
        var store = new FakeConversationStore();
        var vectors = new FakeVectors();
        var provider = new StaticProvider("invented answer");
        var service = new ConversationService(store, provider, new FakeEmbeddings(), vectors, new FakeMemories(), FakeToolOrchestrator(), new FakeToolAudit(), Options.Create(new ConversationOptions()), Options.Create(new SemanticOptions()), NullLogger<ConversationService>.Instance);
        var conversation = await service.CreateAsync(UserId, null, CancellationToken.None);
        var events = await Collect(service.StreamMessageAsync(UserId, conversation.Id, "Question", "rag", [Guid.NewGuid()], CancellationToken.None));
        Assert.Null(provider.LastMessages);
        Assert.Contains("could not find", events.Single(x => x.Type == "delta").Content);
        Assert.DoesNotContain(events, x => x.Type == "sources");
    }

    [Fact]
    public async Task RagRejectsUnownedOrUnindexedSelections()
    {
        var store = new FakeConversationStore();
        var vectors = new FakeVectors { RejectDocuments = true };
        var service = new ConversationService(store, new StaticProvider(), new FakeEmbeddings(), vectors, new FakeMemories(), FakeToolOrchestrator(), new FakeToolAudit(), Options.Create(new ConversationOptions()), Options.Create(new SemanticOptions()), NullLogger<ConversationService>.Instance);
        var conversation = await service.CreateAsync(UserId, null, CancellationToken.None);
        await Assert.ThrowsAsync<ConversationNotFoundException>(async () => await Collect(service.StreamMessageAsync(UserId, conversation.Id, "Question", "rag", [Guid.NewGuid()], CancellationToken.None)));
        vectors.RejectDocuments = false;
        vectors.Unindexed = true;
        await Assert.ThrowsAsync<ConversationRequestException>(async () => await Collect(service.StreamMessageAsync(UserId, conversation.Id, "Question", "rag", [Guid.NewGuid()], CancellationToken.None)));
        Assert.Empty((await service.GetAsync(UserId, conversation.Id, CancellationToken.None))!.Messages);
    }

    [Fact]
    public async Task CreatesConversationWithDefaultTitle()
    {
        var store = new FakeConversationStore();
        var service = CreateService(store, new StaticProvider());
        var conversation = await service.CreateAsync(UserId, null, CancellationToken.None);
        Assert.Equal("New conversation", conversation.Title);
        Assert.Equal(conversation.CreatedAt, conversation.UpdatedAt);
        Assert.NotEqual(Guid.Empty, conversation.Id);
    }

    [Fact]
    public async Task ListsLoadsRenamesAndDeletesConversation()
    {
        var store = new FakeConversationStore();
        var service = CreateService(store, new StaticProvider());
        var first = await service.CreateAsync(UserId, "First", CancellationToken.None);
        await service.CreateAsync(UserId, "Second", CancellationToken.None);
        var page = await service.ListAsync(UserId, 1, 1, CancellationToken.None);
        Assert.Equal(2, page.TotalCount);
        Assert.Single(page.Items);
        Assert.Equal("Second", page.Items[0].Title);
        Assert.NotNull(await service.GetAsync(UserId, first.Id, CancellationToken.None));
        Assert.True(await service.RenameAsync(UserId, first.Id, "Renamed", CancellationToken.None));
        Assert.Equal("Renamed", (await service.GetAsync(UserId, first.Id, CancellationToken.None))!.Title);
        Assert.True(await service.DeleteAsync(UserId, first.Id, CancellationToken.None));
        Assert.Null(await service.GetAsync(UserId, first.Id, CancellationToken.None));
    }

    [Fact]
    public async Task RejectsUnknownConversationAndEmptyContent()
    {
        var service = CreateService(new FakeConversationStore(), new StaticProvider());
        await Assert.ThrowsAsync<ConversationNotFoundException>(async () => await Collect(service.StreamMessageAsync(UserId, Guid.NewGuid(), "hello", CancellationToken.None)));
        var store = new FakeConversationStore();
        var conversation = await CreateService(store, new StaticProvider()).CreateAsync(UserId, null, CancellationToken.None);
        await Assert.ThrowsAsync<ConversationRequestException>(async () => await Collect(CreateService(store, new StaticProvider()).StreamMessageAsync(UserId, conversation.Id, " ", CancellationToken.None)));
    }

    [Fact]
    public async Task StoresMessagesInSequenceAndStreamsCompletion()
    {
        var store = new FakeConversationStore();
        var provider = new StaticProvider("answer", " part");
        var service = CreateService(store, provider);
        var conversation = await service.CreateAsync(UserId, null, CancellationToken.None);
        var events = await Collect(service.StreamMessageAsync(UserId, conversation.Id, "Explain DI", CancellationToken.None));
        Assert.Equal(new[] { "message_saved", "delta", "delta", "done" }, events.Select(e => e.Type));
        var details = await service.GetAsync(UserId, conversation.Id, CancellationToken.None);
        Assert.Equal(new long[] { 1, 2 }, details!.Messages.Select(m => m.SequenceNumber));
        Assert.Equal("completed", details.Messages[1].Status);
        Assert.Equal("answer part", details.Messages[1].Content);
        Assert.Equal("Explain DI", details.Title);
        Assert.Equal(MessageRole.System, provider.LastMessages![0].Role);
    }

    [Fact]
    public async Task ConversationStreamWorksWithMockProvider()
    {
        var store = new FakeConversationStore();
        var conversation = await CreateService(store, new MockChatProvider()).CreateAsync(UserId, null, CancellationToken.None);
        var events = await Collect(CreateService(store, new MockChatProvider()).StreamMessageAsync(UserId, conversation.Id, "Teach me about C#", CancellationToken.None));
        Assert.Equal("message_saved", events[0].Type);
        Assert.Equal("done", events[^1].Type);
        Assert.Contains(events, item => item.Type == "delta");
    }

    [Fact]
    public async Task ContextTruncationKeepsNewestQuestion()
    {
        var store = new FakeConversationStore();
        var service = CreateService(store, new StaticProvider(), new ConversationOptions { MaxMessageLength = 20, MaxContextMessages = 10, MaxContextCharacters = 20, MaxOutputCharacters = 100 });
        var conversation = await service.CreateAsync(UserId, "Context", CancellationToken.None);
        store.SeedMessage(conversation.Id, ConversationMessageRole.User, "old-user", ConversationMessageStatus.Completed, 1);
        store.SeedMessage(conversation.Id, ConversationMessageRole.Assistant, "old-assistant-long", ConversationMessageStatus.Completed, 2);
        var provider = new StaticProvider();
        service = CreateService(store, provider, new ConversationOptions { MaxMessageLength = 20, MaxContextMessages = 10, MaxContextCharacters = 20, MaxOutputCharacters = 100 });
        await Collect(service.StreamMessageAsync(UserId, conversation.Id, "new question", CancellationToken.None));
        var sentContext = Assert.IsAssignableFrom<IReadOnlyList<ChatMessage>>(provider.LastMessages);
        Assert.Equal("new question", sentContext.Last().Content);
        Assert.DoesNotContain(sentContext, m => m.Content == "old-assistant-long");
    }

    [Fact]
    public async Task CancellationPersistsPartialAssistantResponse()
    {
        var store = new FakeConversationStore();
        using var cancellation = new CancellationTokenSource();
        var service = CreateService(store, new CancelingProvider(cancellation));
        var conversation = await service.CreateAsync(UserId, null, CancellationToken.None);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await Collect(service.StreamMessageAsync(UserId, conversation.Id, "question", cancellation.Token)));
        var details = await service.GetAsync(UserId, conversation.Id, CancellationToken.None);
        Assert.Equal("cancelled", details!.Messages[1].Status);
        Assert.Equal("partial", details.Messages[1].Content);
    }

    [Fact]
    public async Task ProviderFailurePersistsPartialResponseAndFailedStatus()
    {
        var store = new FakeConversationStore();
        var service = CreateService(store, new FailingProvider());
        var conversation = await service.CreateAsync(UserId, null, CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await Collect(service.StreamMessageAsync(UserId, conversation.Id, "question", CancellationToken.None)));
        var details = await service.GetAsync(UserId, conversation.Id, CancellationToken.None);
        Assert.Equal("failed", details!.Messages[1].Status);
        Assert.Equal("partial", details.Messages[1].Content);
    }

    [Fact]
    public async Task RejectsSecondGenerationWhileOneIsActive()
    {
        var store = new FakeConversationStore();
        var conversation = await CreateService(store, new StaticProvider()).CreateAsync(UserId, null, CancellationToken.None);
        await store.StartTurnAsync(UserId, conversation.Id, "first", 10, DateTimeOffset.UtcNow, CancellationToken.None);
        var service = CreateService(store, new StaticProvider());
        await Assert.ThrowsAsync<ConversationGenerationInProgressException>(async () => await Collect(service.StreamMessageAsync(UserId, conversation.Id, "second", CancellationToken.None)));
    }

    private static ConversationService CreateService(FakeConversationStore store, IChatProvider provider, ConversationOptions? options = null) =>
        new(store, provider, new FakeEmbeddings(), new FakeVectors(), new FakeMemories(), FakeToolOrchestrator(), new FakeToolAudit(), Options.Create(options ?? new ConversationOptions()), Options.Create(new SemanticOptions()), NullLogger<ConversationService>.Instance);

    private static ToolCallingOrchestrator FakeToolOrchestrator() => new(new FakeToolProvider(), new ChatToolRegistry([new CalculateTool()]), new FakeToolAudit());

    private sealed class FakeToolProvider : IToolChatProvider
    {
        public Task<ToolSelection> SelectAsync(IReadOnlyList<object> messages, IReadOnlyList<ToolDefinition> definitions, CancellationToken token) => throw new NotSupportedException();
        public IAsyncEnumerable<string> StreamFinalAsync(IReadOnlyList<object> messages, CancellationToken token) => throw new NotSupportedException();
    }

    private sealed class FakeToolAudit : IToolAuditStore
    {
        public Task StartAsync(ToolExecution execution, CancellationToken token) => Task.CompletedTask;
        public Task FinishAsync(Guid id, string status, long durationMs, CancellationToken token) => Task.CompletedTask;
        public Task<IReadOnlyList<ToolExecution>> ListAsync(Guid userId, IReadOnlyCollection<Guid> messageIds, CancellationToken token) => Task.FromResult<IReadOnlyList<ToolExecution>>([]);
    }

    private static async Task<List<ConversationStreamEvent>> Collect(IAsyncEnumerable<ConversationStreamEvent> events)
    {
        var result = new List<ConversationStreamEvent>();
        await foreach (var item in events) result.Add(item);
        return result;
    }

    private sealed class StaticProvider(params string[] chunks) : IChatProvider
    {
        public IReadOnlyList<ChatMessage>? LastMessages { get; private set; }
        public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatMessage> messages, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            LastMessages = messages;
            foreach (var chunk in chunks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
                yield return chunk;
            }
        }
    }

    private sealed class CancelingProvider(CancellationTokenSource source) : IChatProvider
    {
        public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatMessage> messages, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return "partial";
            await Task.Yield();
            await source.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private sealed class FailingProvider : IChatProvider
    {
        public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatMessage> messages, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return "partial";
            await Task.Yield();
            throw new InvalidOperationException("provider failed");
        }
    }

    private sealed class FakeConversationStore : IConversationStore
    {
        private readonly Dictionary<Guid, Conversation> conversations = [];
        public List<MessageCitation> Citations { get; } = [];

        public Task<Conversation> CreateAsync(Conversation conversation, CancellationToken cancellationToken)
        {
            conversations.Add(conversation.Id, conversation);
            return Task.FromResult(conversation);
        }
        public Task<ConversationPage> ListAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken)
        {
            var ordered = conversations.Values.Where(c => c.UserId == userId).OrderByDescending(c => c.UpdatedAt).ToArray();
            return Task.FromResult(new ConversationPage(ordered.Skip((page - 1) * pageSize).Take(pageSize).ToArray(), ordered.Length));
        }
        public Task<Conversation?> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken) => Task.FromResult(conversations.GetValueOrDefault(id) is { } c && c.UserId == userId ? c : null);
        public Task<bool> RenameAsync(Guid userId, Guid id, string title, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (!conversations.TryGetValue(id, out var conversation) || conversation.UserId != userId) return Task.FromResult(false);
            conversation.Rename(title, now);
            return Task.FromResult(true);
        }
        public Task<bool> DeleteAsync(Guid userId, Guid id, CancellationToken cancellationToken) => Task.FromResult(conversations.GetValueOrDefault(id)?.UserId == userId && conversations.Remove(id));
        public Task<ConversationTurnStart?> StartTurnAsync(Guid userId, Guid id, string content, int contextMessageLimit, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (!conversations.TryGetValue(id, out var conversation) || conversation.UserId != userId) return Task.FromResult<ConversationTurnStart?>(null);
            if (conversation.Messages.Any(m => m.Role == ConversationMessageRole.Assistant && m.Status == ConversationMessageStatus.Streaming)) throw new ConversationGenerationInProgressException();
            var sequence = conversation.Messages.Select(m => m.SequenceNumber).DefaultIfEmpty(0).Max();
            if (conversation.Title == "New conversation" && !conversation.Messages.Any(m => m.Role == ConversationMessageRole.User))
                conversation.Rename(string.Join(' ', content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Take(60).Aggregate(new StringBuilder(), (b, c) => b.Append(c)).ToString(), now);
            else conversation.Touch(now);
            var user = new ConversationMessage(Guid.NewGuid(), id, ConversationMessageRole.User, content, ConversationMessageStatus.Completed, sequence + 1, now);
            var assistant = new ConversationMessage(Guid.NewGuid(), id, ConversationMessageRole.Assistant, "", ConversationMessageStatus.Streaming, sequence + 2, now);
            conversation.Messages.Add(user);
            conversation.Messages.Add(assistant);
            var context = conversation.Messages.Where(m => m.Status == ConversationMessageStatus.Completed).OrderBy(m => m.SequenceNumber).TakeLast(contextMessageLimit).ToArray();
            return Task.FromResult<ConversationTurnStart?>(new(user.Id, assistant.Id, context));
        }
        public Task FinishAssistantMessageAsync(Guid userId, Guid conversationId, Guid assistantMessageId, string content, ConversationMessageStatus status, DateTimeOffset now, CancellationToken cancellationToken, IReadOnlyList<MessageCitation>? citations = null)
        {
            if (conversations.TryGetValue(conversationId, out var conversation) && conversation.UserId == userId)
            {
                var message = conversation.Messages.SingleOrDefault(m => m.Id == assistantMessageId);
                message?.Finish(content, status);
                if (citations is not null && message is not null) foreach (var citation in citations) { Citations.Add(citation); message.Citations.Add(citation); }
                conversation.Touch(now);
            }
            return Task.CompletedTask;
        }
        public Task<int> FailAbandonedGenerationsAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);
        public void SeedMessage(Guid id, ConversationMessageRole role, string content, ConversationMessageStatus status, long sequence) =>
            conversations[id].Messages.Add(new ConversationMessage(Guid.NewGuid(), id, role, content, status, sequence, DateTimeOffset.UtcNow));
    }

    private sealed class FakeEmbeddings : IEmbeddingService
    {
        public string ModelId => "fake-model";
        public int Dimensions => 384;
        public int MaxInputTokens => 256;
        public int CountTokens(string value) => value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length + 2;
        public Task<float[]> EmbedAsync(string value, CancellationToken token) => Task.FromResult(new float[384]);
    }

    private sealed class FakeMemories : IUserMemoryReader
    {
        public Task<IReadOnlyList<string>> GetEnabledAsync(Guid userId, CancellationToken token) => Task.FromResult<IReadOnlyList<string>>([]);
    }

    private sealed class FakeVectors : IVectorSearchRepository
    {
        public List<SemanticSearchHit> Hits { get; } = [];
        public bool RejectDocuments { get; set; }
        public bool Unindexed { get; set; }
        public Task<IndexClaimResult> TryClaimAsync(Guid userId, Guid documentId, Guid attemptId, CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyList<IndexPage>> LoadPagesAsync(Guid userId, Guid documentId, CancellationToken token) => throw new NotSupportedException();
        public Task PublishAsync(Guid userId, Guid documentId, Guid attemptId, string modelId, IReadOnlyList<DocumentChunk> chunks, CancellationToken token) => throw new NotSupportedException();
        public Task FailAsync(Guid userId, Guid documentId, Guid attemptId, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentIndexStatusDto?> GetStatusAsync(Guid userId, Guid documentId, CancellationToken token) => throw new NotSupportedException();
        public Task<bool> OwnedDocumentExistsAsync(Guid userId, Guid documentId, CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyList<SemanticSearchHit>> SearchAsync(Guid userId, Guid? documentId, float[] embedding, string modelId, int topK, CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyList<SemanticSearchHit>> SearchSelectedAsync(Guid userId, IReadOnlyCollection<Guid> documentIds, float[] embedding, string modelId, int topK, CancellationToken token) => Task.FromResult<IReadOnlyList<SemanticSearchHit>>(Hits.Where(x => documentIds.Contains(x.DocumentId)).Take(topK).ToArray());
        public Task<IReadOnlyDictionary<Guid, string>> GetDocumentIndexStatusesAsync(Guid userId, IReadOnlyCollection<Guid> documentIds, CancellationToken token) => Task.FromResult<IReadOnlyDictionary<Guid, string>>(RejectDocuments ? new Dictionary<Guid, string>() : documentIds.ToDictionary(x => x, _ => Unindexed ? "" : "fake-model"));
        public Task<int> RecoverAbandonedAsync(CancellationToken token) => Task.FromResult(0);
    }
}

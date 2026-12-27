using LearnHubAI.Domain.Entities;

namespace LearnHubAI.Application.Abstractions.Conversations;

public sealed record ConversationPage(IReadOnlyList<Conversation> Items, int TotalCount);
public sealed record ConversationTurnStart(Guid UserMessageId, Guid AssistantMessageId, IReadOnlyList<ConversationMessage> ContextMessages);

public sealed class ConversationGenerationInProgressException : Exception
{
    public ConversationGenerationInProgressException() : base("A response is already being generated for this conversation.") { }
}

public interface IConversationStore
{
    Task<Conversation> CreateAsync(Conversation conversation, CancellationToken cancellationToken);
    Task<ConversationPage> ListAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken);
    Task<Conversation?> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken);
    Task<bool> RenameAsync(Guid userId, Guid id, string title, DateTimeOffset now, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(Guid userId, Guid id, CancellationToken cancellationToken);
    Task<ConversationTurnStart?> StartTurnAsync(Guid userId, Guid id, string content, int contextMessageLimit, DateTimeOffset now, CancellationToken cancellationToken);
    Task FinishAssistantMessageAsync(Guid userId, Guid conversationId, Guid assistantMessageId, string content, ConversationMessageStatus status, DateTimeOffset now, CancellationToken cancellationToken, IReadOnlyList<MessageCitation>? citations = null);
    Task<int> FailAbandonedGenerationsAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

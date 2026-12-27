namespace LearnHubAI.Domain.Entities;

public enum ConversationMessageRole { User, Assistant }
public enum ConversationMessageStatus { Streaming, Completed, Cancelled, Failed }

public sealed class ConversationMessage
{
    private ConversationMessage() { }

    public ConversationMessage(Guid id, Guid conversationId, ConversationMessageRole role, string content, ConversationMessageStatus status, long sequenceNumber, DateTimeOffset createdAt)
    {
        Id = id;
        ConversationId = conversationId;
        Role = role;
        Content = content;
        Status = status;
        SequenceNumber = sequenceNumber;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid ConversationId { get; private set; }
    public Conversation? Conversation { get; private set; }
    public ConversationMessageRole Role { get; private set; }
    public string Content { get; private set; } = "";
    public ConversationMessageStatus Status { get; private set; }
    public long SequenceNumber { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public ICollection<MessageCitation> Citations { get; } = new List<MessageCitation>();

    public void Finish(string content, ConversationMessageStatus status)
    {
        Content = content;
        Status = status;
    }
}

namespace LearnHubAI.Domain.Entities;

public sealed class Conversation
{
    private Conversation() { }

    public Conversation(Guid id, string title, DateTimeOffset createdAt)
    {
        Id = id;
        Title = title;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid? UserId { get; private set; }
    public string Title { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public ICollection<ConversationMessage> Messages { get; } = new List<ConversationMessage>();

    public void Rename(string title, DateTimeOffset updatedAt)
    {
        Title = title;
        UpdatedAt = updatedAt;
    }

    public void Touch(DateTimeOffset updatedAt) => UpdatedAt = updatedAt;
    public void AssignOwner(Guid userId) => UserId = userId;
}

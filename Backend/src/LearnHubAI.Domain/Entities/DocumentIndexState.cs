namespace LearnHubAI.Domain.Entities;

public sealed class DocumentIndexState
{
    private DocumentIndexState() { }

    public DocumentIndexState(Guid documentId, DateTimeOffset createdAt)
    {
        DocumentId = documentId;
        UpdatedAt = createdAt;
    }

    public Guid DocumentId { get; private set; }
    public Guid? ActiveGenerationId { get; private set; }
    public Guid? InProgressAttemptId { get; private set; }
    public string? ActiveModel { get; private set; }
    public int ChunkCount { get; private set; }
    public bool LastAttemptFailed { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
}

namespace LearnHubAI.Domain.Entities;

public sealed class MessageCitation
{
    private MessageCitation() { }

    public MessageCitation(Guid id, Guid messageId, Guid? documentId, Guid? chunkId, string sourceLabel,
        string fileName, int pageNumber, string excerpt, double similarity, DateTimeOffset createdAt)
    {
        Id = id;
        MessageId = messageId;
        DocumentId = documentId;
        ChunkId = chunkId;
        SourceLabel = sourceLabel;
        FileName = fileName;
        PageNumber = pageNumber;
        Excerpt = excerpt;
        Similarity = similarity;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid MessageId { get; private set; }
    public Guid? DocumentId { get; private set; }
    public Guid? ChunkId { get; private set; }
    public string SourceLabel { get; private set; } = "";
    public string FileName { get; private set; } = "";
    public int PageNumber { get; private set; }
    public string Excerpt { get; private set; } = "";
    public double Similarity { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}

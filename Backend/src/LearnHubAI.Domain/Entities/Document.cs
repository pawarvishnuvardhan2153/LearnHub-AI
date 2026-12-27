namespace LearnHubAI.Domain.Entities;

public enum DocumentStatus { Ready }

public sealed class Document
{
    private Document() { }

    public Document(Guid id, Guid userId, string fileName, string contentType, long sizeBytes, DateTimeOffset createdAt)
    {
        Id = id;
        UserId = userId;
        FileName = fileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Status = DocumentStatus.Ready;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string FileName { get; private set; } = "";
    public string ContentType { get; private set; } = "";
    public long SizeBytes { get; private set; }
    public DocumentStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public ICollection<DocumentPage> Pages { get; } = new List<DocumentPage>();
}

namespace LearnHubAI.Domain.Entities;

public sealed class DocumentPage
{
    private DocumentPage() { }

    public DocumentPage(Guid id, Guid documentId, int pageNumber, string content)
    {
        Id = id;
        DocumentId = documentId;
        PageNumber = pageNumber;
        Content = content;
    }

    public Guid Id { get; private set; }
    public Guid DocumentId { get; private set; }
    public Document Document { get; private set; } = null!;
    public int PageNumber { get; private set; }
    public string Content { get; private set; } = "";
}

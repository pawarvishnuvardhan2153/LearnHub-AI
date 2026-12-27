namespace LearnHubAI.Domain.Entities;

public sealed class DocumentChunk
{
    private DocumentChunk() { }

    public DocumentChunk(Guid id, Guid documentId, Guid documentPageId, Guid generationId, int chunkIndex,
        string content, float[] embedding, string embeddingModel, DateTimeOffset createdAt)
    {
        Id = id;
        DocumentId = documentId;
        DocumentPageId = documentPageId;
        GenerationId = generationId;
        ChunkIndex = chunkIndex;
        Content = content;
        Embedding = (float[])embedding.Clone();
        EmbeddingModel = embeddingModel;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid DocumentId { get; private set; }
    public Guid DocumentPageId { get; private set; }
    public Guid GenerationId { get; private set; }
    public int ChunkIndex { get; private set; }
    public string Content { get; private set; } = "";
    public float[] Embedding { get; private set; } = [];
    public string EmbeddingModel { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
}

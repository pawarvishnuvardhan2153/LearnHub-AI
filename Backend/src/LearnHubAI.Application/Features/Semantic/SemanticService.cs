using LearnHubAI.Application.Abstractions.Semantic;
using LearnHubAI.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LearnHubAI.Application.Features.Semantic;

public sealed class SemanticService(IVectorSearchRepository repository, IEmbeddingService embeddings, ITextChunker chunker,
    IndexingGate gate, IOptions<SemanticOptions> options, ILogger<SemanticService> logger)
{
    private readonly SemanticOptions settings = options.Value;

    public async Task<IndexDocumentResponse> IndexAsync(Guid userId, Guid documentId, CancellationToken cancellationToken)
    {
        var attempt = Guid.NewGuid();
        var claim = await repository.TryClaimAsync(userId, documentId, attempt, cancellationToken);
        if (claim == IndexClaimResult.NotFound) throw new DocumentIndexNotFoundException();
        if (claim == IndexClaimResult.InProgress) throw new DocumentIndexInProgressException();

        var published = false;
        try
        {
            using var slot = await gate.EnterAsync(cancellationToken);
            var pages = await repository.LoadPagesAsync(userId, documentId, cancellationToken);
            var drafts = chunker.Chunk(pages, cancellationToken);
            if (drafts.Count == 0) throw new SemanticRequestException("The document has no usable text to index.");
            var now = DateTimeOffset.UtcNow;
            var chunks = new List<DocumentChunk>(drafts.Count);
            foreach (var draft in drafts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var vector = await embeddings.EmbedAsync(draft.Content, cancellationToken);
                if (vector.Length != SemanticOptions.ModelDimensions || vector.Any(x => !float.IsFinite(x)))
                    throw new EmbeddingModelUnavailableException("The embedding model returned an invalid vector.");
                chunks.Add(new DocumentChunk(Guid.NewGuid(), documentId, draft.DocumentPageId, attempt, draft.ChunkIndex,
                    draft.Content, vector, embeddings.ModelId, now));
            }
            await repository.PublishAsync(userId, documentId, attempt, embeddings.ModelId, chunks, cancellationToken);
            published = true;
            return new(documentId, chunks.Count, "indexed");
        }
        finally
        {
            if (!published)
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try { await repository.FailAsync(userId, documentId, attempt, cleanup.Token); }
                catch (Exception) { logger.LogWarning("Could not clear failed indexing attempt for document {DocumentId}.", documentId); }
            }
        }
    }

    public Task<DocumentIndexStatusDto?> GetStatusAsync(Guid userId, Guid documentId, CancellationToken cancellationToken) =>
        repository.GetStatusAsync(userId, documentId, cancellationToken);

    public async Task<SemanticSearchResponse> SearchAsync(Guid userId, SemanticSearchRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Query)) throw new SemanticRequestException("A search query is required.");
        var query = request.Query.Trim();
        if (query.Length > settings.MaxSearchQueryCharacters) throw new SemanticRequestException("The search query is too long.");
        if (request.TopK < 1 || request.TopK > settings.MaxTopK) throw new SemanticRequestException($"topK must be between 1 and {settings.MaxTopK}.");
        if (request.DocumentId is { } documentId && !await repository.OwnedDocumentExistsAsync(userId, documentId, cancellationToken))
            throw new DocumentIndexNotFoundException();
        if (embeddings.CountTokens(query) > embeddings.MaxInputTokens) throw new SemanticRequestException("The search query exceeds the model token limit.");
        var embedding = await embeddings.EmbedAsync(query, cancellationToken);
        if (embedding.Length != SemanticOptions.ModelDimensions || embedding.Any(x => !float.IsFinite(x)))
            throw new EmbeddingModelUnavailableException("The embedding model returned an invalid vector.");
        return new(await repository.SearchAsync(userId, request.DocumentId, embedding, embeddings.ModelId, request.TopK, cancellationToken));
    }
}

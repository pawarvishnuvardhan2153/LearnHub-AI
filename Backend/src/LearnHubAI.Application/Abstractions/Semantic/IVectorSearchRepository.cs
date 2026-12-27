using LearnHubAI.Application.Features.Semantic;
using LearnHubAI.Domain.Entities;

namespace LearnHubAI.Application.Abstractions.Semantic;

public interface IVectorSearchRepository
{
    Task<IndexClaimResult> TryClaimAsync(Guid userId, Guid documentId, Guid attemptId, CancellationToken cancellationToken);
    Task<IReadOnlyList<IndexPage>> LoadPagesAsync(Guid userId, Guid documentId, CancellationToken cancellationToken);
    Task PublishAsync(Guid userId, Guid documentId, Guid attemptId, string modelId, IReadOnlyList<DocumentChunk> chunks, CancellationToken cancellationToken);
    Task FailAsync(Guid userId, Guid documentId, Guid attemptId, CancellationToken cancellationToken);
    Task<DocumentIndexStatusDto?> GetStatusAsync(Guid userId, Guid documentId, CancellationToken cancellationToken);
    Task<bool> OwnedDocumentExistsAsync(Guid userId, Guid documentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<SemanticSearchHit>> SearchAsync(Guid userId, Guid? documentId, float[] embedding, string modelId, int topK, CancellationToken cancellationToken);
    Task<IReadOnlyList<SemanticSearchHit>> SearchSelectedAsync(Guid userId, IReadOnlyCollection<Guid> documentIds, float[] embedding, string modelId, int topK, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<Guid, string>> GetDocumentIndexStatusesAsync(Guid userId, IReadOnlyCollection<Guid> documentIds, CancellationToken cancellationToken);
    Task<int> RecoverAbandonedAsync(CancellationToken cancellationToken);
}

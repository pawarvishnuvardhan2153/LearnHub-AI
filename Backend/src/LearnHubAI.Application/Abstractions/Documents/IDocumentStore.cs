using LearnHubAI.Application.Features.Documents;
using LearnHubAI.Domain.Entities;

namespace LearnHubAI.Application.Abstractions.Documents;

public interface IDocumentStore
{
    Task SaveAsync(Document document, CancellationToken cancellationToken);
    Task<IReadOnlyList<DocumentSummaryDto>> ListAsync(Guid userId, int maxItems, CancellationToken cancellationToken);
    Task<Document?> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(Guid userId, Guid id, CancellationToken cancellationToken);
}

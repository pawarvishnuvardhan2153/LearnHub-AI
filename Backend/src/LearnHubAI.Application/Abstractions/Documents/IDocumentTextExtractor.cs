using LearnHubAI.Application.Features.Documents;

namespace LearnHubAI.Application.Abstractions.Documents;

public interface IDocumentTextExtractor
{
    bool Supports(string extension);
    IReadOnlyList<ExtractedPage> Extract(byte[] bytes, DocumentOptions options, CancellationToken cancellationToken);
}

using LearnHubAI.Application.Features.Semantic;

namespace LearnHubAI.Application.Abstractions.Semantic;

public interface ITextChunker
{
    IReadOnlyList<ChunkDraft> Chunk(IReadOnlyList<IndexPage> pages, CancellationToken cancellationToken);
}

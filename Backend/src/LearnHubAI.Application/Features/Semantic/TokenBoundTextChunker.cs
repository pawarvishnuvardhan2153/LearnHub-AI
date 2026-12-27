using LearnHubAI.Application.Abstractions.Semantic;
using Microsoft.Extensions.Options;

namespace LearnHubAI.Application.Features.Semantic;

public sealed class TokenBoundTextChunker(IEmbeddingService embeddings, IOptions<SemanticOptions> options) : ITextChunker
{
    private const int MaxCandidateCharacters = 2048;
    private readonly SemanticOptions settings = options.Value;

    public IReadOnlyList<ChunkDraft> Chunk(IReadOnlyList<IndexPage> pages, CancellationToken cancellationToken)
    {
        var result = new List<ChunkDraft>();
        foreach (var page in pages.OrderBy(x => x.PageNumber))
        {
            var text = page.Content;
            var start = 0;
            while (start < text.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                while (start < text.Length && char.IsWhiteSpace(text[start])) start++;
                if (start >= text.Length) break;
                var upper = Math.Min(text.Length, start + MaxCandidateCharacters);
                var low = start + 1;
                var high = upper;
                var best = start;
                while (low <= high)
                {
                    var middle = low + (high - low) / 2;
                    var candidate = text[start..middle];
                    if (embeddings.CountTokens(candidate) <= settings.ChunkSizeTokens)
                    {
                        best = middle;
                        low = middle + 1;
                    }
                    else high = middle - 1;
                }
                if (best <= start) throw new SemanticRequestException("A document passage cannot fit the model token limit.");
                if (best < text.Length)
                {
                    var lastSpace = text.LastIndexOfAny([' ', '\r', '\n', '\t'], best - 1, best - start);
                    if (lastSpace > start + (best - start) / 2) best = lastSpace + 1;
                }
                if (best < text.Length && char.IsHighSurrogate(text[best - 1]) && char.IsLowSurrogate(text[best])) best--;
                var content = text[start..best].Trim();
                if (!string.IsNullOrWhiteSpace(content))
                {
                    if (result.Count >= settings.MaxChunksPerDocument) throw new SemanticRequestException("The document exceeds the indexing chunk limit.");
                    result.Add(new ChunkDraft(page.Id, result.Count, content));
                }
                if (best >= text.Length) break;
                var overlapBudget = settings.ChunkOverlapTokens + 2;
                low = start + 1;
                high = best;
                var next = best;
                while (low <= high)
                {
                    var middle = low + (high - low) / 2;
                    if (embeddings.CountTokens(text[middle..best]) <= overlapBudget)
                    {
                        next = middle;
                        high = middle - 1;
                    }
                    else low = middle + 1;
                }
                start = Math.Max(start + 1, next);
            }
        }
        return result;
    }
}

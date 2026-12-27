namespace LearnHubAI.Application.Abstractions.Semantic;

public interface IEmbeddingService
{
    string ModelId { get; }
    int Dimensions { get; }
    int MaxInputTokens { get; }
    int CountTokens(string text);
    Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken);
}

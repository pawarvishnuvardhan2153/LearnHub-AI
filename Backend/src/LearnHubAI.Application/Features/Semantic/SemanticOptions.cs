namespace LearnHubAI.Application.Features.Semantic;

public sealed class SemanticOptions
{
    public const string SectionName = "Semantic";
    public const int ModelDimensions = 384;
    public const int ModelMaxTokens = 256;
    public string ModelId { get; set; } = "sentence-transformers/all-MiniLM-L6-v2@1110a243fdf4706b3f48f1d95db1a4f5529b4d41";
    public string ModelPath { get; set; } = "../../models/all-MiniLM-L6-v2/model.onnx";
    public string TokenizerPath { get; set; } = "../../models/all-MiniLM-L6-v2/tokenizer.json";
    public int ChunkSizeTokens { get; set; } = 200;
    public int ChunkOverlapTokens { get; set; } = 32;
    public int MaxChunksPerDocument { get; set; } = 512;
    public int MaxConcurrentIndexing { get; set; } = 1;
    public int MaxConcurrentInference { get; set; } = 2;
    public int MaxSearchQueryCharacters { get; set; } = 1000;
    public int MaxTopK { get; set; } = 20;
    public int RagTopK { get; set; } = 5;
    public int RagMaxDocuments { get; set; } = 10;
    public int RagContextTokenBudget { get; set; } = 1800;
    public double RagMinimumSimilarity { get; set; } = 0.25;
}

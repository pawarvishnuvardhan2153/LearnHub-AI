namespace LearnHubAI.Application.Features.Documents;

public sealed class DocumentOptions
{
    public const string SectionName = "Documents";
    public long MaxFileBytes { get; set; } = 5 * 1024 * 1024;
    public int MaxPages { get; set; } = 100;
    public int MaxExtractedCharacters { get; set; } = 1_000_000;
    public int MaxConcurrentExtractions { get; set; } = 2;
    public int MaxListItems { get; set; } = 100;
}

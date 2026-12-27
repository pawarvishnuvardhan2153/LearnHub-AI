namespace LearnHubAI.Application.Features.Conversations;

public sealed class ConversationOptions
{
    public const string SectionName = "Conversations";
    public int MaxMessageLength { get; set; } = 4000;
    public int MaxContextMessages { get; set; } = 24;
    public int MaxContextCharacters { get; set; } = 16000;
    public int MaxOutputCharacters { get; set; } = 16000;
    public int CleanupTimeoutSeconds { get; set; } = 5;
    public int DefaultPageSize { get; set; } = 20;
    public int MaxPageSize { get; set; } = 100;
}

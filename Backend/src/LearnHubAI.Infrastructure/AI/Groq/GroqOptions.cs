namespace LearnHubAI.Infrastructure.AI.Groq;

public sealed class GroqOptions
{
    public const string SectionName = "Groq";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "";
    public string BaseUrl { get; set; } = "https://api.groq.com/openai/v1/";
    public int MaxRetries { get; set; } = 2;
    public int MaxRetryDelaySeconds { get; set; } = 3;
}

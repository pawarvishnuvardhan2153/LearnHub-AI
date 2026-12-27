namespace LearnHubAI.Application.Features.Workflows;

public sealed class WorkflowOptions
{
    public const string SectionName = "Workflows";
    public int MaxDays { get; set; } = 30;
    public int MaxDocuments { get; set; } = 5;
    public int MaxSteps { get; set; } = 3;
    public int MaxDurationSeconds { get; set; } = 90;
    public int MaxAttempts { get; set; } = 3;
    public int MaxResultCharacters { get; set; } = 65536;
    public int MaxConcurrentRuns { get; set; } = 2;
}

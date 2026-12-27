namespace LearnHubAI.Application.Features.Evaluations;

public sealed class EvaluationOptions
{
    public const string SectionName = "Evaluations";
    public int MaxCasesPerRun { get; set; } = 10;
    public int MaxRunSeconds { get; set; } = 180;
    public int MaxAnswerCharacters { get; set; } = 16000;
    public int PassingScore { get; set; } = 3;
    public int MaxConcurrentRuns { get; set; } = 2;
}

namespace LearnHubAI.Domain.Entities;

public sealed class EvaluationRun
{
    private EvaluationRun() { }
    public EvaluationRun(Guid userId, string configurationJson)
    { Id = Guid.NewGuid(); UserId = userId; ConfigurationJson = configurationJson; Status = "Running"; CreatedAt = DateTimeOffset.UtcNow; }
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string Status { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public string ConfigurationJson { get; private set; } = "";
    public string? SummaryJson { get; private set; }
    public ICollection<EvaluationResult> Results { get; } = new List<EvaluationResult>();
    public void Finish(string status, string? summaryJson) { Status = status; SummaryJson = summaryJson; CompletedAt = DateTimeOffset.UtcNow; }
}

public sealed class EvaluationResult
{
    private EvaluationResult() { }
    public EvaluationResult(Guid runId, Guid? caseId, string caseSnapshotJson, int? correctness, int? groundedness, int? citation,
        bool passed, long durationMs, string? safeFailureReason, string? judgeJustification, string? candidateAnswer = null)
    { Id = Guid.NewGuid(); EvaluationRunId = runId; EvaluationCaseId = caseId; CaseSnapshotJson = caseSnapshotJson;
        CorrectnessScore = correctness; GroundednessScore = groundedness; CitationScore = citation; Passed = passed;
        DurationMs = durationMs; SafeFailureReason = safeFailureReason; JudgeJustification = judgeJustification; CandidateAnswer = candidateAnswer; CreatedAt = DateTimeOffset.UtcNow; }
    public Guid Id { get; private set; }
    public Guid EvaluationRunId { get; private set; }
    public Guid? EvaluationCaseId { get; private set; }
    public string CaseSnapshotJson { get; private set; } = "";
    public int? CorrectnessScore { get; private set; }
    public int? GroundednessScore { get; private set; }
    public int? CitationScore { get; private set; }
    public bool Passed { get; private set; }
    public long DurationMs { get; private set; }
    public string? SafeFailureReason { get; private set; }
    public string? JudgeJustification { get; private set; }
    public string? CandidateAnswer { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}

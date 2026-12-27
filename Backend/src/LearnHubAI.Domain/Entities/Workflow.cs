namespace LearnHubAI.Domain.Entities;

public sealed class Workflow
{
    private Workflow() { }
    public Workflow(Guid id, Guid userId, string requestKey, DateTimeOffset createdAt)
    { Id = id; UserId = userId; RequestKey = requestKey; CreatedAt = createdAt; Status = "Running"; }
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid? ConversationId { get; private set; }
    public string RequestKey { get; private set; } = "";
    public string WorkflowType { get; private set; } = "StudyPlan";
    public string Status { get; private set; } = "Pending";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public string? ResultJson { get; private set; }
    public string RequestJson { get; private set; } = "";
    public string RequestHash { get; private set; } = "";
    public int CurrentStep { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? LeaseUntil { get; private set; }
    public Guid? LeaseId { get; private set; }
    public int Attempts { get; private set; }
    public string? FailureReasonCode { get; private set; }
    public long Version { get; private set; }
    public ICollection<WorkflowCheckpoint> Checkpoints { get; } = new List<WorkflowCheckpoint>();
    public ICollection<WorkflowStep> Steps { get; } = new List<WorkflowStep>();
    public void SetRequest(string json, string hash) { RequestJson = json; RequestHash = hash; UpdatedAt = DateTimeOffset.UtcNow; }
    public bool Claim(Guid leaseId, DateTimeOffset now, TimeSpan duration, int maxAttempts)
    {
        if (Status is "Completed" or "Cancelled" or "AwaitingApproval" || Attempts >= maxAttempts || LeaseUntil > now) return false;
        LeaseId = leaseId; LeaseUntil = now.Add(duration); Attempts++; Status = "Running"; CompletedAt = null; UpdatedAt = now; Version++;
        return true;
    }
    public void CompleteStep(int step) { CurrentStep = Math.Max(CurrentStep, step); UpdatedAt = DateTimeOffset.UtcNow; Version++; }
    public void AwaitApproval() { Status = "AwaitingApproval"; LeaseId = null; LeaseUntil = null; UpdatedAt = DateTimeOffset.UtcNow; Version++; }
    public void Cancel() { Status = "Cancelled"; LeaseId = null; LeaseUntil = null; UpdatedAt = DateTimeOffset.UtcNow; Version++; }
    public void MarkFailed(string code) { Status = "Failed"; FailureReasonCode = code; LeaseId = null; LeaseUntil = null; UpdatedAt = DateTimeOffset.UtcNow; Version++; }
    public void Finish(string status, string? resultJson)
    { Status = status; ResultJson = resultJson; CompletedAt = DateTimeOffset.UtcNow; UpdatedAt = DateTimeOffset.UtcNow; LeaseId = null; LeaseUntil = null; Version++; }
}

public sealed class WorkflowStep
{
    private WorkflowStep() { }
    public WorkflowStep(Guid workflowId, int stepNumber, string stepName)
    { Id = Guid.NewGuid(); WorkflowId = workflowId; StepNumber = stepNumber; StepName = stepName; Status = "Running"; CreatedAt = DateTimeOffset.UtcNow; }
    public Guid Id { get; private set; }
    public Guid WorkflowId { get; private set; }
    public int StepNumber { get; private set; }
    public string StepName { get; private set; } = "";
    public string Status { get; private set; } = "Pending";
    public long? DurationMs { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public void Finish(string status, long durationMs) { Status = status; DurationMs = durationMs; }
    public void Restart() { Status = "Running"; DurationMs = null; CreatedAt = DateTimeOffset.UtcNow; }
}

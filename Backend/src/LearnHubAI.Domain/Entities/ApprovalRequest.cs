namespace LearnHubAI.Domain.Entities;

public sealed class ApprovalRequest
{
    private ApprovalRequest() { }
    public ApprovalRequest(Guid userId, Guid workflowId, string payloadJson, string payloadHash, DateTimeOffset expiresAt)
    { Id = Guid.NewGuid(); UserId = userId; WorkflowId = workflowId; ActionType = "create_study_tasks"; PayloadJson = payloadJson; PayloadHash = payloadHash; Status = "Pending"; CreatedAt = DateTimeOffset.UtcNow; ExpiresAt = expiresAt; }
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid WorkflowId { get; private set; }
    public string ActionType { get; private set; } = "";
    public string PayloadJson { get; private set; } = "";
    public string PayloadHash { get; private set; } = "";
    public string Status { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public DateTimeOffset? ExecutedAt { get; private set; }
    public long Version { get; private set; }
    public void Decide(string status) { Status = status; DecidedAt = DateTimeOffset.UtcNow; Version++; }
    public void Execute() { Status = "Executed"; ExecutedAt = DateTimeOffset.UtcNow; Version++; }
}

namespace LearnHubAI.Domain.Entities;

public sealed class ToolExecution
{
    private ToolExecution() { }
    public ToolExecution(Guid id, Guid userId, Guid messageId, string toolName, string status, long durationMs, DateTimeOffset createdAt)
    { Id = id; UserId = userId; MessageId = messageId; ToolName = toolName; Status = status; DurationMs = durationMs; CreatedAt = createdAt; }
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid MessageId { get; private set; }
    public string ToolName { get; private set; } = "";
    public string Status { get; private set; } = "";
    public long DurationMs { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public void Finish(string status, long durationMs) { Status = status; DurationMs = durationMs; }
}

namespace LearnHubAI.Domain.Entities;

public sealed class StudyTask
{
    private StudyTask() { }
    public StudyTask(Guid userId, Guid workflowId, int dayNumber, string title, string description)
    { Id = Guid.NewGuid(); UserId = userId; WorkflowId = workflowId; DayNumber = dayNumber; Title = title; Description = description; Status = "Pending"; CreatedAt = UpdatedAt = DateTimeOffset.UtcNow; }
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid WorkflowId { get; private set; }
    public int DayNumber { get; private set; }
    public string Title { get; private set; } = "";
    public string Description { get; private set; } = "";
    public string Status { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public void SetStatus(string status) { Status = status; UpdatedAt = DateTimeOffset.UtcNow; }
}

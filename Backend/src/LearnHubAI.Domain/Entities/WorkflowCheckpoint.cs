namespace LearnHubAI.Domain.Entities;

public sealed class WorkflowCheckpoint
{
    private WorkflowCheckpoint() { }
    public WorkflowCheckpoint(Guid workflowId, int stepNumber, string stepName, string stateJson)
    { Id = Guid.NewGuid(); WorkflowId = workflowId; StepNumber = stepNumber; StepName = stepName; StateVersion = 1; StateJson = stateJson; CreatedAt = DateTimeOffset.UtcNow; }
    public Guid Id { get; private set; }
    public Guid WorkflowId { get; private set; }
    public int StepNumber { get; private set; }
    public string StepName { get; private set; } = "";
    public int StateVersion { get; private set; }
    public string StateJson { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public void Replace(string stateJson) { StateJson = stateJson; CreatedAt = DateTimeOffset.UtcNow; }
}

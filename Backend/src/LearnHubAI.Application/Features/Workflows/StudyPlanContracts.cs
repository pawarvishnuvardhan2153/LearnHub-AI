using LearnHubAI.Domain.Entities;

namespace LearnHubAI.Application.Features.Workflows;

public sealed record StudyPlanRequest(string? Topic, int Days, Guid[]? DocumentIds);
public sealed record StudyPlanSource(Guid DocumentId, string FileName, int PageNumber);
public sealed record StudyPlanDay(int Day, string Title, string[] Activities, StudyPlanSource[] Sources);
public sealed record StudyPlanStepResult(int StepNumber, string StepName, string Status, long? DurationMs);
public sealed record StudyPlanResult(Guid Id, string Status, string Topic, int Days, StudyPlanDay[] Plan, StudyPlanStepResult[] Steps);
public sealed record WorkflowSummary(Guid Id, string Status, string WorkflowType, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt);
public sealed record WorkflowDetail(WorkflowSummary Summary, StudyPlanResult? Result, StudyPlanStepResult[] Steps,
    int CurrentStep, bool Recoverable, Guid? ApprovalId, string? FailureReasonCode);
public sealed record CheckpointSummary(int StepNumber, string StepName, DateTimeOffset CreatedAt);
public sealed record StudyPassage(Guid DocumentId, string FileName, int PageNumber, string Content);

public interface IStudyPlanStore
{
    Task<Workflow?> StartAsync(Guid userId, string key, string requestJson, string requestHash, CancellationToken token);
    Task<Workflow?> ClaimAsync(Guid userId, Guid id, CancellationToken token);
    Task<WorkflowStep> StartStepAsync(Guid workflowId, int number, string name, CancellationToken token);
    Task FinishStepAsync(WorkflowStep step, CancellationToken token);
    Task SaveCheckpointAsync(Guid workflowId, int number, string name, string stateJson, CancellationToken token, Guid? leaseId = null);
    Task<string?> LoadCheckpointAsync(Guid workflowId, int number, CancellationToken token);
    Task<IReadOnlyList<CheckpointSummary> > ListCheckpointsAsync(Guid userId, Guid workflowId, CancellationToken token);
    Task<bool> CancelAsync(Guid userId, Guid workflowId, CancellationToken token);
    Task<bool> FinishAsync(Guid workflowId, string status, string? resultJson, CancellationToken token, Guid? leaseId = null);
    Task<IReadOnlyList<WorkflowSummary>> ListAsync(Guid userId, CancellationToken token);
    Task<WorkflowDetail?> GetAsync(Guid userId, Guid id, CancellationToken token);
    Task<int> RecoverAbandonedAsync(CancellationToken token);
}

public interface IStudyPlanGenerator
{
    Task<string> GenerateAsync(string topic, int days, IReadOnlyList<StudyPassage> passages, CancellationToken token);
}

public sealed class WorkflowValidationException(string message) : Exception(message);
public sealed class WorkflowConflictException : Exception;

namespace LearnHubAI.Application.Features.Approvals;

public sealed record CreateApprovalRequest(string? ActionType);
public sealed record ProposedStudyTask(int DayNumber, string Title, string Description);
public sealed record ApprovalDto(Guid Id, Guid WorkflowId, string ActionType, string Status, DateTimeOffset ExpiresAt,
    ProposedStudyTask[] ProposedTasks, Guid[] CreatedTaskIds);
public sealed record ApprovalSummary(Guid Id, Guid WorkflowId, string ActionType, string Status, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);
public sealed record StudyTaskDto(Guid Id, Guid WorkflowId, int DayNumber, string Title, string Description, string Status, DateTimeOffset UpdatedAt);
public sealed record UpdateStudyTaskRequest(string? Status);
public interface IApprovalService
{
    Task<ApprovalDto?> CreateAsync(Guid userId, Guid workflowId, string? actionType, CancellationToken token);
    Task<IReadOnlyList<ApprovalSummary>> ListAsync(Guid userId, CancellationToken token);
    Task<ApprovalDto?> GetAsync(Guid userId, Guid id, CancellationToken token);
    Task<ApprovalDto?> ApproveAsync(Guid userId, Guid id, CancellationToken token);
    Task<ApprovalDto?> RejectAsync(Guid userId, Guid id, CancellationToken token);
    Task<IReadOnlyList<StudyTaskDto>> ListTasksAsync(Guid userId, CancellationToken token);
    Task<StudyTaskDto?> SetTaskStatusAsync(Guid userId, Guid id, string? status, CancellationToken token);
}
public sealed class ApprovalValidationException(string message) : Exception(message);
public sealed class ApprovalConflictException : Exception;

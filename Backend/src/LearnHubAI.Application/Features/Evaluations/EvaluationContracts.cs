namespace LearnHubAI.Application.Features.Evaluations;

public sealed record EvaluationCaseRequest(string? Name, string? Question, string? ExpectedAnswer, string? Type, Guid[]? DocumentIds, bool IsEnabled = true);
public sealed record EvaluationCaseDto(Guid Id, string Name, string Question, string ExpectedAnswer, string Type, Guid[] DocumentIds, bool IsEnabled,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
public sealed record EvaluationRunRequest(Guid[]? CaseIds, bool UseLlmJudge);
public sealed record EvaluationResultDto(Guid Id, Guid? CaseId, string CaseName, int? CorrectnessScore, int? GroundednessScore,
    int? CitationScore, bool Passed, long DurationMs, string? SafeFailureReason, string? JudgeJustification, string? CandidateAnswer);
public sealed record EvaluationSummaryDto(int Total, int Passed, int Failed, double? AverageCorrectness, double? AverageGroundedness,
    double? AverageCitationAccuracy, double AverageLatencyMs);
public sealed record EvaluationRunDto(Guid Id, string Status, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt,
    EvaluationSummaryDto? Summary, EvaluationResultDto[] Results);
public sealed record JudgeScores(int Correctness, int Groundedness, int? CitationAccuracy, string Justification);
public interface IEvaluationService
{
    Task<EvaluationCaseDto> CreateCaseAsync(Guid userId, EvaluationCaseRequest request, CancellationToken token);
    Task<IReadOnlyList<EvaluationCaseDto>> ListCasesAsync(Guid userId, CancellationToken token);
    Task<EvaluationCaseDto?> GetCaseAsync(Guid userId, Guid id, CancellationToken token);
    Task<EvaluationCaseDto?> UpdateCaseAsync(Guid userId, Guid id, EvaluationCaseRequest request, CancellationToken token);
    Task<bool> DeleteCaseAsync(Guid userId, Guid id, CancellationToken token);
    Task<EvaluationRunDto> RunAsync(Guid userId, EvaluationRunRequest request, CancellationToken token);
    Task<IReadOnlyList<EvaluationRunDto>> ListRunsAsync(Guid userId, CancellationToken token);
    Task<EvaluationRunDto?> GetRunAsync(Guid userId, Guid id, CancellationToken token);
}
public interface ILlmJudge
{
    Task<JudgeScores> JudgeAsync(string question, string expected, string candidate, string? context, bool rag, CancellationToken token);
}
public sealed class EvaluationValidationException(string message) : Exception(message);

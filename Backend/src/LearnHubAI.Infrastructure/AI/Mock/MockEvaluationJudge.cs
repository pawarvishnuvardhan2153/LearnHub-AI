using LearnHubAI.Application.Features.Evaluations;

namespace LearnHubAI.Infrastructure.AI.Mock;

public sealed class MockEvaluationJudge : ILlmJudge
{
    public Task<JudgeScores> JudgeAsync(string question, string expected, string candidate, string? context, bool rag, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return Task.FromResult(new JudgeScores(3, 3, rag ? 3 : null, "Mock evaluation only.")); }
}

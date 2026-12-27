using System.Text.Json;
using LearnHubAI.Application.Features.Workflows;

namespace LearnHubAI.Infrastructure.AI.Mock;

public sealed class MockStudyPlanGenerator : IStudyPlanGenerator
{
    public Task<string> GenerateAsync(string topic, int days, IReadOnlyList<StudyPassage> passages, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var first = passages[0];
        var plan = Enumerable.Range(1, days).Select(day => new StudyPlanDay(day, $"{topic}: day {day}",
            ["Read the selected passage", "Practice and review"], [new(first.DocumentId, first.FileName, first.PageNumber)])).ToArray();
        return Task.FromResult(JsonSerializer.Serialize(plan));
    }
}

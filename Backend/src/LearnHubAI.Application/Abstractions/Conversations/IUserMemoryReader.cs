namespace LearnHubAI.Application.Abstractions.Conversations;

public interface IUserMemoryReader
{
    Task<IReadOnlyList<string>> GetEnabledAsync(Guid userId, CancellationToken cancellationToken);
}

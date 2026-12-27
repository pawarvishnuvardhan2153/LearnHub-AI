using LearnHubAI.Domain.Entities;

namespace LearnHubAI.Application.Abstractions.AI;

public interface IChatProvider
{
    IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken);
}

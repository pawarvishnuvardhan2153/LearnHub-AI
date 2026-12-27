using System.Runtime.CompilerServices;
using LearnHubAI.Application.Abstractions.AI;
using LearnHubAI.Domain.Entities;

namespace LearnHubAI.Infrastructure.AI.Mock;

public sealed class MockChatProvider : IChatProvider
{
    public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatMessage> messages, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        const string answer = "This is a deterministic mock response from LearnHub AI. Configure Groq to receive generated answers.";
        var words = answer.Split(' ');
        for (var i = 0; i < words.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return words[i] + (i == words.Length - 1 ? "" : " ");
        }
    }
}

using LearnHubAI.Application.Abstractions.AI;
using LearnHubAI.Domain.Entities;
using LearnHubAI.Domain.Enums;

namespace LearnHubAI.Application.Features.Chat;

public sealed class ChatValidationException(string message) : Exception(message);

public sealed class ChatService(IChatProvider provider)
{
    public const int MaxMessages = 20;
    public const int MaxMessageLength = 4000;
    private const string SystemPrompt = "You are LearnHub AI, a helpful learning and knowledge assistant. Be accurate, clear, and concise.";

    public async IAsyncEnumerable<string> StreamAsync(ChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var messages = Validate(request);
        await foreach (var chunk in provider.StreamAsync(messages, cancellationToken).WithCancellation(cancellationToken)) yield return chunk;
    }

    public IReadOnlyList<ChatMessage> Validate(ChatRequest request)
    {
        if (request.Messages is null || request.Messages.Count == 0) throw new ChatValidationException("At least one message is required.");
        if (request.Messages.Count > MaxMessages) throw new ChatValidationException($"A maximum of {MaxMessages} messages is allowed.");

        var messages = new List<ChatMessage> { new(MessageRole.System, SystemPrompt) };
        for (var i = 0; i < request.Messages.Count; i++)
        {
            var item = request.Messages[i];
            var role = item.Role?.ToLowerInvariant() switch
            {
                "user" => MessageRole.User,
                "assistant" => MessageRole.Assistant,
                _ => (MessageRole?)null
            };
            if (role is null)
                throw new ChatValidationException("Only user and assistant roles are accepted.");
            if (string.IsNullOrWhiteSpace(item.Content)) throw new ChatValidationException("Message content is required.");
            if (item.Content.Length > MaxMessageLength) throw new ChatValidationException($"Message content cannot exceed {MaxMessageLength} characters.");
            if ((i == 0 && role != MessageRole.User) || (i > 0 && role == messages[^1].Role))
                throw new ChatValidationException("Messages must alternate, starting with user.");
            messages.Add(new(role.Value, item.Content));
        }
        if (messages[^1].Role != MessageRole.User) throw new ChatValidationException("The final message must be from the user.");

        return messages;
    }
}

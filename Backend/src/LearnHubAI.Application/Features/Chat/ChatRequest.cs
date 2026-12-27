namespace LearnHubAI.Application.Features.Chat;

public sealed record ChatRequest(IReadOnlyList<ClientChatMessage>? Messages);
public sealed record ClientChatMessage(string? Role, string? Content);

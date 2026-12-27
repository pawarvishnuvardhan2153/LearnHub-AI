using LearnHubAI.Domain.Enums;

namespace LearnHubAI.Domain.Entities;

public sealed record ChatMessage(MessageRole Role, string Content);

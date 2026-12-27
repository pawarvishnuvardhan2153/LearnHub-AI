namespace LearnHubAI.Application.Features.Conversations;

public sealed record CreateConversationRequest(string? Title);
public sealed record RenameConversationRequest(string? Title);
public sealed record StreamConversationMessageRequest(string? Content, string? Mode = "chat", IReadOnlyList<Guid>? DocumentIds = null, bool ToolsEnabled = false);
public sealed record ConversationSummaryDto(Guid Id, string Title, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
public sealed record ConversationMessageDto(Guid Id, string Role, string Content, string Status, long SequenceNumber, DateTimeOffset CreatedAt, IReadOnlyList<MessageCitationDto>? Citations = null, IReadOnlyList<ToolActivityDto>? ToolActivity = null);
public sealed record ToolActivityDto(Guid ExecutionId, string ToolName, string Status, long DurationMs);
public sealed record MessageCitationDto(Guid? DocumentId, Guid? ChunkId, string SourceLabel, string FileName, int PageNumber, string Excerpt, double Similarity);
public sealed record ConversationDetailsDto(Guid Id, string Title, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, IReadOnlyList<ConversationMessageDto> Messages);
public sealed record ConversationListDto(IReadOnlyList<ConversationSummaryDto> Items, int Page, int PageSize, int TotalCount);
public sealed record ConversationStreamEvent(string Type, string? Content = null, Guid? UserMessageId = null, Guid? AssistantMessageId = null, IReadOnlyList<RagSourceDto>? Sources = null, ToolActivityDto? ToolActivity = null);
public sealed record RagSourceDto(string Label, Guid DocumentId, string FileName, int PageNumber, string Excerpt);

public sealed class ConversationNotFoundException() : Exception("The conversation was not found.");
public sealed class ConversationRequestException(string message) : Exception(message);

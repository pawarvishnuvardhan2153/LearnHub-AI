namespace LearnHubAI.Application.Features.Documents;

public sealed record DocumentSummaryDto(Guid Id, string FileName, string ContentType, long SizeBytes, string Status, int PageCount, DateTimeOffset CreatedAt);
public sealed record DocumentPageDto(int PageNumber, string Content);
public sealed record DocumentDetailsDto(Guid Id, string FileName, string ContentType, long SizeBytes, string Status, int PageCount, DateTimeOffset CreatedAt, IReadOnlyList<DocumentPageDto> Pages);
public sealed record ExtractedPage(int PageNumber, string Content);

public sealed class DocumentInputException(string message) : Exception(message);

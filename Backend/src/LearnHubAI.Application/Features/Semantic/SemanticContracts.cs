namespace LearnHubAI.Application.Features.Semantic;

public sealed record IndexPage(Guid Id, int PageNumber, string Content);
public sealed record ChunkDraft(Guid DocumentPageId, int ChunkIndex, string Content);
public sealed record DocumentIndexStatusDto(Guid DocumentId, string Status, int ChunkCount, string? Model, bool LastAttemptFailed);
public sealed record IndexDocumentResponse(Guid DocumentId, int ChunkCount, string Status);
public sealed record SemanticSearchRequest(string? Query, int TopK = 5, Guid? DocumentId = null);
public sealed record SemanticSearchHit(Guid ChunkId, Guid DocumentId, string FileName, int PageNumber, string Content, double Similarity);
public sealed record SemanticSearchResponse(IReadOnlyList<SemanticSearchHit> Results);
public sealed record GroundedSource(string Label, Guid DocumentId, string FileName, int PageNumber, string Excerpt, double Similarity, Guid ChunkId);

public enum IndexClaimResult { Claimed, NotFound, InProgress }

public sealed class SemanticRequestException(string message) : Exception(message);
public sealed class DocumentIndexInProgressException : Exception;
public sealed class DocumentIndexNotFoundException : Exception;
public sealed class EmbeddingModelUnavailableException(string message) : Exception(message);

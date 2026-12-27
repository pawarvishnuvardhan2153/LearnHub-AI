using LearnHubAI.Application.Abstractions.Semantic;
using LearnHubAI.Application.Features.Semantic;
using LearnHubAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Pgvector;

namespace LearnHubAI.Infrastructure.Persistence;

public sealed class EfVectorSearchRepository(AppDbContext db) : IVectorSearchRepository
{
    public async Task<IReadOnlyDictionary<Guid, string>> GetDocumentIndexStatusesAsync(Guid userId, IReadOnlyCollection<Guid> documentIds, CancellationToken cancellationToken)
    {
        var rows = await (from document in db.Documents.AsNoTracking()
                          join state in db.DocumentIndexStates.AsNoTracking() on document.Id equals state.DocumentId
                          where document.UserId == userId && documentIds.Contains(document.Id)
                          select new { document.Id, state.ActiveModel }).ToListAsync(cancellationToken);
        return rows.ToDictionary(x => x.Id, x => x.ActiveModel ?? "");
    }

    public Task<IReadOnlyList<SemanticSearchHit>> SearchSelectedAsync(Guid userId, IReadOnlyCollection<Guid> documentIds, float[] embedding, string modelId, int topK, CancellationToken cancellationToken) =>
        SearchCoreAsync(userId, null, documentIds, embedding, modelId, topK, cancellationToken);

    public Task<bool> OwnedDocumentExistsAsync(Guid userId, Guid documentId, CancellationToken cancellationToken) =>
        db.Documents.AnyAsync(x => x.Id == documentId && x.UserId == userId, cancellationToken);

    public async Task<IndexClaimResult> TryClaimAsync(Guid userId, Guid documentId, Guid attemptId, CancellationToken cancellationToken)
    {
        if (!await OwnedDocumentExistsAsync(userId, documentId, cancellationToken)) return IndexClaimResult.NotFound;
        var now = DateTimeOffset.UtcNow;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "DocumentIndexStates" ("DocumentId", "ChunkCount", "LastAttemptFailed", "UpdatedAt")
            SELECT {documentId}, 0, FALSE, {now}
            WHERE EXISTS (SELECT 1 FROM "Documents" WHERE "Id" = {documentId} AND "UserId" = {userId})
            ON CONFLICT ("DocumentId") DO NOTHING
            """, cancellationToken);
        var updated = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "DocumentIndexStates" SET "InProgressAttemptId" = {attemptId}, "LastAttemptFailed" = FALSE, "UpdatedAt" = {now}
            WHERE "DocumentId" = {documentId} AND "InProgressAttemptId" IS NULL
              AND EXISTS (SELECT 1 FROM "Documents" WHERE "Id" = {documentId} AND "UserId" = {userId})
            """, cancellationToken);
        return updated == 1 ? IndexClaimResult.Claimed : IndexClaimResult.InProgress;
    }

    public async Task<IReadOnlyList<IndexPage>> LoadPagesAsync(Guid userId, Guid documentId, CancellationToken cancellationToken) =>
        await db.DocumentPages.AsNoTracking().Where(x => x.DocumentId == documentId && x.Document.UserId == userId)
            .OrderBy(x => x.PageNumber).Select(x => new IndexPage(x.Id, x.PageNumber, x.Content)).ToListAsync(cancellationToken);

    public async Task PublishAsync(Guid userId, Guid documentId, Guid attemptId, string modelId, IReadOnlyList<DocumentChunk> chunks, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await db.DocumentIndexStates.AnyAsync(x => x.DocumentId == documentId && x.InProgressAttemptId == attemptId, cancellationToken))
            throw new InvalidOperationException("The indexing attempt is no longer active.");
        db.DocumentChunks.AddRange(chunks);
        await db.SaveChangesAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var updated = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "DocumentIndexStates" SET "ActiveGenerationId" = {attemptId}, "ActiveModel" = {modelId},
                "ChunkCount" = {chunks.Count}, "InProgressAttemptId" = NULL, "LastAttemptFailed" = FALSE, "UpdatedAt" = {now}
            WHERE "DocumentId" = {documentId} AND "InProgressAttemptId" = {attemptId}
              AND EXISTS (SELECT 1 FROM "Documents" WHERE "Id" = {documentId} AND "UserId" = {userId})
            """, cancellationToken);
        if (updated != 1) throw new InvalidOperationException("The indexing attempt could not be published.");
        await db.DocumentChunks.Where(x => x.DocumentId == documentId && x.GenerationId != attemptId).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public Task FailAsync(Guid userId, Guid documentId, Guid attemptId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        return FailCoreAsync(userId, documentId, attemptId, now, cancellationToken);
    }

    private async Task FailCoreAsync(Guid userId, Guid documentId, Guid attemptId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "DocumentIndexStates" SET "InProgressAttemptId" = NULL, "LastAttemptFailed" = TRUE, "UpdatedAt" = {now}
            WHERE "DocumentId" = {documentId} AND "InProgressAttemptId" = {attemptId}
              AND EXISTS (SELECT 1 FROM "Documents" WHERE "Id" = {documentId} AND "UserId" = {userId})
            """, cancellationToken);

    public async Task<DocumentIndexStatusDto?> GetStatusAsync(Guid userId, Guid documentId, CancellationToken cancellationToken)
    {
        if (!await OwnedDocumentExistsAsync(userId, documentId, cancellationToken)) return null;
        var state = await db.DocumentIndexStates.AsNoTracking().SingleOrDefaultAsync(x => x.DocumentId == documentId, cancellationToken);
        if (state is null) return new(documentId, "not_indexed", 0, null, false);
        var status = state.InProgressAttemptId is not null ? "indexing"
            : state.ActiveGenerationId is not null ? "indexed"
            : state.LastAttemptFailed ? "failed" : "not_indexed";
        return new(documentId, status, state.ChunkCount, state.ActiveModel, state.LastAttemptFailed);
    }

    public async Task<IReadOnlyList<SemanticSearchHit>> SearchAsync(Guid userId, Guid? documentId, float[] embedding, string modelId, int topK, CancellationToken cancellationToken)
        => await SearchCoreAsync(userId, documentId, null, embedding, modelId, topK, cancellationToken);

    private async Task<IReadOnlyList<SemanticSearchHit>> SearchCoreAsync(Guid userId, Guid? documentId, IReadOnlyCollection<Guid>? documentIds, float[] embedding, string modelId, int topK, CancellationToken cancellationToken)
    {
        if (db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            // Isolated HTTP tests use SQLite; production ranking uses pgvector in PostgreSQL below.
            var rows = await (from chunk in db.DocumentChunks.AsNoTracking()
                              join document in db.Documents.AsNoTracking() on chunk.DocumentId equals document.Id
                              join page in db.DocumentPages.AsNoTracking() on new { Id = chunk.DocumentPageId, chunk.DocumentId } equals new { page.Id, page.DocumentId }
                              join state in db.DocumentIndexStates.AsNoTracking() on chunk.DocumentId equals state.DocumentId
                              where document.UserId == userId && (documentId == null || document.Id == documentId)
                                  && (documentIds == null || documentIds.Contains(document.Id))
                                  && chunk.GenerationId == state.ActiveGenerationId && state.ActiveModel == modelId
                              select new { Chunk = chunk, document.FileName, page.PageNumber }).ToListAsync(cancellationToken);
            return rows.Select(x => new SemanticSearchHit(x.Chunk.Id, x.Chunk.DocumentId, x.FileName, x.PageNumber,
                    x.Chunk.Content, CosineSimilarity(x.Chunk.Embedding, embedding)))
                .OrderByDescending(x => x.Similarity).ThenBy(x => x.ChunkId).Take(topK).ToArray();
        }
        if (db.Database.ProviderName != "Npgsql.EntityFrameworkCore.PostgreSQL")
            throw new NotSupportedException("pgvector search requires PostgreSQL.");
        var results = new List<SemanticSearchHit>(topK);
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = (NpgsqlCommand)db.Database.GetDbConnection().CreateCommand();
            command.CommandText = """
                SELECT c."Id", c."DocumentId", d."FileName", p."PageNumber", c."Content",
                    1.0 - (c."Embedding" <=> @queryVector) AS "Similarity"
                FROM "DocumentChunks" AS c
                JOIN "Documents" AS d ON d."Id" = c."DocumentId"
                JOIN "DocumentPages" AS p ON p."Id" = c."DocumentPageId" AND p."DocumentId" = c."DocumentId"
                JOIN "DocumentIndexStates" AS s ON s."DocumentId" = c."DocumentId"
                WHERE d."UserId" = @userId AND c."GenerationId" = s."ActiveGenerationId"
                    AND s."ActiveModel" = @modelId
                    AND (@documentId IS NULL OR d."Id" = @documentId)
                    AND (@documentIds IS NULL OR d."Id" = ANY(@documentIds))
                ORDER BY c."Embedding" <=> @queryVector, c."Id"
                LIMIT @topK
                """;
            command.Parameters.Add(new NpgsqlParameter("queryVector", new Vector(embedding)));
            command.Parameters.Add(new NpgsqlParameter("userId", userId));
            command.Parameters.Add(new NpgsqlParameter("documentId", NpgsqlDbType.Uuid) { Value = documentId is null ? DBNull.Value : documentId.Value });
            command.Parameters.Add(new NpgsqlParameter("modelId", modelId));
            command.Parameters.Add(new NpgsqlParameter("topK", topK));
            command.Parameters.Add(new NpgsqlParameter("documentIds", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = documentIds is null ? DBNull.Value : documentIds.ToArray() });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                results.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetInt32(3), reader.GetString(4), reader.GetDouble(5)));
        }
        finally { await db.Database.CloseConnectionAsync(); }
        return results;
    }

    private static double CosineSimilarity(float[] left, float[] right)
    {
        double dot = 0, leftNorm = 0, rightNorm = 0;
        for (var i = 0; i < left.Length; i++)
        {
            dot += left[i] * right[i];
            leftNorm += left[i] * left[i];
            rightNorm += right[i] * right[i];
        }
        return dot / Math.Sqrt(leftNorm * rightNorm);
    }

    public Task<int> RecoverAbandonedAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "DocumentIndexStates" SET "InProgressAttemptId" = NULL, "LastAttemptFailed" = TRUE, "UpdatedAt" = {now}
            WHERE "InProgressAttemptId" IS NOT NULL
            """, cancellationToken);
    }
}

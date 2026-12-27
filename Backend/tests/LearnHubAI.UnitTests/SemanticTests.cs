using LearnHubAI.Application.Abstractions.Semantic;
using LearnHubAI.Application.Features.Semantic;
using LearnHubAI.Domain.Entities;
using LearnHubAI.Infrastructure.Identity;
using LearnHubAI.Infrastructure.Persistence;
using LearnHubAI.Infrastructure.Semantic;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LearnHubAI.UnitTests;

public sealed class SemanticTests
{
    [Fact]
    public void PoolingUsesAttentionMaskAndNormalizes384Dimensions()
    {
        var hidden = new float[3 * 384];
        hidden[0] = 2;
        hidden[384] = 100;
        hidden[768 + 1] = 2;
        var result = EmbeddingMath.MeanPoolAndNormalize(hidden, [1, 0, 1], 384);
        Assert.Equal(384, result.Length);
        Assert.InRange(result[0], 0.707f - 0.001f, 0.707f + 0.001f);
        Assert.InRange(result[1], 0.707f - 0.001f, 0.707f + 0.001f);
        Assert.All(result.Skip(2), x => Assert.Equal(0, x));
        Assert.Throws<EmbeddingModelUnavailableException>(() => EmbeddingMath.MeanPoolAndNormalize(hidden, [0, 0, 0], 384));
    }

    [Fact]
    public void ChunkerBoundsChunksOverlapsAndSkipsBlankPages()
    {
        var options = Options.Create(new SemanticOptions { ChunkSizeTokens = 8, ChunkOverlapTokens = 2 });
        var chunker = new TokenBoundTextChunker(new FakeEmbeddings(), options);
        var pageId = Guid.NewGuid();
        var result = chunker.Chunk([new(Guid.NewGuid(), 1, " \n"), new(pageId, 2, string.Join(' ', Enumerable.Range(0, 30).Select(x => $"word{x}")))], CancellationToken.None);
        Assert.True(result.Count > 1);
        Assert.All(result, x =>
        {
            Assert.Equal(pageId, x.DocumentPageId);
            Assert.InRange(new FakeEmbeddings().CountTokens(x.Content), 1, 8);
        });
        Assert.Equal(Enumerable.Range(0, result.Count), result.Select(x => x.ChunkIndex));
        Assert.Contains("word0", result[0].Content);
        Assert.Contains("word29", result[^1].Content);
        Assert.Contains(result[0].Content.Split(' ')[^1], result[1].Content);
    }

    [Fact]
    public async Task IndexSearchReindexFailureAndOwnership()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var dbOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await using (var db = new AppDbContext(dbOptions))
        {
            await db.Database.EnsureCreatedAsync();
            db.Users.AddRange(new AppUser { Id = owner, UserName = "owner" }, new AppUser { Id = other, UserName = "other" });
            var a = new Document(first, owner, "apple.txt", "text/plain", 5, DateTimeOffset.UtcNow);
            a.Pages.Add(new DocumentPage(Guid.NewGuid(), first, 1, "apple orchard fruit"));
            var b = new Document(second, other, "banana.txt", "text/plain", 6, DateTimeOffset.UtcNow);
            b.Pages.Add(new DocumentPage(Guid.NewGuid(), second, 1, "banana fruit"));
            db.Documents.AddRange(a, b);
            await db.SaveChangesAsync();
        }
        var fake = new FakeEmbeddings();
        var settings = Options.Create(new SemanticOptions());
        using var gate = new IndexingGate(settings);
        SemanticService Service(AppDbContext db) => new(new EfVectorSearchRepository(db), fake,
            new TokenBoundTextChunker(fake, settings), gate, settings, NullLogger<SemanticService>.Instance);

        await using (var db = new AppDbContext(dbOptions))
        {
            var service = Service(db);
            Assert.Null(await service.GetStatusAsync(other, first, CancellationToken.None));
            await Assert.ThrowsAsync<DocumentIndexNotFoundException>(() => service.IndexAsync(other, first, CancellationToken.None));
            Assert.Equal("indexed", (await service.IndexAsync(owner, first, CancellationToken.None)).Status);
            Assert.Equal("indexed", (await service.GetStatusAsync(owner, first, CancellationToken.None))!.Status);
            Assert.Single((await service.SearchAsync(owner, new("apple"), CancellationToken.None)).Results);
            Assert.Empty((await service.SearchAsync(other, new("apple"), CancellationToken.None)).Results);
            await Assert.ThrowsAsync<DocumentIndexNotFoundException>(() => service.SearchAsync(other, new("apple", DocumentId: first), CancellationToken.None));
            await Assert.ThrowsAsync<SemanticRequestException>(() => service.SearchAsync(owner, new(" "), CancellationToken.None));
            await Assert.ThrowsAsync<SemanticRequestException>(() => service.SearchAsync(owner, new("apple", TopK: 21), CancellationToken.None));
        }
        await using (var db = new AppDbContext(dbOptions))
        {
            await Service(db).IndexAsync(owner, first, CancellationToken.None);
            Assert.Equal(1, await db.DocumentChunks.CountAsync(x => x.DocumentId == first));
        }
        fake.Fail = true;
        await using (var db = new AppDbContext(dbOptions))
            await Assert.ThrowsAsync<EmbeddingModelUnavailableException>(() => Service(db).IndexAsync(owner, first, CancellationToken.None));
        fake.Fail = false;
        await using (var db = new AppDbContext(dbOptions))
        {
            var service = Service(db);
            var status = await service.GetStatusAsync(owner, first, CancellationToken.None);
            Assert.Equal("indexed", status!.Status);
            Assert.True(status.LastAttemptFailed);
            Assert.Single((await service.SearchAsync(owner, new("apple"), CancellationToken.None)).Results);
            Assert.Equal(1, await db.DocumentChunks.CountAsync(x => x.DocumentId == first));
        }
        await using (var db = new AppDbContext(dbOptions))
        {
            var repository = new EfVectorSearchRepository(db);
            var claim = Guid.NewGuid();
            Assert.Equal(IndexClaimResult.Claimed, await repository.TryClaimAsync(owner, first, claim, CancellationToken.None));
            Assert.Equal(IndexClaimResult.InProgress, await repository.TryClaimAsync(owner, first, Guid.NewGuid(), CancellationToken.None));
            Assert.Equal(1, await repository.RecoverAbandonedAsync(CancellationToken.None));
            Assert.Equal("indexed", (await repository.GetStatusAsync(owner, first, CancellationToken.None))!.Status);
            db.Documents.Remove((await db.Documents.SingleAsync(x => x.Id == first)));
            await db.SaveChangesAsync();
            Assert.False(await db.DocumentChunks.AnyAsync(x => x.DocumentId == first));
            Assert.False(await db.DocumentIndexStates.AnyAsync(x => x.DocumentId == first));
        }
    }

    [Fact]
    public async Task CancelledIndexClearsAttempt()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        var user = Guid.NewGuid();
        var id = Guid.NewGuid();
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new AppUser { Id = user, UserName = "user" });
        var document = new Document(id, user, "notes.txt", "text/plain", 5, DateTimeOffset.UtcNow);
        document.Pages.Add(new DocumentPage(Guid.NewGuid(), id, 1, "apple fruit"));
        db.Documents.Add(document);
        await db.SaveChangesAsync();
        var fake = new FakeEmbeddings { Cancel = true };
        var settings = Options.Create(new SemanticOptions());
        using var gate = new IndexingGate(settings);
        var service = new SemanticService(new EfVectorSearchRepository(db), fake, new TokenBoundTextChunker(fake, settings), gate, settings, NullLogger<SemanticService>.Instance);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.IndexAsync(user, id, CancellationToken.None));
        Assert.Equal("failed", (await service.GetStatusAsync(user, id, CancellationToken.None))!.Status);
        Assert.False(await db.DocumentChunks.AnyAsync());
    }

    private sealed class FakeEmbeddings : IEmbeddingService
    {
        public bool Fail { get; set; }
        public bool Cancel { get; set; }
        public string ModelId => "test-model";
        public int Dimensions => 384;
        public int MaxInputTokens => 256;
        public int CountTokens(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length + 2;
        public Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken)
        {
            if (Cancel) throw new OperationCanceledException();
            if (Fail) throw new EmbeddingModelUnavailableException("test failure");
            var vector = new float[384];
            vector[text.Contains("apple", StringComparison.OrdinalIgnoreCase) ? 0 : 1] = 1;
            return Task.FromResult(vector);
        }
    }
}

using LearnHubAI.Application.Abstractions.Documents;
using LearnHubAI.Application.Features.Documents;
using LearnHubAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace LearnHubAI.Infrastructure.Persistence;

public sealed class EfDocumentStore(AppDbContext db) : IDocumentStore
{
    public async Task SaveAsync(Document document, CancellationToken cancellationToken)
    {
        db.Documents.Add(document);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DocumentSummaryDto>> ListAsync(Guid userId, int maxItems, CancellationToken cancellationToken)
    {
        var query = db.Documents.AsNoTracking().Where(x => x.UserId == userId);
        // SQLite test databases cannot ORDER BY DateTimeOffset; PostgreSQL keeps the bounded sort in SQL.
        var rows = db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite"
            ? (await query.Select(x => new { x.Id, x.FileName, x.ContentType, x.SizeBytes, x.Status, PageCount = x.Pages.Count, x.CreatedAt })
                .ToListAsync(cancellationToken)).OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(maxItems).ToList()
            : await query
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(maxItems)
            .Select(x => new { x.Id, x.FileName, x.ContentType, x.SizeBytes, x.Status, PageCount = x.Pages.Count, x.CreatedAt })
            .ToListAsync(cancellationToken);
        return rows.Select(x => new DocumentSummaryDto(x.Id, x.FileName, x.ContentType, x.SizeBytes,
            x.Status.ToString().ToLowerInvariant(), x.PageCount, x.CreatedAt)).ToArray();
    }

    public Task<Document?> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken) =>
        db.Documents.AsNoTracking().Include(x => x.Pages).SingleOrDefaultAsync(x => x.Id == id && x.UserId == userId, cancellationToken);

    public async Task<bool> DeleteAsync(Guid userId, Guid id, CancellationToken cancellationToken) =>
        await db.Documents.Where(x => x.Id == id && x.UserId == userId).ExecuteDeleteAsync(cancellationToken) == 1;
}

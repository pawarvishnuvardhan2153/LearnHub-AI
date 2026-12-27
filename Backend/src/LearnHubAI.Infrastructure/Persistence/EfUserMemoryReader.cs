using LearnHubAI.Application.Abstractions.Conversations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LearnHubAI.Infrastructure.Persistence;

public sealed class EfUserMemoryReader(AppDbContext db) : IUserMemoryReader
{
    public async Task<IReadOnlyList<string>> GetEnabledAsync(Guid userId, CancellationToken cancellationToken)
    {
        try
        {
            if (!await db.UserMemorySettings.AsNoTracking().AnyAsync(x => x.UserId == userId && x.Enabled, cancellationToken)) return [];
            var query = db.UserMemories.AsNoTracking().Where(x => x.UserId == userId && x.IsEnabled);
            if (db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
                return (await query.Take(100).ToArrayAsync(cancellationToken)).OrderByDescending(x => x.UpdatedAt)
                    .ThenByDescending(x => x.Id).Take(10).Select(x => x.Content).ToArray();
            return await query.OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Id).Take(10)
                .Select(x => x.Content).ToArrayAsync(cancellationToken);
        }
        catch (PostgresException ex) when (ex.SqlState == "42P01") { return []; }
    }
}

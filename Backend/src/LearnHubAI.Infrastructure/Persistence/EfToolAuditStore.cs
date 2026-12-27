using LearnHubAI.Application.Features.Tools;
using LearnHubAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LearnHubAI.Infrastructure.Persistence;

public sealed class EfToolAuditStore(AppDbContext db) : IToolAuditStore
{
    public async Task StartAsync(ToolExecution execution, CancellationToken token)
    { db.ToolExecutions.Add(execution); await db.SaveChangesAsync(token); }

    public async Task FinishAsync(Guid executionId, string status, long durationMs, CancellationToken token)
    {
        var row = await db.ToolExecutions.SingleOrDefaultAsync(x => x.Id == executionId, token);
        if (row is null) return;
        row.Finish(status, durationMs);
        await db.SaveChangesAsync(token);
    }

    public async Task<IReadOnlyList<ToolExecution>> ListAsync(Guid userId, IReadOnlyCollection<Guid> messageIds, CancellationToken token)
    {
        try { return (await db.ToolExecutions.AsNoTracking().Where(x => x.UserId == userId && messageIds.Contains(x.MessageId)).ToListAsync(token)).OrderBy(x => x.CreatedAt).ToArray(); }
        catch (PostgresException ex) when (ex.SqlState == "42P01") { return []; }
    }
}

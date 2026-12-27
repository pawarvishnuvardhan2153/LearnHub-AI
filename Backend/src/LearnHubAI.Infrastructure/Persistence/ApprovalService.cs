using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LearnHubAI.Application.Features.Approvals;
using LearnHubAI.Application.Features.Workflows;
using LearnHubAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LearnHubAI.Infrastructure.Persistence;

public sealed class ApprovalService(AppDbContext db) : IApprovalService
{
    public async Task<ApprovalDto?> CreateAsync(Guid userId, Guid workflowId, string? actionType, CancellationToken token)
    {
        if (actionType != "create_study_tasks") throw new ApprovalValidationException("Unsupported action type.");
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var workflow = await db.Workflows.FirstOrDefaultAsync(x => x.Id == workflowId && x.UserId == userId && x.Status == "Completed", token);
        if (workflow is null) return null;
        if (workflow.ResultJson is null || workflow.ResultJson.Length > 65536) throw new ApprovalValidationException("The saved plan is unavailable.");
        StudyPlanResult? result;
        try { result = JsonSerializer.Deserialize<StudyPlanResult>(workflow.ResultJson); }
        catch (JsonException) { throw new ApprovalValidationException("The saved plan is invalid."); }
        if (result is null || result.Id != workflowId || result.Plan is null || result.Plan.Length != result.Days || result.Days is < 1 or > 30
            || result.Plan.Select(x => x.Day).Order().Where((x, i) => x != i + 1).Any()
            || result.Plan.Any(x => x.Activities is null or { Length: < 1 or > 5 } || x.Activities.Any(a => string.IsNullOrWhiteSpace(a) || a.Length > 300)))
            throw new ApprovalValidationException("The saved plan is invalid.");
        var tasks = result.Plan.Select(x => new ProposedStudyTask(x.Day, x.Title, string.Join(" ", x.Activities))).ToArray();
        if (tasks.Any(x => string.IsNullOrWhiteSpace(x.Title) || x.Title.Length > 120 || x.Description.Length is < 1 or > 1600))
            throw new ApprovalValidationException("The saved plan has invalid tasks.");
        var payload = JsonSerializer.Serialize(tasks);
        if (payload.Length > 65536) throw new ApprovalValidationException("The proposed tasks are too large.");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        var approval = new ApprovalRequest(userId, workflowId, payload, hash, DateTimeOffset.UtcNow.AddHours(24));
        db.ApprovalRequests.Add(approval);
        workflow.AwaitApproval();
        try { await db.SaveChangesAsync(token); await tx.CommitAsync(token); }
        catch (DbUpdateConcurrencyException) { throw new ApprovalConflictException(); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
            || db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite" && ex.InnerException?.GetType().Name == "SqliteException")
        { throw new ApprovalConflictException(); }
        return Map(approval, tasks, []);
    }

    public async Task<IReadOnlyList<ApprovalSummary>> ListAsync(Guid userId, CancellationToken token)
    {
        var query = db.ApprovalRequests.AsNoTracking().Where(x => x.UserId == userId);
        var rows = db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite"
            ? (await query.Take(1000).ToArrayAsync(token)).OrderByDescending(x => x.CreatedAt).Take(100).ToArray()
            : await query.OrderByDescending(x => x.CreatedAt).Take(100).ToArrayAsync(token);
        return rows.Select(x => new ApprovalSummary(x.Id, x.WorkflowId, x.ActionType, x.Status, x.CreatedAt, x.ExpiresAt)).ToArray();
    }

    public async Task<ApprovalDto?> GetAsync(Guid userId, Guid id, CancellationToken token)
    {
        var approval = await db.ApprovalRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, token);
        if (approval is null) return null;
        var taskIds = await db.StudyTasks.AsNoTracking().Where(x => x.UserId == userId && x.WorkflowId == approval.WorkflowId).OrderBy(x => x.DayNumber).Select(x => x.Id).ToArrayAsync(token);
        return Map(approval, DeserializePayload(approval), taskIds);
    }

    public async Task<ApprovalDto?> ApproveAsync(Guid userId, Guid id, CancellationToken token)
    {
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var approval = await db.ApprovalRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, token);
        if (approval is null) return null;
        if (approval.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            await ExpireAsync(userId, id, token);
            await tx.CommitAsync(token);
            throw new ApprovalConflictException();
        }
        var tasks = DeserializePayload(approval);
        var now = DateTimeOffset.UtcNow;
        var eligible = db.ApprovalRequests.Where(x => x.Id == id && x.UserId == userId && x.Status == "Pending");
        if (db.Database.ProviderName != "Microsoft.EntityFrameworkCore.Sqlite") eligible = eligible.Where(x => x.ExpiresAt > now);
        var changed = await eligible
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Approved").SetProperty(x => x.DecidedAt, now).SetProperty(x => x.Version, x => x.Version + 1), token);
        if (changed != 1) throw new ApprovalConflictException();
        var workflow = await db.Workflows.AsNoTracking().FirstOrDefaultAsync(x => x.Id == approval.WorkflowId && x.UserId == userId && x.Status == "AwaitingApproval", token);
        if (workflow is null) throw new ApprovalConflictException();
        var created = tasks.Select(x => new StudyTask(userId, approval.WorkflowId, x.DayNumber, x.Title, x.Description)).ToArray();
        db.StudyTasks.AddRange(created);
        await db.SaveChangesAsync(token);
        await db.ApprovalRequests.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Executed")
            .SetProperty(x => x.ExecutedAt, DateTimeOffset.UtcNow).SetProperty(x => x.Version, x => x.Version + 1), token);
        await db.Workflows.Where(x => x.Id == approval.WorkflowId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Completed")
            .SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow).SetProperty(x => x.Version, x => x.Version + 1), token);
        await tx.CommitAsync(token);
        return new(id, approval.WorkflowId, approval.ActionType, "Executed", approval.ExpiresAt, tasks, created.Select(x => x.Id).ToArray());
    }

    public async Task<ApprovalDto?> RejectAsync(Guid userId, Guid id, CancellationToken token)
    {
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var approval = await db.ApprovalRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, token);
        if (approval is null) return null;
        var now = DateTimeOffset.UtcNow;
        if (approval.ExpiresAt <= now)
        {
            await ExpireAsync(userId, id, token);
            await tx.CommitAsync(token);
            throw new ApprovalConflictException();
        }
        var tasks = DeserializePayload(approval);
        var eligible = db.ApprovalRequests.Where(x => x.Id == id && x.UserId == userId && x.Status == "Pending");
        if (db.Database.ProviderName != "Microsoft.EntityFrameworkCore.Sqlite") eligible = eligible.Where(x => x.ExpiresAt > now);
        var changed = await eligible
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Rejected").SetProperty(x => x.DecidedAt, now).SetProperty(x => x.Version, x => x.Version + 1), token);
        if (changed != 1) throw new ApprovalConflictException();
        await db.Workflows.Where(x => x.Id == approval.WorkflowId && x.UserId == userId && x.Status == "AwaitingApproval")
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Completed").SetProperty(x => x.UpdatedAt, now)
                .SetProperty(x => x.Version, x => x.Version + 1), token);
        await tx.CommitAsync(token);
        return new(id, approval.WorkflowId, approval.ActionType, "Rejected", approval.ExpiresAt, tasks, []);
    }

    public async Task<IReadOnlyList<StudyTaskDto>> ListTasksAsync(Guid userId, CancellationToken token)
    {
        var query = db.StudyTasks.AsNoTracking().Where(x => x.UserId == userId);
        var rows = db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite"
            ? (await query.Take(1000).ToArrayAsync(token)).OrderByDescending(x => x.CreatedAt).Take(200).ToArray()
            : await query.OrderByDescending(x => x.CreatedAt).Take(200).ToArrayAsync(token);
        return rows.Select(x => new StudyTaskDto(x.Id, x.WorkflowId, x.DayNumber, x.Title, x.Description, x.Status, x.UpdatedAt)).ToArray();
    }

    public async Task<StudyTaskDto?> SetTaskStatusAsync(Guid userId, Guid id, string? status, CancellationToken token)
    {
        if (status is not ("Pending" or "Completed")) throw new ApprovalValidationException("Status must be Pending or Completed.");
        var task = await db.StudyTasks.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, token);
        if (task is null) return null;
        task.SetStatus(status);
        await db.SaveChangesAsync(token);
        return new(task.Id, task.WorkflowId, task.DayNumber, task.Title, task.Description, task.Status, task.UpdatedAt);
    }

    private async Task ExpireAsync(Guid userId, Guid id, CancellationToken token)
    {
        var query = db.ApprovalRequests.Where(x => x.Id == id && x.UserId == userId && x.Status == "Pending");
        if (db.Database.ProviderName != "Microsoft.EntityFrameworkCore.Sqlite") query = query.Where(x => x.ExpiresAt <= DateTimeOffset.UtcNow);
        await query.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Expired").SetProperty(x => x.DecidedAt, DateTimeOffset.UtcNow)
            .SetProperty(x => x.Version, x => x.Version + 1), token);
    }

    private static ProposedStudyTask[] DeserializePayload(ApprovalRequest approval)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(approval.PayloadJson)));
        bool validHash;
        try { validHash = approval.PayloadHash.Length == 64 && CryptographicOperations.FixedTimeEquals(Convert.FromHexString(hash), Convert.FromHexString(approval.PayloadHash)); }
        catch (FormatException) { validHash = false; }
        if (!validHash)
            throw new ApprovalValidationException("Proposal integrity check failed.");
        try
        {
            var tasks = JsonSerializer.Deserialize<ProposedStudyTask[]>(approval.PayloadJson) ?? throw new JsonException();
            if (tasks.Length is < 1 or > 30 || tasks.Select(x => x.DayNumber).Order().Where((x, i) => x != i + 1).Any()
                || tasks.Any(x => string.IsNullOrWhiteSpace(x.Title) || x.Title.Length > 120
                    || string.IsNullOrWhiteSpace(x.Description) || x.Description.Length > 1600))
                throw new ApprovalValidationException("The proposal has invalid tasks.");
            return tasks;
        }
        catch (JsonException) { throw new ApprovalValidationException("The proposal is invalid."); }
    }
    private static ApprovalDto Map(ApprovalRequest approval, ProposedStudyTask[] tasks, Guid[] ids) =>
        new(approval.Id, approval.WorkflowId, approval.ActionType, approval.Status, approval.ExpiresAt, tasks, ids);
}

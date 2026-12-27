using System.Text.Json;
using LearnHubAI.Application.Features.Workflows;
using LearnHubAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Microsoft.Extensions.Options;

namespace LearnHubAI.Infrastructure.Persistence;

public sealed class EfStudyPlanStore(AppDbContext db, IOptions<WorkflowOptions> options) : IStudyPlanStore
{
    private readonly WorkflowOptions limits = options.Value;
    public async Task<Workflow?> StartAsync(Guid userId, string key, string requestJson, string requestHash, CancellationToken token)
    {
        var run = new Workflow(Guid.NewGuid(), userId, key, DateTimeOffset.UtcNow);
        run.SetRequest(requestJson, requestHash);
        run.Claim(Guid.NewGuid(), DateTimeOffset.UtcNow, TimeSpan.FromSeconds(limits.MaxDurationSeconds + 30), limits.MaxAttempts);
        db.Workflows.Add(run);
        try { await db.SaveChangesAsync(token); return run; }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
            || db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite" && ex.InnerException?.GetType().Name == "SqliteException")
        { db.Entry(run).State = EntityState.Detached; return null; }
    }
    public async Task<Workflow?> ClaimAsync(Guid userId, Guid id, CancellationToken token)
    {
        var now = DateTimeOffset.UtcNow;
        var leaseId = Guid.NewGuid();
        var eligible = db.Workflows.Where(x => x.Id == id && x.UserId == userId && x.Attempts < limits.MaxAttempts
            && (x.Status == "Failed" || x.Status == "Running") && x.RequestJson != "");
        if (db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            var current = await eligible.AsNoTracking().FirstOrDefaultAsync(token);
            if (current is null || current.LeaseUntil >= now) return null;
            eligible = eligible.Where(x => x.Version == current.Version);
        }
        else eligible = eligible.Where(x => x.LeaseUntil == null || x.LeaseUntil < now);
        var changed = await eligible
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Running")
                .SetProperty(x => x.LeaseId, leaseId).SetProperty(x => x.LeaseUntil, now.AddSeconds(limits.MaxDurationSeconds + 30))
                .SetProperty(x => x.CompletedAt, (DateTimeOffset?)null)
                .SetProperty(x => x.UpdatedAt, now).SetProperty(x => x.Attempts, x => x.Attempts + 1)
                .SetProperty(x => x.Version, x => x.Version + 1), token);
        if (changed != 1) return null;
        db.ChangeTracker.Clear();
        return await db.Workflows.FirstAsync(x => x.Id == id && x.UserId == userId, token);
    }
    public async Task<WorkflowStep> StartStepAsync(Guid workflowId, int number, string name, CancellationToken token)
    {
        var step = await db.WorkflowSteps.FirstOrDefaultAsync(x => x.WorkflowId == workflowId && x.StepNumber == number, token);
        if (step is null) { step = new WorkflowStep(workflowId, number, name); db.WorkflowSteps.Add(step); }
        else step.Restart();
        await db.SaveChangesAsync(token);
        return step;
    }
    public Task FinishStepAsync(WorkflowStep step, CancellationToken token) => db.SaveChangesAsync(token);
    public async Task SaveCheckpointAsync(Guid workflowId, int number, string name, string stateJson, CancellationToken token, Guid? leaseId = null)
    {
        if (stateJson.Length > limits.MaxResultCharacters) throw new WorkflowValidationException("Checkpoint is too large.");
        var run = await db.Workflows.FirstAsync(x => x.Id == workflowId, token);
        await db.Entry(run).ReloadAsync(token);
        if (run.Status != "Running" || leaseId is not null && run.LeaseId != leaseId) throw new OperationCanceledException("Workflow stopped.");
        var checkpoint = await db.WorkflowCheckpoints.FirstOrDefaultAsync(x => x.WorkflowId == workflowId && x.StepNumber == number, token);
        if (checkpoint is null) db.WorkflowCheckpoints.Add(new WorkflowCheckpoint(workflowId, number, name, stateJson));
        else checkpoint.Replace(stateJson);
        run.CompleteStep(number);
        await db.SaveChangesAsync(token);
    }
    public async Task<string?> LoadCheckpointAsync(Guid workflowId, int number, CancellationToken token)
    {
        var checkpoint = await db.WorkflowCheckpoints.AsNoTracking().FirstOrDefaultAsync(x => x.WorkflowId == workflowId && x.StepNumber == number, token);
        if (checkpoint is null) return null;
        if (checkpoint.StateVersion != 1) throw new WorkflowValidationException("Checkpoint version is unsupported.");
        return checkpoint.StateJson;
    }
    public async Task<IReadOnlyList<CheckpointSummary>> ListCheckpointsAsync(Guid userId, Guid workflowId, CancellationToken token)
    {
        if (!await db.Workflows.AnyAsync(x => x.Id == workflowId && x.UserId == userId, token)) throw new KeyNotFoundException();
        return await db.WorkflowCheckpoints.AsNoTracking().Where(x => x.WorkflowId == workflowId).OrderBy(x => x.StepNumber)
            .Select(x => new CheckpointSummary(x.StepNumber, x.StepName, x.CreatedAt)).Take(10).ToArrayAsync(token);
    }
    public async Task<bool> CancelAsync(Guid userId, Guid workflowId, CancellationToken token) =>
        await db.Workflows.Where(x => x.Id == workflowId && x.UserId == userId && (x.Status == "Running" || x.Status == "Failed"))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Cancelled").SetProperty(x => x.LeaseId, (Guid?)null)
                .SetProperty(x => x.LeaseUntil, (DateTimeOffset?)null).SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow)
                .SetProperty(x => x.Version, x => x.Version + 1), token) == 1;
    public async Task<bool> FinishAsync(Guid id, string status, string? json, CancellationToken token, Guid? leaseId = null)
    {
        var now = DateTimeOffset.UtcNow;
        var query = db.Workflows.Where(x => x.Id == id && x.Status == "Running");
        if (leaseId is not null) query = query.Where(x => x.LeaseId == leaseId);
        var changed = await query.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, status)
            .SetProperty(x => x.ResultJson, json).SetProperty(x => x.CompletedAt, now).SetProperty(x => x.UpdatedAt, now)
            .SetProperty(x => x.LeaseId, (Guid?)null).SetProperty(x => x.LeaseUntil, (DateTimeOffset?)null)
            .SetProperty(x => x.FailureReasonCode, status == "Failed" ? "workflow_failed" : null)
            .SetProperty(x => x.Version, x => x.Version + 1), token);
        return changed == 1;
    }
    public async Task<IReadOnlyList<WorkflowSummary>> ListAsync(Guid userId, CancellationToken token)
    {
        var query = db.Workflows.AsNoTracking().Where(x => x.UserId == userId);
        if (db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            var rows = await query.Take(1000).ToArrayAsync(token);
            return rows.OrderByDescending(x => x.CreatedAt).Take(50)
                .Select(x => new WorkflowSummary(x.Id, x.Status, x.WorkflowType, x.CreatedAt, x.CompletedAt)).ToArray();
        }
        return await query.OrderByDescending(x => x.CreatedAt).Take(50)
            .Select(x => new WorkflowSummary(x.Id, x.Status, x.WorkflowType, x.CreatedAt, x.CompletedAt)).ToArrayAsync(token);
    }
    public async Task<WorkflowDetail?> GetAsync(Guid userId, Guid id, CancellationToken token)
    {
        var run = await db.Workflows.AsNoTracking().Include(x => x.Steps).FirstOrDefaultAsync(x => x.UserId == userId && x.Id == id, token);
        if (run is null) return null;
        StudyPlanResult? result = null;
        if (run.ResultJson is not null) try { result = JsonSerializer.Deserialize<StudyPlanResult>(run.ResultJson); } catch (JsonException) { }
        var approvalId = await db.ApprovalRequests.AsNoTracking().Where(x => x.WorkflowId == id && x.UserId == userId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(token);
        var recoverable = run.RequestJson.Length > 0 && run.Attempts < limits.MaxAttempts && (run.Status == "Failed"
            || run.Status == "Running" && run.LeaseUntil < DateTimeOffset.UtcNow);
        return new(new(run.Id, run.Status, run.WorkflowType, run.CreatedAt, run.CompletedAt), result,
            run.Steps.OrderBy(x => x.StepNumber).Select(x => new StudyPlanStepResult(x.StepNumber, x.StepName, x.Status.ToLowerInvariant(), x.DurationMs)).ToArray(),
            run.CurrentStep, recoverable, approvalId, run.FailureReasonCode);
    }
    public async Task<int> RecoverAbandonedAsync(CancellationToken token)
    {
        var cutoff = DateTimeOffset.UtcNow.AddMinutes(-5);
        var abandoned = await db.Workflows.Where(x => x.Status == "Running" && x.LeaseUntil < DateTimeOffset.UtcNow && x.UpdatedAt < cutoff).ToArrayAsync(token);
        foreach (var run in abandoned) run.MarkFailed("interrupted");
        var ids = abandoned.Select(x => x.Id).ToArray();
        var steps = await db.WorkflowSteps.Where(x => ids.Contains(x.WorkflowId) && x.Status == "Running").ToArrayAsync(token);
        foreach (var step in steps) step.Finish("Failed", 0);
        await db.SaveChangesAsync(token);
        return abandoned.Length;
    }
}

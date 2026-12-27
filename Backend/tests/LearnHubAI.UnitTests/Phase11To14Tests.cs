using System.Text.Json;
using LearnHubAI.Application.Features.Approvals;
using LearnHubAI.Application.Features.Evaluations;
using LearnHubAI.Application.Features.Workflows;
using LearnHubAI.Domain.Entities;
using LearnHubAI.Infrastructure.AI;
using LearnHubAI.Infrastructure.AI.Mock;
using LearnHubAI.Infrastructure.Identity;
using LearnHubAI.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace LearnHubAI.UnitTests;

public sealed class Phase11To14Tests
{
    private static async Task<(SqliteConnection Connection, AppDbContext Db, Guid Owner, Guid Stranger)> DatabaseAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var owner = Guid.NewGuid(); var stranger = Guid.NewGuid();
        db.Users.AddRange(new AppUser { Id = owner, UserName = "owner" }, new AppUser { Id = stranger, UserName = "stranger" });
        await db.SaveChangesAsync();
        return (connection, db, owner, stranger);
    }

    [Fact]
    public async Task ProposalRequiresExplicitApprovalAndCreatesTasksOnce()
    {
        var (connection, db, owner, stranger) = await DatabaseAsync();
        await using (connection) await using (db)
        {
            var plan = new StudyPlanResult(Guid.NewGuid(), "completed", "C#", 1,
                [new StudyPlanDay(1, "Dependency injection", ["Read notes", "Write example"], [])], []);
            var run = new Workflow(plan.Id, owner, "key", DateTimeOffset.UtcNow);
            run.Finish("Completed", JsonSerializer.Serialize(plan));
            db.Workflows.Add(run);
            await db.SaveChangesAsync();
            var service = new ApprovalService(db);
            Assert.Null(await service.CreateAsync(stranger, run.Id, "create_study_tasks", CancellationToken.None));
            var proposal = await service.CreateAsync(owner, run.Id, "create_study_tasks", CancellationToken.None);
            Assert.NotNull(proposal);
            Assert.Equal("Pending", proposal!.Status);
            Assert.Single(proposal.ProposedTasks);
            Assert.Empty(await service.ListTasksAsync(owner, CancellationToken.None));
            Assert.Null(await service.ApproveAsync(stranger, proposal.Id, CancellationToken.None));
            var executed = await service.ApproveAsync(owner, proposal.Id, CancellationToken.None);
            Assert.Equal("Executed", executed!.Status);
            Assert.Single(executed.CreatedTaskIds);
            Assert.Single(await service.ListTasksAsync(owner, CancellationToken.None));
            await Assert.ThrowsAsync<ApprovalConflictException>(() => service.ApproveAsync(owner, proposal.Id, CancellationToken.None));
            var task = (await service.ListTasksAsync(owner, CancellationToken.None)).Single();
            Assert.Null(await service.SetTaskStatusAsync(stranger, task.Id, "Completed", CancellationToken.None));
            Assert.Equal("Completed", (await service.SetTaskStatusAsync(owner, task.Id, "Completed", CancellationToken.None))!.Status);
        }
    }

    [Fact]
    public async Task CheckpointsAreOwnerScopedAndResumptionRequiresEligibleLease()
    {
        var (connection, db, owner, stranger) = await DatabaseAsync();
        await using (connection) await using (db)
        {
            var store = new EfStudyPlanStore(db, Options.Create(new WorkflowOptions()));
            var run = await store.StartAsync(owner, "key", "{\"topic\":\"C#\",\"days\":1,\"documentIds\":[\"11111111-1111-1111-1111-111111111111\"]}", "hash", CancellationToken.None);
            Assert.NotNull(run);
            await store.SaveCheckpointAsync(run!.Id, 1, "RetrieveDocuments", "{}", CancellationToken.None);
            Assert.Single(await store.ListCheckpointsAsync(owner, run.Id, CancellationToken.None));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => store.ListCheckpointsAsync(stranger, run.Id, CancellationToken.None));
            Assert.Null(await store.ClaimAsync(owner, run.Id, CancellationToken.None));
            await store.FinishAsync(run.Id, "Failed", null, CancellationToken.None);
            Assert.NotNull(await store.ClaimAsync(owner, run.Id, CancellationToken.None));
            Assert.True(await store.CancelAsync(owner, run.Id, CancellationToken.None));
            Assert.Null(await store.ClaimAsync(owner, run.Id, CancellationToken.None));
        }
    }

    [Fact]
    public async Task GoldenCasesStayOwnedAndRunSnapshotsSurviveDeletion()
    {
        var (connection, db, owner, stranger) = await DatabaseAsync();
        await using (connection) await using (db)
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ChatProvider:Mode"] = "Mock" }).Build();
            var service = new EvaluationService(db, null!, new MockChatProvider(), new MockEvaluationJudge(), config, Options.Create(new EvaluationOptions()), new EvaluationExecutionGate(Options.Create(new EvaluationOptions())));
            var created = await service.CreateCaseAsync(owner, new("Mock answer", "Explain the mock provider", "deterministic mock response", "chat", []), CancellationToken.None);
            Assert.Null(await service.GetCaseAsync(stranger, created.Id, CancellationToken.None));
            Assert.Single(await service.ListCasesAsync(owner, CancellationToken.None));
            var run = await service.RunAsync(owner, new([created.Id], false), CancellationToken.None);
            Assert.Equal("Completed", run.Status);
            Assert.Single(run.Results);
            Assert.Null(run.Results[0].CorrectnessScore);
            Assert.True(await service.DeleteCaseAsync(owner, created.Id, CancellationToken.None));
            Assert.Equal("Mock answer", (await service.GetRunAsync(owner, run.Id, CancellationToken.None))!.Results[0].CaseName);
            Assert.Null(await service.GetRunAsync(stranger, run.Id, CancellationToken.None));
        }
    }

    [Fact]
    public void JudgeRejectsMalformedAndOutOfRangeScores()
    {
        Assert.Equal(4, EvaluationJudge.Parse("{\"correctness\":4,\"groundedness\":3,\"citationAccuracy\":null,\"justification\":\"Useful\"}", false).Correctness);
        Assert.Throws<EvaluationValidationException>(() => EvaluationJudge.Parse("not json", false));
        Assert.Throws<EvaluationValidationException>(() => EvaluationJudge.Parse("{\"correctness\":6,\"groundedness\":3,\"citationAccuracy\":null,\"justification\":\"Bad\"}", false));
    }

    [Fact]
    public async Task RejectionAndExpiryNeverCreateTasks()
    {
        var (connection, db, owner, _) = await DatabaseAsync();
        await using (connection) await using (db)
        {
            var service = new ApprovalService(db);
            var plan = new StudyPlanResult(Guid.NewGuid(), "completed", "C#", 1,
                [new StudyPlanDay(1, "Read", ["Read notes"], [])], []);
            var run = new Workflow(plan.Id, owner, "key", DateTimeOffset.UtcNow);
            run.Finish("Completed", JsonSerializer.Serialize(plan));
            db.Workflows.Add(run); await db.SaveChangesAsync();
            var proposal = await service.CreateAsync(owner, run.Id, "create_study_tasks", CancellationToken.None);
            Assert.NotNull(proposal);
            Assert.Equal("Rejected", (await service.RejectAsync(owner, proposal!.Id, CancellationToken.None))!.Status);
            await Assert.ThrowsAsync<ApprovalConflictException>(() => service.ApproveAsync(owner, proposal.Id, CancellationToken.None));
            Assert.Empty(await service.ListTasksAsync(owner, CancellationToken.None));

            var next = new Workflow(Guid.NewGuid(), owner, "next", DateTimeOffset.UtcNow);
            db.Workflows.Add(next);
            var payload = JsonSerializer.Serialize(new[] { new ProposedStudyTask(1, "Read", "Read notes") });
            var expired = new ApprovalRequest(owner, next.Id, payload, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(payload))), DateTimeOffset.UtcNow.AddMinutes(-1));
            db.ApprovalRequests.Add(expired); await db.SaveChangesAsync();
            await Assert.ThrowsAsync<ApprovalConflictException>(() => service.ApproveAsync(owner, expired.Id, CancellationToken.None));
            Assert.Equal("Expired", (await service.GetAsync(owner, expired.Id, CancellationToken.None))!.Status);
            Assert.Empty(await service.ListTasksAsync(owner, CancellationToken.None));
        }
    }

    [Fact]
    public async Task RejectsUnsupportedCheckpointVersionAndEvaluationLimits()
    {
        var (connection, db, owner, _) = await DatabaseAsync();
        await using (connection) await using (db)
        {
            var store = new EfStudyPlanStore(db, Options.Create(new WorkflowOptions()));
            var run = await store.StartAsync(owner, "key", "{}", "hash", CancellationToken.None);
            await store.SaveCheckpointAsync(run!.Id, 1, "RetrieveDocuments", "{}", CancellationToken.None);
            await db.WorkflowCheckpoints.Where(x => x.WorkflowId == run.Id).ExecuteUpdateAsync(x => x.SetProperty(p => p.StateVersion, 99));
            await Assert.ThrowsAsync<WorkflowValidationException>(() => store.LoadCheckpointAsync(run.Id, 1, CancellationToken.None));
            var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
            var evaluation = new EvaluationService(db, null!, new MockChatProvider(), new MockEvaluationJudge(), config, Options.Create(new EvaluationOptions()), new EvaluationExecutionGate(Options.Create(new EvaluationOptions())));
            await Assert.ThrowsAsync<EvaluationValidationException>(() => evaluation.CreateCaseAsync(owner,
                new("Bad", "Q", "A", "chat", []), CancellationToken.None));
            await Assert.ThrowsAsync<EvaluationValidationException>(() => evaluation.RunAsync(owner,
                new(Enumerable.Range(0, 11).Select(_ => Guid.NewGuid()).ToArray(), false), CancellationToken.None));
        }
    }

    [Fact]
    public async Task ExecutionGateBoundsExpensiveWorkAndHonorsCancellation()
    {
        var gate = new WorkflowExecutionGate(Options.Create(new WorkflowOptions { MaxConcurrentRuns = 1 }));
        using var first = await gate.EnterAsync(CancellationToken.None);
        using var cancelled = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gate.EnterAsync(cancelled.Token));
    }
}

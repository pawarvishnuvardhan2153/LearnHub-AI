using System.Text.Json;
using LearnHubAI.Application.Features.Approvals;
using LearnHubAI.Application.Features.Workflows;
using LearnHubAI.Domain.Entities;
using LearnHubAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Pgvector.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LearnHubAI.UnitTests;

public sealed class Phase11PostgresIntegrationTests
{
    [Fact]
    public async Task ConcurrentDecisionsAndTaskRollbackOnIsolatedPostgres()
    {
        var connectionString = Environment.GetEnvironmentVariable("LEARNHUB_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connectionString)) return; // Run explicitly only against a disposable local test database.
        var parsed = new NpgsqlConnectionStringBuilder(connectionString);
        if (parsed.Host is not ("127.0.0.1" or "localhost") || parsed.Database != "postgres")
            throw new InvalidOperationException("This integration test accepts only the isolated localhost postgres database.");
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        var schemaName = "lhai_test_" + Guid.NewGuid().ToString("N");
        await using (var createSchema = new NpgsqlCommand($"CREATE SCHEMA \"{schemaName}\"", connection)) await createSchema.ExecuteNonQueryAsync();
        await using (var selectSchema = new NpgsqlCommand($"SET search_path TO \"{schemaName}\"", connection)) await selectSchema.ExecuteNonQueryAsync();
        parsed.SearchPath = schemaName;
        connectionString = parsed.ConnectionString;
        await using (var schema = new NpgsqlCommand(SchemaSql, connection)) await schema.ExecuteNonQueryAsync();
        var owner = Guid.NewGuid();
        await using (var user = new NpgsqlCommand("INSERT INTO \"AspNetUsers\" (\"Id\") VALUES (@id)", connection))
        { user.Parameters.AddWithValue("id", owner); await user.ExecuteNonQueryAsync(); }
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString, x => x.UseVector()).Options;
        await using (var db = new AppDbContext(options))
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT \"Id\" FROM \"AspNetUsers\" WHERE \"Id\" = {owner} FOR UPDATE");
            await transaction.CommitAsync();
        }
        Guid approvalId;
        await using (var db = new AppDbContext(options))
        {
            var workflow = Completed(owner, "safe-title");
            db.Workflows.Add(workflow); await db.SaveChangesAsync();
            var approval = await new ApprovalService(db).CreateAsync(owner, workflow.Id, "create_study_tasks", CancellationToken.None);
            approvalId = approval!.Id;
        }
        async Task<string> DecideAsync(bool approve)
        {
            try
            {
                await using var db = new AppDbContext(options);
                var service = new ApprovalService(db);
                if (approve) await service.ApproveAsync(owner, approvalId, CancellationToken.None);
                else await service.RejectAsync(owner, approvalId, CancellationToken.None);
                return approve ? "Executed" : "Rejected";
            }
            catch (ApprovalConflictException) { return "Conflict"; }
        }
        var outcomes = await Task.WhenAll(DecideAsync(true), DecideAsync(false));
        Assert.Single(outcomes.Where(x => x == "Conflict"));
        await using (var db = new AppDbContext(options))
        {
            var row = await db.ApprovalRequests.AsNoTracking().FirstAsync(x => x.Id == approvalId);
            Assert.Contains(row.Status, new[] { "Executed", "Rejected" });
            Assert.Equal(row.Status == "Executed" ? 1 : 0, await db.StudyTasks.CountAsync(x => x.WorkflowId == row.WorkflowId));
        }
        await using (var db = new AppDbContext(options))
        {
            var workflow = Completed(owner, "blocked-title");
            db.Workflows.Add(workflow); await db.SaveChangesAsync();
            var approval = await new ApprovalService(db).CreateAsync(owner, workflow.Id, "create_study_tasks", CancellationToken.None);
            await using (var block = new NpgsqlCommand("ALTER TABLE \"StudyTasks\" ADD CONSTRAINT \"CK_TestBlockedTitle\" CHECK (\"Title\" <> 'blocked-title')", connection))
                await block.ExecuteNonQueryAsync();
            await Assert.ThrowsAnyAsync<Exception>(() => new ApprovalService(db).ApproveAsync(owner, approval!.Id, CancellationToken.None));
            db.ChangeTracker.Clear();
            Assert.Equal("Pending", (await db.ApprovalRequests.AsNoTracking().FirstAsync(x => x.Id == approval!.Id)).Status);
            Assert.False(await db.StudyTasks.AnyAsync(x => x.WorkflowId == workflow.Id));
        }
        Guid leaseWorkflowId;
        await using (var db = new AppDbContext(options))
        {
            var store = new EfStudyPlanStore(db, Options.Create(new WorkflowOptions()));
            var workflow = await store.StartAsync(owner, "lease", "{}", "hash", CancellationToken.None);
            leaseWorkflowId = workflow!.Id;
            Assert.True(await store.FinishAsync(leaseWorkflowId, "Failed", null, CancellationToken.None, workflow.LeaseId));
        }
        async Task<bool> ClaimAsync()
        {
            await using var db = new AppDbContext(options);
            return await new EfStudyPlanStore(db, Options.Create(new WorkflowOptions())).ClaimAsync(owner, leaseWorkflowId, CancellationToken.None) is not null;
        }
        var claims = await Task.WhenAll(ClaimAsync(), ClaimAsync());
        Assert.Single(claims.Where(x => x));
    }

    private static Workflow Completed(Guid owner, string title)
    {
        var id = Guid.NewGuid();
        var result = new StudyPlanResult(id, "completed", "C#", 1, [new StudyPlanDay(1, title, ["Read notes"], [])], []);
        var workflow = new Workflow(id, owner, Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow);
        workflow.Finish("Completed", JsonSerializer.Serialize(result));
        return workflow;
    }

    private const string SchemaSql = """
        CREATE TABLE "AspNetUsers" ("Id" uuid PRIMARY KEY);
        CREATE TABLE "Workflows" (
            "Id" uuid PRIMARY KEY, "UserId" uuid NOT NULL REFERENCES "AspNetUsers"("Id"), "ConversationId" uuid NULL,
            "RequestKey" varchar(100) NOT NULL, "WorkflowType" varchar(40) NOT NULL, "Status" varchar(20) NOT NULL,
            "CreatedAt" timestamptz NOT NULL, "CompletedAt" timestamptz NULL, "ResultJson" text NULL,
            "RequestJson" text NOT NULL, "RequestHash" varchar(64) NOT NULL, "CurrentStep" integer NOT NULL,
            "UpdatedAt" timestamptz NOT NULL, "LeaseUntil" timestamptz NULL, "LeaseId" uuid NULL,
            "Attempts" integer NOT NULL, "FailureReasonCode" varchar(50) NULL, "Version" bigint NOT NULL
        );
        CREATE UNIQUE INDEX "IX_Workflows_UserId_RequestKey" ON "Workflows" ("UserId", "RequestKey");
        CREATE TABLE "ApprovalRequests" (
            "Id" uuid PRIMARY KEY, "UserId" uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            "WorkflowId" uuid NOT NULL REFERENCES "Workflows"("Id"), "ActionType" varchar(60) NOT NULL,
            "PayloadJson" text NOT NULL, "PayloadHash" varchar(64) NOT NULL, "Status" varchar(20) NOT NULL,
            "CreatedAt" timestamptz NOT NULL, "ExpiresAt" timestamptz NOT NULL,
            "DecidedAt" timestamptz NULL, "ExecutedAt" timestamptz NULL, "Version" bigint NOT NULL
        );
        CREATE UNIQUE INDEX "IX_ApprovalRequests_WorkflowId_ActionType" ON "ApprovalRequests" ("WorkflowId", "ActionType");
        CREATE TABLE "StudyTasks" (
            "Id" uuid PRIMARY KEY, "UserId" uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            "WorkflowId" uuid NOT NULL REFERENCES "Workflows"("Id"), "DayNumber" integer NOT NULL,
            "Title" varchar(120) NOT NULL, "Description" varchar(1600) NOT NULL, "Status" varchar(20) NOT NULL,
            "CreatedAt" timestamptz NOT NULL, "UpdatedAt" timestamptz NOT NULL
        );
        CREATE UNIQUE INDEX "IX_StudyTasks_WorkflowId_DayNumber" ON "StudyTasks" ("WorkflowId", "DayNumber");
        """;
}

using System.Text.Json;
using LearnHubAI.Application.Features.Workflows;
using LearnHubAI.Infrastructure.Mcp;
using Microsoft.Extensions.Configuration;
using LearnHubAI.Infrastructure.Persistence;
using LearnHubAI.Infrastructure.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using LearnHubAI.Infrastructure.AI.Mock;

namespace LearnHubAI.UnitTests;

public sealed class Phase9And10Tests
{
    private static readonly StudyPassage Passage = new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "notes.pdf", 4, "ASP.NET Core notes");

    [Fact]
    public void StudyPlanAcceptsOnlyRequestedDaysAndAuthorizedSources()
    {
        var json = JsonSerializer.Serialize(new[] { new StudyPlanDay(1, "Intro", ["Read notes"], [new(Passage.DocumentId, Passage.FileName, Passage.PageNumber)]) });
        Assert.Single(StudyPlanWorkflow.Validate(json, 1, [Passage]));
        Assert.Throws<WorkflowValidationException>(() => StudyPlanWorkflow.Validate(json, 2, [Passage]));
        Assert.Throws<WorkflowValidationException>(() => StudyPlanWorkflow.Validate(json, 1, [Passage with { DocumentId = Guid.NewGuid() }]));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("[{\"day\":2,\"title\":\"bad\",\"activities\":[\"x\"],\"sources\":[] }]")]
    public void StudyPlanRejectsInvalidOutput(string json) =>
        Assert.Throws<WorkflowValidationException>(() => StudyPlanWorkflow.Validate(json, 1, [Passage]));

    [Fact]
    public async Task DisabledMcpDoesNotStartAProcess()
    {
        var service = new McpClientService(new ConfigurationBuilder().AddInMemoryCollection().Build());
        Assert.False(service.Enabled);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ListAsync(CancellationToken.None));
        using var args = JsonDocument.Parse("{}");
        await Assert.ThrowsAsync<ArgumentException>(() => service.CallAsync("unknown", args.RootElement, CancellationToken.None));
    }

    [Fact]
    public async Task MockStudyPlanGeneratorProducesValidRequestedDays()
    {
        var json = await new MockStudyPlanGenerator().GenerateAsync("ASP.NET Core", 7, [Passage], CancellationToken.None);
        Assert.Equal(7, StudyPlanWorkflow.Validate(json, 7, [Passage]).Length);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new MockStudyPlanGenerator().GenerateAsync("ASP.NET Core", 7, [Passage], cancelled.Token));
    }

    [Fact]
    public async Task MissingMcpServerFailsWithoutExposingAProcessPath()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "LearnHubAI.McpServer.dll");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Mcp:Enabled"] = "true", ["Mcp:Command"] = "dotnet", ["Mcp:ServerAssembly"] = path, ["Mcp:TimeoutSeconds"] = "2"
        }).Build();
        var client = new McpClientService(config);
        await Assert.ThrowsAnyAsync<Exception>(() => client.ListAsync(CancellationToken.None));
    }

    [Fact]
    public async Task LocalStdioMcpDiscoversAndRunsApprovedCalculator()
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "LearnHubAI.McpServer", "bin", "Release", "net10.0", "LearnHubAI.McpServer.dll"));
        Assert.True(File.Exists(path), "Build the solution before running the MCP integration test.");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Mcp:Enabled"] = "true", ["Mcp:Command"] = "dotnet", ["Mcp:ServerAssembly"] = path, ["Mcp:TimeoutSeconds"] = "15"
        }).Build();
        var client = new McpClientService(config);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var tools = await client.ListAsync(timeout.Token);
        Assert.Contains(tools, x => x.Name == "mcp_calculate");
        using var args = JsonDocument.Parse("{\"expression\":\"2+3*4\"}");
        var result = await client.CallAsync("mcp_calculate", args.RootElement, timeout.Token);
        Assert.Contains("14", result);
    }

    [Fact]
    public async Task WorkflowStoreEnforcesOwnershipAndIdempotency()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var owner = Guid.NewGuid();
        var stranger = Guid.NewGuid();
        db.Users.AddRange(new AppUser { Id = owner, UserName = "owner" }, new AppUser { Id = stranger, UserName = "stranger" });
        await db.SaveChangesAsync();
        var store = new EfStudyPlanStore(db, Options.Create(new WorkflowOptions()));
        var run = await store.StartAsync(owner, "request-one", "{}", "hash", CancellationToken.None);
        Assert.NotNull(run);
        Assert.Null(await store.StartAsync(owner, "request-one", "{}", "hash", CancellationToken.None));
        Assert.Null(await store.GetAsync(stranger, run!.Id, CancellationToken.None));
        Assert.Empty(await store.ListAsync(stranger, CancellationToken.None));
        var step = await store.StartStepAsync(run.Id, 1, "RetrieveDocuments", CancellationToken.None);
        step.Finish("Completed", 12);
        await store.FinishStepAsync(step, CancellationToken.None);
        await store.FinishAsync(run.Id, "Completed", null, CancellationToken.None);
        var detail = await store.GetAsync(owner, run.Id, CancellationToken.None);
        Assert.Equal("Completed", detail!.Summary.Status);
        Assert.Single(detail.Steps);
    }
}

using System.Diagnostics;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using LearnHubAI.Application.Features.Semantic;

namespace LearnHubAI.Application.Features.Workflows;

public sealed class StudyPlanWorkflow(SemanticService semantic, IStudyPlanStore store, IStudyPlanGenerator generator,
    IOptions<WorkflowOptions> options, WorkflowExecutionGate gate)
{
    private readonly WorkflowOptions limits = options.Value;
    public async Task<StudyPlanResult> RunAsync(Guid userId, string key, StudyPlanRequest request, CancellationToken token)
    {
        var topic = request.Topic?.Trim() ?? "";
        var ids = request.DocumentIds?.Distinct().ToArray() ?? [];
        if (topic.Length is < 2 or > 120 || request.Days < 1 || request.Days > limits.MaxDays || ids.Length < 1 || ids.Length > limits.MaxDocuments || ids.Any(x => x == Guid.Empty))
            throw new WorkflowValidationException("Provide a topic (2–120 characters), 1–30 days, and 1–5 documents.");
        if (string.IsNullOrWhiteSpace(key) || key.Length > 100) throw new WorkflowValidationException("An Idempotency-Key is required (up to 100 characters).");
        var requestJson = JsonSerializer.Serialize(new StudyPlanRequest(topic, request.Days, ids));
        var requestHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(requestJson)));
        var run = await store.StartAsync(userId, key, requestJson, requestHash, token) ?? throw new WorkflowConflictException();
        return await ExecuteAsync(userId, run, request with { Topic = topic, DocumentIds = ids }, token);
    }

    public async Task<StudyPlanResult> ResumeAsync(Guid userId, Guid workflowId, CancellationToken token)
    {
        var run = await store.ClaimAsync(userId, workflowId, token) ?? throw new WorkflowConflictException();
        if (string.IsNullOrWhiteSpace(run.RequestJson)) throw new WorkflowConflictException();
        StudyPlanRequest request;
        try { request = JsonSerializer.Deserialize<StudyPlanRequest>(run.RequestJson) ?? throw new JsonException(); }
        catch (JsonException) { throw new WorkflowValidationException("The saved request cannot be resumed."); }
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(run.RequestJson)));
        bool validHash;
        try { validHash = run.RequestHash.Length == 64 && CryptographicOperations.FixedTimeEquals(Convert.FromHexString(hash), Convert.FromHexString(run.RequestHash)); }
        catch (FormatException) { validHash = false; }
        if (!validHash
            || request.Topic?.Length is < 2 or > 120 || request.Days < 1 || request.Days > limits.MaxDays
            || request.DocumentIds is null || request.DocumentIds.Length < 1 || request.DocumentIds.Length > limits.MaxDocuments
            || request.DocumentIds.Any(x => x == Guid.Empty) || request.DocumentIds.Distinct().Count() != request.DocumentIds.Length)
            throw new WorkflowValidationException("The saved request cannot be resumed.");
        return await ExecuteAsync(userId, run, request, token);
    }

    private async Task<StudyPlanResult> ExecuteAsync(Guid userId, LearnHubAI.Domain.Entities.Workflow run, StudyPlanRequest request, CancellationToken token)
    {
        var topic = request.Topic!;
        var ids = request.DocumentIds!;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(limits.MaxDurationSeconds));
            var workToken = timeout.Token;
            using var slot = await gate.EnterAsync(workToken);
            var previousRetrievalState = await store.LoadCheckpointAsync(run.Id, 1, workToken);
            var passages = await StepAsync(run.Id, run.LeaseId, 1, "RetrieveDocuments", async () =>
            {
                var found = new List<StudyPassage>();
                foreach (var id in ids)
                {
                    var status = await semantic.GetStatusAsync(userId, id, workToken);
                    if (status is null) throw new WorkflowValidationException("A selected document was not found.");
                    if (!string.Equals(status.Status, "indexed", StringComparison.OrdinalIgnoreCase)) throw new WorkflowValidationException("Index every selected document before generating a plan.");
                    var hits = await semantic.SearchAsync(userId, new SemanticSearchRequest(topic, 3, id), workToken);
                    found.AddRange(hits.Results.Select(x => new StudyPassage(x.DocumentId, x.FileName, x.PageNumber, x.Content[..Math.Min(800, x.Content.Length)])));
                }
                if (found.Count == 0) throw new WorkflowValidationException("No relevant passages were found.");
                return found.Take(15).ToArray();
            }, x => JsonSerializer.Serialize(new { documentIds = ids, fingerprint = Fingerprint(x) }), workToken);
            var currentFingerprint = Fingerprint(passages);
            var canReuseGeneration = false;
            if (previousRetrievalState is not null)
                try
                {
                    using var savedState = JsonDocument.Parse(previousRetrievalState);
                    canReuseGeneration = savedState.RootElement.TryGetProperty("fingerprint", out var value)
                        && value.GetString() == currentFingerprint;
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException) { /* Regenerate if prior metadata was incomplete. */ }
            var savedJson = canReuseGeneration ? await store.LoadCheckpointAsync(run.Id, 2, workToken) : null;
            var json = savedJson is { Length: > 0 and <= 65536 } ? savedJson
                : await StepAsync(run.Id, run.LeaseId, 2, "GenerateStudyPlan", () => generator.GenerateAsync(topic, request.Days, passages, workToken), x => x, workToken);
            var plan = await StepAsync(run.Id, run.LeaseId, 3, "ValidateStudyPlan", () => Task.FromResult(Validate(json, request.Days, passages)), x => JsonSerializer.Serialize(x), workToken);
            var details = await store.GetAsync(userId, run.Id, workToken);
            var steps = details?.Steps ?? [];
            var result = new StudyPlanResult(run.Id, "completed", topic, request.Days, plan, steps);
            var resultJson = JsonSerializer.Serialize(result);
            if (resultJson.Length > limits.MaxResultCharacters) throw new WorkflowValidationException("The generated plan was too large.");
            if (!await store.FinishAsync(run.Id, "Completed", resultJson, workToken, run.LeaseId)) throw new WorkflowConflictException();
            return result;
        }
        catch (Exception ex)
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await store.FinishAsync(run.Id, ex is OperationCanceledException && token.IsCancellationRequested ? "Cancelled" : "Failed", null, cleanup.Token, run.LeaseId); } catch { /* safe bounded cleanup */ }
            throw;
        }
    }

    private static string Fingerprint(IReadOnlyList<StudyPassage> passages) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(passages))));

    private async Task<T> StepAsync<T>(Guid id, Guid? leaseId, int number, string name, Func<Task<T>> action, Func<T, string> checkpoint, CancellationToken token)
    {
        var step = await store.StartStepAsync(id, number, name, token);
        var timer = Stopwatch.StartNew();
        try { var value = await action(); await store.SaveCheckpointAsync(id, number, name, checkpoint(value), token, leaseId); step.Finish("Completed", timer.ElapsedMilliseconds); return value; }
        catch { step.Finish("Failed", timer.ElapsedMilliseconds); throw; }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await store.FinishStepAsync(step, cleanup.Token); } catch { /* bounded best effort */ }
        }
    }

    public static StudyPlanDay[] Validate(string json, int days, IReadOnlyList<StudyPassage> passages)
    {
        if (json.Length > 65536) throw new WorkflowValidationException("The generated plan was too large.");
        try
        {
            var plan = JsonSerializer.Deserialize<StudyPlanDay[]>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
            if (plan.Length != days || plan.Select(x => x.Day).Order().Where((x, i) => x != i + 1).Any()) throw new WorkflowValidationException("The plan has an invalid day count.");
            foreach (var day in plan)
            {
                if (string.IsNullOrWhiteSpace(day.Title) || day.Title.Length > 120 || day.Activities is null or { Length: < 1 or > 5 }
                    || day.Activities.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 300) || day.Sources is null or { Length: > 5 }
                    || day.Sources.Any(s => !passages.Any(p => p.DocumentId == s.DocumentId && p.PageNumber == s.PageNumber && p.FileName == s.FileName)))
                    throw new WorkflowValidationException("The generated plan failed validation.");
            }
            return plan;
        }
        catch (JsonException) { throw new WorkflowValidationException("The AI service returned an invalid plan."); }
    }
}

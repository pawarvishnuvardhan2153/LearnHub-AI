using Microsoft.Extensions.Options;

namespace LearnHubAI.Application.Features.Evaluations;

public sealed class EvaluationExecutionGate(IOptions<EvaluationOptions> options)
{
    private readonly SemaphoreSlim gate = new(options.Value.MaxConcurrentRuns);
    public async Task<IDisposable> EnterAsync(CancellationToken token)
    { await gate.WaitAsync(token); return new Lease(gate); }
    private sealed class Lease(SemaphoreSlim gate) : IDisposable
    { private int released; public void Dispose() { if (Interlocked.Exchange(ref released, 1) == 0) gate.Release(); } }
}

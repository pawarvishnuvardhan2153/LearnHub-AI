using Microsoft.Extensions.Options;

namespace LearnHubAI.Application.Features.Semantic;

public sealed class IndexingGate : IDisposable
{
    private readonly SemaphoreSlim semaphore;

    public IndexingGate(IOptions<SemanticOptions> options) => semaphore = new(options.Value.MaxConcurrentIndexing);

    public async Task<IDisposable> EnterAsync(CancellationToken cancellationToken)
    {
        await semaphore.WaitAsync(cancellationToken);
        return new Releaser(semaphore);
    }

    public void Dispose() => semaphore.Dispose();

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        public void Dispose() => semaphore.Release();
    }
}

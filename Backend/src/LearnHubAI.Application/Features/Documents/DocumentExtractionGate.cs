namespace LearnHubAI.Application.Features.Documents;

public sealed class DocumentExtractionGate(DocumentOptions options) : IDisposable
{
    private readonly SemaphoreSlim semaphore = new(options.MaxConcurrentExtractions);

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

using System.Net;
using System.Net.Http.Headers;
using LearnHubAI.Domain.Entities;
using LearnHubAI.Domain.Enums;
using LearnHubAI.Infrastructure.AI.Groq;
using Microsoft.Extensions.Options;

namespace LearnHubAI.UnitTests;

public sealed class Phase13ReliabilityTests
{
    private static readonly ChatMessage[] Prompt = [new(MessageRole.User, "Hello")];
    private static GroqChatProvider Provider(HttpMessageHandler handler, int retries = 2) => new(new HttpClient(handler) { BaseAddress = new Uri("https://example.invalid/") },
        Options.Create(new GroqOptions { ApiKey = "test-only", Model = "test-model", MaxRetries = retries, MaxRetryDelaySeconds = 1 }));
    private static async Task<string> ReadAsync(GroqChatProvider provider)
    {
        var parts = new List<string>();
        await foreach (var part in provider.StreamAsync(Prompt, CancellationToken.None)) parts.Add(part);
        return string.Join("", parts);
    }
    [Fact]
    public async Task Retries429BeforeStreamingAndRespectsBudget()
    {
        var handler = new SequenceHandler([HttpStatusCode.TooManyRequests, HttpStatusCode.OK]);
        Assert.Equal("Hello", await ReadAsync(Provider(handler)));
        Assert.Equal(2, handler.Calls);
        var exhausted = new SequenceHandler([HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable]);
        await Assert.ThrowsAsync<ChatProviderException>(() => ReadAsync(Provider(exhausted)));
        Assert.Equal(3, exhausted.Calls);
    }
    [Fact]
    public async Task NeverRetriesAfterAStreamHasStarted()
    {
        var handler = new SequenceHandler([HttpStatusCode.OK], badStream: true);
        await Assert.ThrowsAsync<ChatProviderException>(() => ReadAsync(Provider(handler)));
        Assert.Equal(1, handler.Calls);
    }
    [Fact]
    public async Task LongRetryAfterReturnsRateLimitWithoutRetryingEarly()
    {
        var handler = new SequenceHandler([HttpStatusCode.TooManyRequests], retryAfter: TimeSpan.FromSeconds(30));
        await Assert.ThrowsAsync<ChatProviderException>(() => ReadAsync(Provider(handler)));
        Assert.Equal(1, handler.Calls);
    }
    private sealed class SequenceHandler(IReadOnlyList<HttpStatusCode> statuses, bool badStream = false, TimeSpan? retryAfter = null) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var status = statuses[Math.Min(Calls++, statuses.Count - 1)];
            var response = new HttpResponseMessage(status);
            if (status == HttpStatusCode.TooManyRequests) response.Headers.RetryAfter = new RetryConditionHeaderValue(retryAfter ?? TimeSpan.Zero);
            response.Content = new StringContent(badStream ? "data: {not json}\n\n" : "data: {\"choices\":[{\"delta\":{\"content\":\"Hello\"}}]}\n\ndata: [DONE]\n\n");
            return Task.FromResult(response);
        }
    }
}

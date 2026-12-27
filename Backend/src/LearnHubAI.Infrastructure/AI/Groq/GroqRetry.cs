using System.Net;

namespace LearnHubAI.Infrastructure.AI.Groq;

internal static class GroqRetry
{
    public static async Task<HttpResponseMessage> SendAsync(HttpClient client, Func<HttpRequestMessage> requestFactory,
        HttpCompletionOption completion, GroqOptions options, CancellationToken token)
    {
        var retries = Math.Clamp(options.MaxRetries, 0, 3);
        for (var attempt = 0; ; attempt++)
        {
            using var request = requestFactory();
            HttpResponseMessage response;
            try { response = await client.SendAsync(request, completion, token); }
            catch (HttpRequestException) when (attempt < retries)
            { await Task.Delay(Delay(attempt, null, options), token); continue; }
            if (attempt >= retries || response.StatusCode != HttpStatusCode.TooManyRequests && (int)response.StatusCode < 500)
                return response;
            var retryAfter = response.Headers.RetryAfter?.Delta;
            if (retryAfter is null && response.Headers.RetryAfter?.Date is { } when)
                retryAfter = when - DateTimeOffset.UtcNow;
            if (retryAfter > TimeSpan.FromSeconds(Math.Clamp(options.MaxRetryDelaySeconds, 1, 10)))
                return response;
            var delay = Delay(attempt, retryAfter, options);
            response.Dispose();
            await Task.Delay(delay, token);
        }
    }
    private static TimeSpan Delay(int attempt, TimeSpan? retryAfter, GroqOptions options)
    {
        var maximum = Math.Clamp(options.MaxRetryDelaySeconds, 1, 10);
        var baseMs = Math.Min(maximum * 1000, 250 * (1 << attempt) + Random.Shared.Next(0, 250));
        return retryAfter is { } requested ? TimeSpan.FromMilliseconds(Math.Clamp(requested.TotalMilliseconds, 0, maximum * 1000))
            : TimeSpan.FromMilliseconds(baseMs);
    }
}

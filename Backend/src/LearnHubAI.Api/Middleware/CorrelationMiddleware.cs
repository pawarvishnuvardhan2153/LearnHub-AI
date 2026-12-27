using System.Diagnostics;

namespace LearnHubAI.Api.Middleware;

public sealed class CorrelationMiddleware(RequestDelegate next, ILogger<CorrelationMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = Guid.TryParse(context.Request.Headers["X-Correlation-ID"], out var supplied)
            ? supplied.ToString("D") : Guid.NewGuid().ToString("D");
        context.Items["CorrelationId"] = correlationId;
        context.Response.Headers["X-Correlation-ID"] = correlationId;
        using (logger.BeginScope(new Dictionary<string, object?>
        {
            ["CorrelationId"] = correlationId,
            ["UserId"] = context.User.FindFirst("sub")?.Value
        }))
        {
            var timer = Stopwatch.StartNew();
            try { await next(context); }
            finally { logger.LogInformation("HTTP {Method} {Path} finished with {Status} in {DurationMs} ms for {UserId}",
                context.Request.Method, context.Request.Path.Value, context.Response.StatusCode, timer.ElapsedMilliseconds,
                context.User.FindFirst("sub")?.Value ?? "anonymous"); }
        }
    }
}

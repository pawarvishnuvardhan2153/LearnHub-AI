using Microsoft.AspNetCore.Mvc;

namespace LearnHubAI.Api.Middleware;

public sealed class ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try { await next(context); }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
        catch (Exception)
        {
            logger.LogError("Request failed with an unexpected server error. CorrelationId={CorrelationId}", context.Items["CorrelationId"]);
            if (context.Response.HasStarted) throw;
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsJsonAsync(new ProblemDetails { Status = 500, Title = "Request failed", Detail = "Unable to complete the request." });
        }
    }
}

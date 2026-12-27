using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Net.Http.Json;
using LearnHubAI.Application.Abstractions.AI;
using LearnHubAI.Domain.Entities;
using LearnHubAI.Domain.Enums;
using LearnHubAI.Application.Features.Tools;
using Microsoft.Extensions.Options;

namespace LearnHubAI.Infrastructure.AI.Groq;

public sealed class ChatProviderException(string message, HttpStatusCode? status = null) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;
}

public sealed class GroqChatProvider(HttpClient http, IOptions<GroqOptions> options) : IChatProvider, IToolChatProvider
{
    public async Task<ToolSelection> SelectAsync(IReadOnlyList<object> messages, IReadOnlyList<ToolDefinition> definitions, CancellationToken token)
    {
        HttpRequestMessage CreateRequest()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.ApiKey);
            request.Content = JsonContent.Create(new
            {
                model = options.Value.Model, stream = false, max_tokens = 1024, messages,
                tools = definitions.Select(x => new { type = "function", function = new { name = x.Name, description = x.Description, parameters = x.Parameters } }),
                tool_choice = "auto"
            });
            return request;
        }
        using var response = await GroqRetry.SendAsync(http, CreateRequest, HttpCompletionOption.ResponseContentRead, options.Value, token);
        if (!response.IsSuccessStatusCode) throw new ChatProviderException("The AI service could not select a tool.", response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        var message = json.RootElement.GetProperty("choices")[0].GetProperty("message");
        var calls = new List<ProposedToolCall>();
        if (message.TryGetProperty("tool_calls", out var toolCalls) && toolCalls.ValueKind == JsonValueKind.Array)
            foreach (var call in toolCalls.EnumerateArray()) calls.Add(new(call.GetProperty("id").GetString() ?? "", call.GetProperty("function").GetProperty("name").GetString() ?? "", call.GetProperty("function").GetProperty("arguments").GetString() ?? "{}"));
        return new(message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String ? content.GetString() : null, calls, message.Clone());
    }

    public async IAsyncEnumerable<string> StreamFinalAsync(IReadOnlyList<object> messages, [EnumeratorCancellation] CancellationToken token)
    {
        HttpRequestMessage CreateRequest()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.ApiKey);
            request.Content = JsonContent.Create(new { model = options.Value.Model, stream = true, max_tokens = 1024, messages, tool_choice = "none" });
            return request;
        }
        using var response = await GroqRetry.SendAsync(http, CreateRequest, HttpCompletionOption.ResponseHeadersRead, options.Value, token);
        if (!response.IsSuccessStatusCode) throw new ChatProviderException("The AI service could not complete the response.", response.StatusCode);
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var reader = new StreamReader(stream);
        while (true)
        {
            var line = await reader.ReadLineAsync(token);
            if (line is null) yield break;
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var data = line[5..].Trim();
            if (data == "[DONE]") yield break;
            using var json = JsonDocument.Parse(data);
            var delta = json.RootElement.GetProperty("choices")[0].GetProperty("delta");
            if (delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String && content.GetString() is { Length: > 0 } value) yield return value;
        }
    }
    public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatMessage> messages, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        cancellationToken = linked.Token;
        var opt = options.Value;
        HttpRequestMessage CreateRequest()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opt.ApiKey);
            request.Content = JsonContent.Create(new
            {
                model = opt.Model, stream = true, max_tokens = 1024,
                messages = messages.Select(m => new { role = m.Role.ToString().ToLowerInvariant(), content = m.Content })
            });
            return request;
        }
        using var response = await GroqRetry.SendAsync(http, CreateRequest, HttpCompletionOption.ResponseHeadersRead, opt, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new ChatProviderException(response.StatusCode switch
            {
                HttpStatusCode.TooManyRequests => "The AI service is rate limited.",
                HttpStatusCode.ServiceUnavailable or HttpStatusCode.BadGateway or HttpStatusCode.GatewayTimeout => "The AI service is temporarily unavailable.",
                _ => "The AI service could not complete the request."
            }, response.StatusCode);

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null) yield break;
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var data = line[5..].Trim();
            if (data == "[DONE]") yield break;
            string? content;
            try
            {
                using var json = JsonDocument.Parse(data);
                content = json.RootElement.GetProperty("choices")[0].GetProperty("delta").TryGetProperty("content", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            }
            catch (JsonException) { throw new ChatProviderException("The AI service returned an invalid response."); }
            if (!string.IsNullOrEmpty(content)) yield return content;
        }
    }
}

using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace GradedEnglish.Distill;

/// <summary>One message of a conversation. Role is "system", "user", or "assistant".</summary>
public sealed record ChatMessage(string Role, string Content);

/// <summary>
/// Talks to a llama.cpp llama-server: the conversation as a prompt (/apply-template), a continuation of a prompt (/completion),
/// and a whole reply (/v1/chat/completions).
/// </summary>
/// <remarks>
/// Sampling uses the values Gemma recommends (temperature 1.0, top_k 64, top_p 0.95), and thinking is turned off.
/// When the server cannot be reached (while it restarts), the request is sent again every 5 seconds.
/// </remarks>
public sealed class LlamaServer(Uri endpoint) : ICompletion
{
    private const int MaxAttempts = 60;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);
    private const int MaxTokens = 512;

    private readonly HttpClient _http = new() { BaseAddress = endpoint, Timeout = TimeSpan.FromMinutes(5) };

    /// <summary>The conversation as a prompt that ends where the next assistant message starts.</summary>
    public async Task<string> ApplyTemplateAsync(IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken)
    {
        var request = new JsonObject { ["messages"] = Messages(messages), ["chat_template_kwargs"] = NoThinking() };
        return (await PostAsync("apply-template", request, cancellationToken))["prompt"]!.GetValue<string>();
    }

    /// <summary>The next assistant message, made in one go.</summary>
    public async Task<string> ChatAsync(IReadOnlyList<ChatMessage> messages, int seed, CancellationToken cancellationToken)
    {
        var request = Sampling(seed);
        request["messages"] = Messages(messages);
        request["max_tokens"] = MaxTokens;
        request["chat_template_kwargs"] = NoThinking();
        var body = await PostAsync("v1/chat/completions", request, cancellationToken);
        return body["choices"]![0]!["message"]!["content"]!.GetValue<string>().Trim();
    }

    /// <summary>
    /// Streams the continuation of a prompt and passes the text so far to stop each time more arrives.
    /// When stop returns true, the stream is closed and generation stops.
    /// Returns the continuation, and whether the model ended it by itself (false when stop ended it).
    /// </summary>
    /// <remarks>The server reuses the processed prompt when the next prompt starts the same way (cache_prompt).</remarks>
    public async Task<(string Text, bool Completed)> CompleteAsync(
        string prompt, int seed, Func<string, bool> stop, CancellationToken cancellationToken)
    {
        var request = Sampling(seed);
        request["prompt"] = prompt;
        request["n_predict"] = MaxTokens;
        request["cache_prompt"] = true;
        request["stream"] = true;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var content = JsonContent.Create(request);
                using var post = new HttpRequestMessage(HttpMethod.Post, "completion") { Content = content };
                using var response = await _http.SendAsync(post, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();
                using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellationToken));
                var text = "";
                while (await reader.ReadLineAsync(cancellationToken) is { } line)
                {
                    if (!line.StartsWith("data: ", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var chunk = JsonNode.Parse(line["data: ".Length..])!;
                    text += chunk["content"]?.GetValue<string>() ?? "";
                    if (chunk["stop"]?.GetValue<bool>() == true)
                    {
                        return (text, true);
                    }

                    if (stop(text))
                    {
                        return (text, false);
                    }
                }

                return (text, true);
            }
            catch (Exception e) when (e is HttpRequestException or IOException && attempt < MaxAttempts)
            {
                await Task.Delay(RetryDelay, cancellationToken);
            }
        }
    }

    private static JsonObject Sampling(int seed) => new()
    {
        ["temperature"] = 1.0,
        ["top_k"] = 64,
        ["top_p"] = 0.95,
        ["seed"] = seed,
    };

    private static JsonObject NoThinking() => new() { ["enable_thinking"] = false };

    private static JsonArray Messages(IEnumerable<ChatMessage> messages) =>
        [.. messages.Select(m => new JsonObject { ["role"] = m.Role, ["content"] = m.Content })];

    private async Task<JsonObject> PostAsync(string path, JsonObject request, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var response = await _http.PostAsJsonAsync(path, request, cancellationToken);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken)
                    ?? throw new InvalidOperationException("llama-server returned an empty answer.");
            }
            catch (Exception e) when (e is HttpRequestException or IOException && attempt < MaxAttempts)
            {
                await Task.Delay(RetryDelay, cancellationToken);
            }
        }
    }
}

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Scryer;

public sealed class ScryException(string message) : Exception(message);

public interface IEntryComposer
{
    string Compose(string inquiry, bool deep, IReadOnlyList<CompositionEvidence> evidence);
}

public interface ITraceableLookup : ILookup
{
    string Lookup(string inquiry, bool deep, Action<string> trace);
}

public interface IEvidenceLookup : ITraceableLookup
{
    string Lookup(string inquiry, bool deep, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>> captureEvidence);
}

public sealed class ScryLookup : IEvidenceLookup
{
    private readonly IKnowledgeSearch search;
    private readonly IEntryComposer composer;

    public ScryLookup(IKnowledgeSearch search, IEntryComposer composer)
    {
        this.search = search;
        this.composer = composer;
    }

    public string Lookup(string inquiry, bool deep) => Lookup(inquiry, deep, _ => { });

    public string Lookup(string inquiry, bool deep, Action<string> trace)
        => Lookup(inquiry, deep, trace, _ => { });

    public string Lookup(string inquiry, bool deep, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>> captureEvidence)
    {
        search.Validate();
        return ScryWorkflow.Execute(search, composer, inquiry, deep, trace, captureEvidence);
    }
}

public sealed class OpenRouterComposer(string? apiKey, HttpClient client, TextWriter? diagnostics = null, string model = "openrouter/free") : IEntryComposer, ISpeculationComposer
{
    public string? ApiKey { get; set; } = apiKey;
    public string Compose(string inquiry, bool deep, IReadOnlyList<CompositionEvidence> evidence)
        => Send(inquiry, deep, evidence, null, null);

    public string Speculate(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null)
        => Send(query ?? "", false, evidence, history, startLabel);

    private string Send(string inquiry, bool deep, IReadOnlyList<CompositionEvidence> evidence, IReadOnlyList<SessionExchange>? history, string? startLabel)
    {
        var apiKey = ApiKey;
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ScryException("Connect OpenRouter with connect openrouter or set OPENROUTER_API_KEY to enable scry composition.");
        string instructions;
        try
        {
            var promptDir = Path.Combine(AppContext.BaseDirectory, "prompts");
            instructions = history is null
                ? File.ReadAllText(Path.Combine(promptDir, "contract.md")) + "\n\n" +
                    File.ReadAllText(Path.Combine(promptDir, ScryWorkflow.PromptName(deep) + ".md"))
                : File.ReadAllText(Path.Combine(promptDir, "speculate.md"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new ScryException("Scry prompt files are unavailable. Rebuild or restore the application resources.");
        }
        // Treat both inquiry and source text as data. This is not a semantic
        // grounding or prompt-injection guarantee.
        var input = JsonSerializer.Serialize(new
        {
            inquiry,
            profile = history is null ? (deep ? "deep" : "shallow") : "speculation",
            history,
            start_label = startLabel,
            evidence = evidence.Select((item, index) => new { id = index + 1, title = item.Title, heading = item.Heading, text = item.Text })
        });
        var body = new
        {
            model,
            provider = model == "openrouter/free"
                ? (object)new { require_parameters = true }
                : new { require_parameters = true, allow_fallbacks = false },
            messages = new object[]
            {
                new { role = "system", content = instructions },
                new { role = "user", content = input }
            },
            response_format = new
            {
                type = "json_schema",
                json_schema = new
                {
                    name = "entry",
                    strict = true,
                    schema = new
                    {
                        type = "object",
                        properties = new { entry = new { type = "string" }, evidence_ids = new { type = "array", items = new { type = "integer" } } },
                        required = new[] { "entry", "evidence_ids" },
                        additionalProperties = false
                    }
                }
            },
            // Reasoning tokens share this budget with the final structured output.
            max_tokens = deep ? 3072 : 2048
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        try
        {
            using var response = client.SendAsync(request).GetAwaiter().GetResult();
            var responseBody = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            if (diagnostics is not null)
            {
                diagnostics.WriteLine($"[composition diagnostics] HTTP {(int)response.StatusCode}; response body follows (may contain sensitive setting data):");
                diagnostics.WriteLine(responseBody.Length <= 32768 ? responseBody : responseBody[..32768] + "\n[truncated]");
            }
            if (!response.IsSuccessStatusCode)
                throw new ScryException($"Scry composition unavailable (HTTP {(int)response.StatusCode}).");
            using var envelope = JsonDocument.Parse(responseBody);
            var choice = envelope.RootElement.GetProperty("choices")[0];
            if (choice.TryGetProperty("finish_reason", out var finish) &&
                finish.ValueKind == JsonValueKind.String && finish.GetString() == "length")
                throw new ScryException("The model reached its token limit before completing the entry. Please try again.");
            var content = choice.GetProperty("message").GetProperty("content").GetString();
            using var result = JsonDocument.Parse(content ?? "");
            var ids = result.RootElement.GetProperty("evidence_ids").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            if (ids.Any(id => id < 1 || id > evidence.Count)) throw new JsonException();
            return result.RootElement.GetProperty("entry").GetString() ?? throw new JsonException();
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException or FormatException)
        {
            diagnostics?.WriteLine($"[composition diagnostics] Failure type: {e.GetType().Name}");
            throw new ScryException("Scry composition unavailable or returned an invalid response.");
        }
    }
}

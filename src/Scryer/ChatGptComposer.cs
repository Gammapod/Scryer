using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Scryer;

// Used by the explicitly selected saved-login composer.
public sealed class ChatGptComposer(string accessToken, string model, HttpClient client) : IEntryComposer, ISpeculationComposer
{
    public string Compose(string inquiry, bool deep, IReadOnlyList<CompositionEvidence> evidence) =>
        ComposeAsync(inquiry, deep, evidence, null, null).GetAwaiter().GetResult();

    public string Speculate(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null) =>
        ComposeAsync(query ?? "", false, evidence, history, startLabel).GetAwaiter().GetResult();

    private async Task<string> ComposeAsync(string inquiry, bool deep, IReadOnlyList<CompositionEvidence> evidence, IReadOnlyList<SessionExchange>? history, string? startLabel)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new ScryException("ChatGPT plan access is unavailable. Sign in before composing.");
        try
        {
            var promptDir = Path.Combine(AppContext.BaseDirectory, "prompts");
            var instructions = history is null
                ? await File.ReadAllTextAsync(Path.Combine(promptDir, "contract.md")) + "\n\n" +
                    await File.ReadAllTextAsync(Path.Combine(promptDir, ScryWorkflow.PromptName(deep) + ".md"))
                : await File.ReadAllTextAsync(Path.Combine(promptDir, "speculate.md"));
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/responses");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            request.Content = new StringContent(ChatGptCompositionRequest.Create(model, instructions, inquiry, deep, evidence, history, startLabel),
                Encoding.UTF8, "application/json");
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (!response.IsSuccessStatusCode)
            {
                string? code = null;
                string? parameter = null;
                try
                {
                    await response.Content.LoadIntoBufferAsync(65536, deadline.Token);
                    using var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync(deadline.Token));
                    code = ChatGptProviderErrors.Code(error.RootElement);
                    if (error.RootElement.ValueKind == JsonValueKind.Object &&
                        error.RootElement.TryGetProperty("error", out var detail))
                        parameter = ChatGptProviderErrors.Parameter(detail);
                }
                catch (Exception e) when (e is JsonException or HttpRequestException or IOException) { }
                var requestId = response.Headers.TryGetValues("openai-request-id", out var values) ? values.FirstOrDefault() :
                    response.Headers.TryGetValues("x-request-id", out values) ? values.FirstOrDefault() : null;
                throw new ScryException(ChatGptProviderErrors.Describe(code, (int)response.StatusCode, requestId, parameter));
            }
            using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var streamRequestId = response.Headers.TryGetValues("openai-request-id", out var streamValues) ? streamValues.FirstOrDefault() :
                response.Headers.TryGetValues("x-request-id", out streamValues) ? streamValues.FirstOrDefault() : null;
            var content = await ChatGptResponseStream.ReadAsync(reader, deadline.Token, streamRequestId);
            using var result = JsonDocument.Parse(content);
            var ids = result.RootElement.GetProperty("evidence_ids").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            if (ids.Any(id => id < 1 || id > evidence.Count)) throw new JsonException();
            return result.RootElement.GetProperty("entry").GetString() ?? throw new JsonException();
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or
            InvalidOperationException or KeyNotFoundException or FormatException or IOException or UnauthorizedAccessException)
        {
            throw new ScryException("ChatGPT composition unavailable or returned an invalid response.");
        }
    }
}

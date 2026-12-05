using System.Net.Http.Headers;
using System.Text.Json;

namespace Scryer;

public sealed record ChatGptModel(string Slug, string DisplayName);

// Unwired until saved-token refresh and explicit provider selection are ready.
public sealed class ChatGptModelCatalog(HttpClient client)
{
    public async Task<IReadOnlyList<ChatGptModel>> ListAsync(string accessToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new ScryException("ChatGPT model catalog requires a signed-in account.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.openai.com/v1/models");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (!response.IsSuccessStatusCode)
                throw new ScryException(await ChatGptProviderErrors.DescribeHttpAsync(response, deadline.Token));
            await response.Content.LoadIntoBufferAsync(1048576, deadline.Token);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(deadline.Token));
            var result = new List<ChatGptModel>();
            foreach (var item in document.RootElement.GetProperty("models").EnumerateArray())
            {
                if (item.GetProperty("visibility").GetString() != "list") continue;
                var slug = item.GetProperty("slug").GetString();
                var name = item.GetProperty("display_name").GetString();
                if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(name) ||
                    slug.Length > 256 || name.Length > 256 || result.Count >= 1000) throw new JsonException();
                result.Add(new(slug, name));
            }
            return result;
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or
            HttpRequestException or IOException or OperationCanceledException)
        {
            throw new ScryException("ChatGPT model catalog is unavailable or invalid.");
        }
    }
}

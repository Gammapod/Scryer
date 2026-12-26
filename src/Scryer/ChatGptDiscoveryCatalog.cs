using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Scryer;

// The caller must supply a redirect-disabled client. This adapter neither refreshes
// credentials nor authorizes, selects, or activates a model.
internal static class ChatGptDiscoveryCatalog
{
    internal static async Task<ModelDiscoveryResult> ListAsync(
        HttpClient client, string accessToken, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested) return new(ProviderOperationStatus.Canceled, []);
        if (string.IsNullOrWhiteSpace(accessToken)) return new(ProviderOperationStatus.Unsupported, []);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.openai.com/v1/models");
        try
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return new(ProviderOperationStatus.ProviderRejected, []);
            if (!response.IsSuccessStatusCode) return new(ProviderOperationStatus.NetworkFailure, []);
            await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int count;
            while ((count = await stream.ReadAsync(chunk, deadline.Token).ConfigureAwait(false)) != 0)
            {
                if (buffer.Length + count > 1024 * 1024) return new(ProviderOperationStatus.InvalidResponse, []);
                buffer.Write(chunk, 0, count);
            }
            using var json = JsonDocument.Parse(buffer.ToArray());
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("models", out var entries) ||
                entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() > 1000)
                return new(ProviderOperationStatus.InvalidResponse, []);
            var models = new List<DiscoveredModel>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in entries.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object ||
                    !entry.TryGetProperty("visibility", out var visibility) || visibility.ValueKind != JsonValueKind.String)
                    return new(ProviderOperationStatus.InvalidResponse, []);
                if (visibility.GetString() != "list") continue;
                if (!entry.TryGetProperty("slug", out var slug) || slug.ValueKind != JsonValueKind.String ||
                    !entry.TryGetProperty("display_name", out var displayName) || displayName.ValueKind != JsonValueKind.String)
                    return new(ProviderOperationStatus.InvalidResponse, []);
                var id = slug.GetString();
                var name = displayName.GetString();
                if (string.IsNullOrWhiteSpace(id) || id.Length > 256 ||
                    id.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format) ||
                    string.IsNullOrWhiteSpace(name) || name.Length > 256 ||
                    name.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) ||
                    !ids.Add(id))
                    return new(ProviderOperationStatus.InvalidResponse, []);
                models.Add(new(id, name));
            }
            cancellationToken.ThrowIfCancellationRequested();
            deadline.Token.ThrowIfCancellationRequested();
            return new(ProviderOperationStatus.Succeeded, models.AsReadOnly()) { ResultsMayBeIncomplete = true };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return new(ProviderOperationStatus.Canceled, []); }
        catch (OperationCanceledException) { return new(ProviderOperationStatus.NetworkFailure, []); }
        catch (HttpRequestException) { return new(ProviderOperationStatus.NetworkFailure, []); }
        catch (IOException) { return new(ProviderOperationStatus.NetworkFailure, []); }
        catch (JsonException) { return new(ProviderOperationStatus.InvalidResponse, []); }
        catch (FormatException) { return new(ProviderOperationStatus.Unsupported, []); }
    }
}

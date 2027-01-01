using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Globalization;

namespace Scryer;

// One bounded first page, not a complete catalog. No response text is surfaced.
internal static class OpenRouterModelDiscovery
{
    internal static async Task<ModelDiscoveryResult> ListAsync(HttpClient client, IOpenRouterKeyStore store, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested) return new(ProviderOperationStatus.Canceled, []);
        if (!store.HasKey) return new(ProviderOperationStatus.Unsupported, []);
        var key = store.Load();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://openrouter.ai/api/v1/models?limit=100&offset=0");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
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
            if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array || data.GetArrayLength() > 100)
                return new(ProviderOperationStatus.InvalidResponse, []);
            var models = new List<DiscoveredModel>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in data.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("id", out var idValue) ||
                    idValue.ValueKind != JsonValueKind.String || !item.TryGetProperty("name", out var nameValue) ||
                    nameValue.ValueKind != JsonValueKind.String) return new(ProviderOperationStatus.InvalidResponse, []);
                var id = idValue.GetString();
                var name = nameValue.GetString();
                if (string.IsNullOrWhiteSpace(id) || id.Length > 256 || id.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) ||
                    string.IsNullOrWhiteSpace(name) || name.Length > 256 || name.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator) ||
                    !ids.Add(id)) return new(ProviderOperationStatus.InvalidResponse, []);
                models.Add(new(id, name) { Pricing = ReadPricing(item) });
            }
            cancellationToken.ThrowIfCancellationRequested();
            return new(ProviderOperationStatus.Succeeded, models.AsReadOnly()) { ResultsMayBeIncomplete = true, RetrievedAt = DateTimeOffset.UtcNow };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return new(ProviderOperationStatus.Canceled, []); }
        catch (OperationCanceledException) { return new(ProviderOperationStatus.NetworkFailure, []); }
        catch (HttpRequestException) { return new(ProviderOperationStatus.NetworkFailure, []); }
        catch (IOException) { return new(ProviderOperationStatus.NetworkFailure, []); }
        catch (JsonException) { return new(ProviderOperationStatus.InvalidResponse, []); }
    }

    private static ModelPricing ReadPricing(JsonElement item)
    {
        if (item.EnumerateObject().Count(p => p.NameEquals("pricing")) != 1 ||
            !item.TryGetProperty("pricing", out var pricing) || pricing.ValueKind != JsonValueKind.Object)
            return new(null, null, ModelPriceClassification.Unknown, true);

        decimal? input = null, output = null;
        var names = new HashSet<string>(StringComparer.Ordinal);
        var nonzero = false;
        foreach (var property in pricing.EnumerateObject())
        {
            // Duplicate keys are ambiguous; never use either occurrence.
            if (!names.Add(property.Name))
                return new(null, null, ModelPriceClassification.Unknown, true);
            var text = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Number => property.Value.GetRawText(),
                _ => null
            };
            if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var rate) || rate < 0 ||
                (rate == 0 && text!.Split('e', 'E')[0].Any(c => c is >= '1' and <= '9')))
            {
                continue;
            }
            if (rate > 0) nonzero = true;
            if (property.Name is "prompt" or "completion")
            {
                try
                {
                    var perMillion = checked(rate * 1_000_000m);
                    if (property.Name == "prompt") input = perMillion;
                    else output = perMillion;
                }
                catch (OverflowException) { }
            }
        }
        // The catalog does not establish absence of endpoint/account overrides or
        // all other charges. Even two zero rates cannot prove an inference is free.
        return new(input, output, nonzero ? ModelPriceClassification.Variable : ModelPriceClassification.Unknown, true);
    }
}

using System.Globalization;
using Scryer;

namespace Scryer.Desktop.View;

public sealed record OpenRouterPriceFilter(decimal? MaximumInput, decimal? MaximumOutput, bool ZeroRates);

public static class OpenRouterPricePresentation
{
    public static bool ShowFreeUsageNotice(string? modelId, IEnumerable<DiscoveredModel> discovered)
    {
        if (string.IsNullOrWhiteSpace(modelId)) return false;
        var id = modelId.Trim();
        if (id.EndsWith(":free", StringComparison.OrdinalIgnoreCase)) return true;
        var model = discovered.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.Ordinal));
        return model?.Pricing?.InputUsdPerMillionTokens == 0 &&
            model.Pricing.OutputUsdPerMillionTokens == 0;
    }

    public const string FreeUsageNotice =
        "Free or zero-token-rate models are not unlimited. OpenRouter currently lists 50 free-model requests per day " +
        "for accounts with less than $10 in lifetime credit purchases, or 1,000 per day after at least $10. " +
        "Limits and availability may change. A Scryer turn can make multiple requests. " +
        "Zero token rates do not guarantee the absence of other charges.";

    public static bool TryPrice(string? text, out decimal? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        text = text.Trim();
        if (text.StartsWith('$')) text = text[1..].Trim();
        if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out var parsed) || parsed < 0)
            return false;
        value = parsed;
        return true;
    }

    public static string FormatPrice(decimal value) =>
        "$" + value.ToString("0.00##########################", CultureInfo.CurrentCulture);

    public static bool TryFilter(string? maxInput, string? maxOutput,
        bool zeroRates, out OpenRouterPriceFilter filter)
    {
        filter = new(null, null, zeroRates);
        if (!TryPrice(maxInput, out var input) || !TryPrice(maxOutput, out var output)) return false;
        filter = new(input, output, zeroRates);
        return true;
    }

    public static bool Matches(DiscoveredModel model, OpenRouterPriceFilter filter)
    {
        var input = model.Pricing?.InputUsdPerMillionTokens;
        var output = model.Pricing?.OutputUsdPerMillionTokens;
        if (filter.ZeroRates && (input != 0 || output != 0)) return false;
        if (filter.MaximumInput is { } maxInput && (input is null || input > maxInput)) return false;
        if (filter.MaximumOutput is { } maxOutput && (output is null || output > maxOutput)) return false;
        return true;
    }

    public static string Rate(decimal? value) => value is null ? "Unknown" : FormatPrice(value.Value);

    public static string Estimate(DiscoveredModel model)
    {
        var input = model.Pricing?.InputUsdPerMillionTokens;
        var output = model.Pricing?.OutputUsdPerMillionTokens;
        if (input is null || output is null) return "Unavailable";
        try { return FormatPrice((input.Value * 10_000m + output.Value * 1_000m) / 1_000_000m); }
        catch (OverflowException) { return "Unavailable"; }
    }

    public static string Describe(DiscoveredModel model)
    {
        return $"{model.Id} — input {Rate(model.Pricing?.InputUsdPerMillionTokens)}, " +
            $"output {Rate(model.Pricing?.OutputUsdPerMillionTokens)} / 1M tokens; illustrative {Estimate(model)}/turn";
    }
}

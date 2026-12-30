using System.Text.Json;
using Scryer.Editorial;

// Fixed local protocol proposals; no model, HTTP client, credentials, or generated facts.
internal sealed class OfflineFixtureProvider(bool fail = false) : IEditorialJsonProvider, IEditorialSelectionIdentity
{
    public string SelectionIdentity => "synthetic:offline-fixture";
    public Task<string> GenerateAsync(EditorialWireRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (fail) throw new EditorialException(EditorialFailure.Provider);
        using var input = JsonDocument.Parse(request.InputJson);
        var root = input.RootElement;
        var task = root.GetProperty("task").GetString();
        if (task == "augury")
        {
            var first = root.GetProperty("evidence").EnumerateArray().First().GetProperty("handle").GetString()
                ?? throw new InvalidOperationException("Fixture evidence handle missing.");
            return Task.FromResult(JsonSerializer.Serialize(new { handles = new[] { first }, question_type = "determinate" }));
        }
        const string text = "SYNTHETIC OFFLINE FIXTURE: no answer was generated. Any citation demonstrates selection only; it does not support a claim.";
        if (task == "null_reading")
            return Task.FromResult(JsonSerializer.Serialize(new { text, citations = Array.Empty<string>() }));
        if (task == "scry")
        {
            var first = root.GetProperty("evidence").EnumerateArray().First().GetProperty("handle").GetString()
                ?? throw new InvalidOperationException("Fixture evidence handle missing.");
            return Task.FromResult(JsonSerializer.Serialize(new { text, citations = new[] { first }, evidence_state = "weak" }));
        }
        throw new InvalidOperationException("Unexpected fixture task.");
    }
}

using System.Globalization;
using System.Text;

namespace RecordRetrieval;

public sealed record Fixture(string Id, string Type, string Handle, string? Key, string Payload);
public sealed record Descriptor(string Id, string Type, bool RequiresKey);
public sealed record FindResult(string Status, Descriptor? Record = null);
public sealed record OpenResult(string Status, byte[]? Payload = null);

public sealed class RecordSession
{
    private readonly Fixture[] fixtures;
    private readonly HashSet<string> found = new(StringComparer.Ordinal);
    private readonly HashSet<string> opened = new(StringComparer.Ordinal);

    public RecordSession(IEnumerable<Fixture> fixtures) => this.fixtures = fixtures.ToArray();
    public bool IsOpen(string id) => opened.Contains(id);

    public FindResult Find(string handle)
    {
        if (string.IsNullOrWhiteSpace(handle) || handle.Length > 128 || !SafeSingleLine(handle))
            return new("invalid");
        var matches = fixtures.Where(f => string.Equals(f.Handle, handle, StringComparison.Ordinal)).ToArray();
        if (matches.Length == 0) return new("not_found");
        // Duplicate identities are ambiguous even when their handles differ.
        if (matches.Length != 1 || fixtures.Count(f => f.Id == matches[0].Id) != 1)
            return new("ambiguous");
        var record = matches[0];
        if (!SafeLabel(record.Id) || !SafeLabel(record.Type)) return new("invalid_record");
        found.Add(record.Id);
        return new("found", new(record.Id, record.Type, record.Key is not null));
    }

    public OpenResult Open(string id, string? key = null)
    {
        if (!found.Contains(id)) return new("not_found");
        var matches = fixtures.Where(f => f.Id == id).ToArray();
        if (matches.Length != 1) return new("ambiguous");
        var record = matches[0];
        if (record.Key is not null && !string.Equals(record.Key, key, StringComparison.Ordinal))
            return new("denied");
        if (record.Key is null && key is not null) return new("denied");
        if (!SafePayload(record.Payload)) return new("unsafe_payload");
        var bytes = new UTF8Encoding(false, true).GetBytes(record.Payload);
        opened.Add(id);
        return new("opened", bytes);
    }

    private static bool SafeLabel(string value) =>
        value.Length is > 0 and <= 128 && SafeSingleLine(value) && !value.Contains(' ');

    private static bool SafeSingleLine(string value) => SafeText(value, false);
    private static bool SafePayload(string value) => value.Length <= 24000 && SafeText(value, true);

    private static bool SafeText(string value, bool allowLf)
    {
        foreach (var rune in value.EnumerateRunes())
        {
            // EnumerateRunes substitutes malformed UTF-16; reject the original below as well.
            if (rune.Value == '\n' && allowLf) continue;
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate)
                return false;
        }
        try { _ = new UTF8Encoding(false, true).GetByteCount(value); return true; }
        catch (EncoderFallbackException) { return false; }
    }
}

public static class SyntheticRecords
{
    public static Fixture[] Create() =>
    [
        new("notice-1", "notice", "blue lantern", null, "A blue lantern is lit.\nEnd of notice.\n"),
        new("message-1", "message", "harbor signal", "tide", "To the watch:\nThe tide has turned.\n"),
        new("duplicate-1", "notice", "shared handle", null, "First.\n"),
        new("duplicate-2", "message", "shared handle", null, "Second.\n")
    ];
}

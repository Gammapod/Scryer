using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Scryer;

/// <summary>
/// Extracts terminal-safe, provisional text from the first root "entry" string.
/// Append returns only newly available text. Complete validates the entire document;
/// callers must discard the provisional result if it returns false. Not thread-safe.
/// </summary>
internal sealed class ProvisionalEntryDecoder
{
    private const int MaxInputChars = 1_048_576;
    private const int MaxOutputChars = 262_144;
    private readonly StringBuilder input = new();
    private int entryStart = -1;
    private int cursor;
    private int outputLength;
    private bool entryEnded;
    private bool failed;
    private bool completed;

    public bool Failed => failed;

    public string Append(string? fragment)
    {
        if (failed || completed || string.IsNullOrEmpty(fragment))
            return "";
        if (fragment.Length > MaxInputChars - input.Length)
        {
            failed = true;
            return "";
        }

        input.Append(fragment);
        // Still retain the tail for Complete(), but no entry text remains to decode.
        if (entryEnded) return "";
        try
        {
            string source = input.ToString();
            if (entryStart < 0 && !FindEntry(source))
                return "";
            if (failed || entryEnded)
                return "";

            var result = new StringBuilder();
            while (cursor < source.Length)
            {
                int start = cursor;
                char c = source[cursor++];
                if (c == '"')
                {
                    entryEnded = true;
                    break;
                }
                if (c == '\\')
                {
                    if (cursor == source.Length) { cursor = start; break; }
                    char escape = source[cursor++];
                    switch (escape)
                    {
                        case '"': c = '"'; break;
                        case '\\': c = '\\'; break;
                        case '/': c = '/'; break;
                        case 'b': c = '\b'; break;
                        case 'f': c = '\f'; break;
                        case 'n': c = '\n'; break;
                        case 'r': c = '\r'; break;
                        case 't': c = '\t'; break;
                        case 'u':
                            if (source.Length - cursor < 4) { cursor = start; return Finish(result); }
                            if (!ushort.TryParse(source.AsSpan(cursor, 4), NumberStyles.AllowHexSpecifier,
                                CultureInfo.InvariantCulture, out ushort code))
                            { failed = true; return ""; }
                            c = (char)code;
                            cursor += 4;
                            break;
                        default: failed = true; return "";
                    }
                }
                else if (c < ' ')
                {
                    failed = true;
                    return "";
                }

                if (char.IsHighSurrogate(c))
                {
                    // Wait for the next code unit, including a possibly fragmented escape.
                    if (!TryReadLowSurrogate(source, cursor, out char low, out int consumed, out bool incomplete))
                    {
                        if (incomplete) { cursor = start; break; }
                        failed = true;
                        return "";
                    }
                    cursor += consumed;
                    var category = CharUnicodeInfo.GetUnicodeCategory(char.ConvertToUtf32(c, low));
                    if (category is UnicodeCategory.Format or UnicodeCategory.Control or UnicodeCategory.OtherNotAssigned)
                    {
                        Escape(result, c);
                        Escape(result, low);
                    }
                    else
                        result.Append(c).Append(low);
                }
                else if (char.IsLowSurrogate(c))
                {
                    failed = true;
                    return "";
                }
                else if (char.IsControl(c) || char.GetUnicodeCategory(c) is UnicodeCategory.Format
                    or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                    Escape(result, c);
                else
                    result.Append(c);
            }
            return Finish(result);
        }
        catch (JsonException)
        {
            failed = true;
            return "";
        }
    }

    /// <summary>Checks completeness, JSON validity, root shape, and duplicate entry keys.</summary>
    public bool Complete()
    {
        if (completed || failed) return false;
        completed = true;
        try
        {
            using var document = JsonDocument.Parse(input.ToString(), new JsonDocumentOptions { MaxDepth = 64 });
            if (document.RootElement.ValueKind != JsonValueKind.Object || !entryEnded)
                return !(failed = true);
            int count = 0;
            foreach (var property in document.RootElement.EnumerateObject())
                if (property.NameEquals("entry"))
                {
                    count++;
                    if (property.Value.ValueKind != JsonValueKind.String)
                        return !(failed = true);
                }
            if (count != 1) failed = true;
            return !failed;
        }
        catch (JsonException)
        {
            failed = true;
            return false;
        }
    }

    private bool FindEntry(string source)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(source);
        var reader = new Utf8JsonReader(bytes, isFinalBlock: false, new JsonReaderState(
            new JsonReaderOptions { MaxDepth = 64 }));
        bool rootSeen = false;
        while (reader.Read())
        {
            if (!rootSeen)
            {
                rootSeen = true;
                if (reader.TokenType != JsonTokenType.StartObject) { failed = true; return false; }
            }
            if (reader.TokenType == JsonTokenType.PropertyName && reader.CurrentDepth == 1
                && reader.ValueTextEquals("entry"))
            {
                int pos = Encoding.UTF8.GetCharCount(bytes.AsSpan(0, (int)reader.BytesConsumed));
                while (pos < source.Length && IsWhitespace(source[pos])) pos++;
                if (pos == source.Length) return false;
                if (source[pos] != '"') { failed = true; return false; }
                entryStart = cursor = pos + 1;
                return true;
            }
        }
        return false;
    }

    private static bool IsWhitespace(char c) => c is ' ' or '\t' or '\r' or '\n';

    private static bool TryReadLowSurrogate(string source, int pos, out char low, out int consumed, out bool incomplete)
    {
        low = default;
        consumed = 0;
        incomplete = pos == source.Length;
        if (incomplete) return false;
        if (source[pos] == '\\')
        {
            if (pos + 1 == source.Length) { incomplete = true; return false; }
            if (source[pos + 1] != 'u') return false;
            if (source.Length - pos < 6) { incomplete = true; return false; }
            if (!ushort.TryParse(source.AsSpan(pos + 2, 4), NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture, out ushort value)) return false;
            low = (char)value;
            consumed = 6;
        }
        else
        {
            low = source[pos];
            consumed = 1;
        }
        return char.IsLowSurrogate(low);
    }

    private string Finish(StringBuilder result)
    {
        if (result.Length > MaxOutputChars - outputLength) { failed = true; return ""; }
        outputLength += result.Length;
        return result.ToString();
    }

    private static void Escape(StringBuilder result, char c) =>
        result.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
}

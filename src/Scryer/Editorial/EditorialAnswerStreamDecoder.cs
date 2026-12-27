using System.Globalization;
using System.Text;

namespace Scryer.Editorial;

// Strictly projects only a first, literal root "text" string. Other property
// orders and escaped property names stay buffered. Later validation still owns
// the complete proposal; already displayed text cannot be retracted.
internal sealed class EditorialAnswerStreamDecoder(int maximum)
{
    private string previous = "";
    private string emitted = "";
    private bool stopped;

    public string Append(string json)
    {
        if (stopped) return "";
        if (json is null || json.Length > EditorialJsonProtocol.MaxResponseJsonCharacters ||
            !json.StartsWith(previous, StringComparison.Ordinal))
        {
            stopped = true;
            return "";
        }
        previous = json;
        var pos = 0;
        Skip(json, ref pos);
        if (pos > 256) { stopped = true; return ""; }
        if (!Take(json, ref pos, "{")) return "";
        Skip(json, ref pos);
        if (pos > 256) { stopped = true; return ""; }
        if (!Take(json, ref pos, "\"text\"")) return "";
        Skip(json, ref pos);
        if (pos > 256) { stopped = true; return ""; }
        if (!Take(json, ref pos, ":")) return "";
        Skip(json, ref pos);
        if (pos > 256) { stopped = true; return ""; }
        if (!Take(json, ref pos, "\"")) return "";
        if (pos > 256) { stopped = true; return ""; }

        var text = new StringBuilder();
        var ended = false;
        while (pos < json.Length)
        {
            if (json[pos] == '"') { ended = true; break; }
            var before = pos;
            var status = ReadCharacter(json, ref pos, out var c);
            if (status == 0) break;
            if (status < 0) { stopped = true; return ""; }
            if (char.IsHighSurrogate(c))
            {
                var next = ReadCharacter(json, ref pos, out var low);
                if (next == 0) { pos = before; break; }
                if (next < 0 || !char.IsLowSurrogate(low)) { stopped = true; return ""; }
                text.Append(c).Append(low);
            }
            else if (char.IsLowSurrogate(c)) { stopped = true; return ""; }
            else text.Append(c);
            if (text.Length > maximum) { stopped = true; return ""; }
        }
        var value = text.ToString();
        if (!value.StartsWith(emitted, StringComparison.Ordinal)) { stopped = true; return ""; }
        if (ended) stopped = true;
        if (value == emitted || !EditorialText.Safe(value, maximum)) return "";
        var delta = value[emitted.Length..];
        emitted = value;
        return delta;
    }

    // Returns 1 for a complete decoded code unit, 0 for an incomplete escape,
    // and -1 for invalid syntax. A JSON string terminator is not a character.
    private static int ReadCharacter(string input, ref int pos, out char value)
    {
        value = default;
        if (pos == input.Length) return 0;
        var c = input[pos++];
        if (c == '"' || c < ' ') return -1;
        if (c != '\\') { value = c; return 1; }
        if (pos == input.Length) return 0;
        c = input[pos++];
        switch (c)
        {
            case '"': case '\\': case '/': value = c; return 1;
            case 'b': value = '\b'; return 1;
            case 'f': value = '\f'; return 1;
            case 'n': value = '\n'; return 1;
            case 'r': value = '\r'; return 1;
            case 't': value = '\t'; return 1;
            case 'u':
                if (input.Length - pos < 4) return 0;
                if (!ushort.TryParse(input.AsSpan(pos, 4), NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture, out var code)) return -1;
                pos += 4;
                value = (char)code;
                return 1;
            default: return -1;
        }
    }

    private static void Skip(string value, ref int pos)
    {
        while (pos <= 256 && pos < value.Length && value[pos] is ' ' or '\t' or '\r' or '\n') pos++;
    }

    private bool Take(string value, ref int pos, string expected)
    {
        var available = Math.Min(expected.Length, value.Length - pos);
        if (!value.AsSpan(pos, available).SequenceEqual(expected.AsSpan(0, available)))
            stopped = true;
        if (stopped || available != expected.Length) return false;
        pos += expected.Length;
        return true;
    }
}

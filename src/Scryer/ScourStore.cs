using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

#if SCOUR_EXPERIMENT_CHECKS
namespace ScourStoreExperiment;
#else
namespace ScourStore;
#endif

public sealed record RecordInput(string Id, string Name, string Type, string Sender, string Payload, string? Key = null);
public sealed record RecordDescriptor(string Id, string Name, string Type, string Sender, bool Locked);
public sealed record SearchResult(IReadOnlyList<RecordDescriptor> Records, bool More);
public sealed record OpenedRecord(RecordDescriptor Descriptor, string Payload);

// The experimental JSON format is not a trusted database or an authorization boundary.
public sealed class RecordStore
{
    private sealed record Stored(string Id, string Name, string Type, string Sender, string? Plain,
        byte[]? Salt, byte[]? Nonce, byte[]? Ciphertext, byte[]? Tag);
#if !SCRYER_PRODUCTION
    private sealed record FileFormat(int Version, Stored[] Records);
#endif
    private readonly Stored[] records;
    private static readonly UTF8Encoding Utf8 = new(false, true);
#if !SCRYER_PRODUCTION
    private const int Iterations = 210_000;
#endif

    private RecordStore(Stored[] records) => this.records = records;
    public int Count => records.Length;

    public static RecordStore FromPlaintext(IEnumerable<RecordInput> inputs)
    {
        var entries = inputs.Select(input =>
        {
            if (input.Key is not null) throw new InvalidDataException("Plaintext catalog cannot contain keys");
            return new Stored(input.Id, input.Name, input.Type, input.Sender, input.Payload, null, null, null, null);
        }).ToArray();
        Validate(entries);
        return new(entries);
    }

#if !SCRYER_PRODUCTION
    public static void Write(string path, IEnumerable<RecordInput> inputs)
    {
        var records = inputs.Select(input =>
        {
            ArgumentException.ThrowIfNullOrEmpty(input.Id);
            ArgumentNullException.ThrowIfNull(input.Name);
            ArgumentNullException.ThrowIfNull(input.Type);
            ArgumentNullException.ThrowIfNull(input.Sender);
            var bytes = Utf8.GetBytes(input.Payload);
            if (input.Key is null)
                return new Stored(input.Id, input.Name, input.Type, input.Sender, input.Payload, null, null, null, null);
            var salt = RandomNumberGenerator.GetBytes(16);
            var nonce = RandomNumberGenerator.GetBytes(12);
            var cipher = new byte[bytes.Length];
            var tag = new byte[16];
            var key = Derive(input.Key, salt);
            try
            {
                using var aes = new AesGcm(key, 16);
                aes.Encrypt(nonce, bytes, cipher, tag, Metadata(input.Id, input.Name, input.Type, input.Sender));
            }
            finally { CryptographicOperations.ZeroMemory(key); }
            return new Stored(input.Id, input.Name, input.Type, input.Sender, null, salt, nonce, cipher, tag);
        }).ToArray();
        Validate(records);
        File.WriteAllText(path, JsonSerializer.Serialize(new FileFormat(1, records)), Utf8);
    }

    public static RecordStore Load(string path)
    {
        var file = JsonSerializer.Deserialize<FileFormat>(File.ReadAllText(path, Utf8))
            ?? throw new InvalidDataException("Missing store");
        if (file.Version != 1 || file.Records is null) throw new InvalidDataException("Unsupported store");
        Validate(file.Records);
        return new(file.Records);
    }
#endif

    private static void Validate(Stored[] records)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in records)
        {
            if (r is null || string.IsNullOrEmpty(r.Id) || r.Id.Any(char.IsWhiteSpace) ||
                !SafeMetadata(r.Id) || !SafeMetadata(r.Name) || !SafeMetadata(r.Type) || !SafeMetadata(r.Sender) ||
                !ids.Add(r.Id) || (r.Plain is not null
                    ? r.Salt is not null || r.Nonce is not null || r.Ciphertext is not null || r.Tag is not null
                    : r.Salt?.Length != 16 || r.Nonce?.Length != 12 || r.Ciphertext is null || r.Tag?.Length != 16))
                throw new InvalidDataException("Invalid or duplicate record");
        }
    }
    private static bool SafeMetadata(string? value)
    {
        if (value is null) return false;
        try { _ = Utf8.GetByteCount(value); }
        catch (EncoderFallbackException) { return false; }
        foreach (var rune in value.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category is System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format
                or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator
                or System.Globalization.UnicodeCategory.Surrogate) return false;
        }
        return true;
    }
#if !SCRYER_PRODUCTION
    private static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
    private static byte[] Metadata(string id, string name, string type, string sender) =>
        JsonSerializer.SerializeToUtf8Bytes(new[] { id, name, type, sender });
#endif

    public RecordSession CreateSession() => new(records.Select(r => new RecordSession.Entry(
        new(r.Id, r.Name, r.Type, r.Sender, r.Plain is null), r.Plain,
        key =>
        {
            if (r.Plain is not null) return key is null ? r.Plain : null;
#if SCRYER_PRODUCTION
            return null;
#else
            if (key is null) return null;
            var derived = Derive(key, r.Salt!);
            try
            {
                var bytes = new byte[r.Ciphertext!.Length];
                using var aes = new AesGcm(derived, 16);
                aes.Decrypt(r.Nonce!, r.Ciphertext, r.Tag!, bytes, Metadata(r.Id, r.Name, r.Type, r.Sender));
                return Utf8.GetString(bytes);
            }
            catch (CryptographicException) { return null; }
            catch (DecoderFallbackException) { return null; }
            finally { CryptographicOperations.ZeroMemory(derived); }
#endif
        })).ToArray());
}

public sealed class RecordSession
{
    internal sealed record Entry(RecordDescriptor Descriptor, string? Plain, Func<string?, string?> Open);
    private readonly Entry[] entries;
    private readonly HashSet<string> offered = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> opened = new(StringComparer.Ordinal);
    internal RecordSession(Entry[] entries) => this.entries = entries;
    public bool IsOpen(string id) => opened.ContainsKey(id);
    public IReadOnlyList<OpenedRecord> OpenedRecords() => entries
        .Where(e => opened.ContainsKey(e.Descriptor.Id))
        .Select(e => new OpenedRecord(e.Descriptor, opened[e.Descriptor.Id])).ToArray();
    public string? Open(string id, string? key = null, Func<string, bool>? accept = null)
    {
        if (!offered.Contains(id)) return null;
        var entry = entries.FirstOrDefault(e => e.Descriptor.Id == id);
        var payload = entry?.Open(key);
        if (payload is not null && accept is not null && !accept(payload)) return null;
        if (payload is not null) opened[id] = payload;
        return payload;
    }

    private sealed record Term(bool Negative, string Kind, string Value);
    private static readonly Regex Token = new(@"-?(?:(?:type|from):""[^""\\\r\n]*""|""[^""\\\r\n]*""|[^\s""\\]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Word = new(@"\w+", RegexOptions.CultureInvariant);
    private static string[] Words(string text) => Word.Matches(text.ToLowerInvariant()).Select(m => m.Value).ToArray();
    private static Term[] Parse(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var terms = new List<Term>();
        int pos = 0;
        bool afterAnd = false;
        while (pos < query.Length)
        {
            if (char.IsWhiteSpace(query[pos])) { pos++; continue; }
            var m = Token.Match(query, pos);
            if (!m.Success || m.Index != pos || (m.Index + m.Length < query.Length && !char.IsWhiteSpace(query[m.Index + m.Length])))
                throw new ArgumentException("Invalid syntax", nameof(query));
            pos += m.Length;
            string raw = m.Value;
            bool negative = raw.StartsWith('-');
            if (negative) raw = raw[1..];
            if (raw.Length == 0 || new[] { "AND", "OR", "NOT" }.Contains(raw.ToUpperInvariant()))
            {
                if (!negative && raw.Equals("AND", StringComparison.OrdinalIgnoreCase) && terms.Count > 0 && !afterAnd)
                { afterAnd = true; continue; }
                throw new ArgumentException("Invalid operator", nameof(query));
            }
            afterAnd = false;
            string kind, value;
            if (raw.StartsWith('"') && raw.EndsWith('"'))
            {
                kind = "phrase"; value = string.Join(" ", Words(raw[1..^1]));
                if (value.Length == 0) throw new ArgumentException("Empty phrase", nameof(query));
            }
            else if (raw.StartsWith("type:", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("from:", StringComparison.OrdinalIgnoreCase))
            {
                var parts = raw.Split(':', 2);
                kind = parts[0].ToLowerInvariant(); value = parts[1];
                if (value.StartsWith('"') && value.EndsWith('"'))
                {
                    value = value[1..^1];
                    if (string.IsNullOrWhiteSpace(value) || value.Any(c => c < 32 || c == 127)) throw new ArgumentException("Invalid field", nameof(query));
                }
                else if (!Regex.IsMatch(value, @"^[\w-]+$")) throw new ArgumentException("Invalid field", nameof(query));
                value = value.ToLowerInvariant();
            }
            else if (raw.Equals("*.log", StringComparison.OrdinalIgnoreCase)) { kind = "extension"; value = ".log"; }
            else if (Regex.IsMatch(raw, @"^\w+$")) { kind = "prefix"; value = raw.ToLowerInvariant(); }
            else throw new ArgumentException("Invalid term", nameof(query));
            terms.Add(new(negative, kind, value));
        }
        if (afterAnd || !terms.Any(t => !t.Negative)) throw new ArgumentException("Positive term required", nameof(query));
        return terms.Distinct().ToArray();
    }

    public SearchResult Search(string query, int limit = 10)
    {
        if (limit < 1 || limit > 100) throw new ArgumentOutOfRangeException(nameof(limit));
        var terms = Parse(query);
        var ranked = new List<(RecordDescriptor Record, int Exact, int Field)>();
        foreach (var entry in entries)
        {
            var d = entry.Descriptor;
            var fields = new List<string> { d.Name, d.Type, d.Sender };
            if (entry.Plain is not null) fields.Add(entry.Plain);
            else if (opened.TryGetValue(d.Id, out var payload)) fields.Add(payload);
            var tokens = fields.Select(Words).ToArray();
            int exact = 0, field = 0;
            bool matches = true;
            foreach (var term in terms)
            {
                int bestExact = 0, bestField = 0;
                bool hit = false;
                if (term.Kind is "prefix" or "phrase")
                {
                    var phrase = term.Value.Split(' ');
                    for (int i = 0; i < tokens.Length; i++)
                    {
                        int weight = i == 0 ? 3 : i < 3 ? 2 : 1;
                        for (int j = 0; j < tokens[i].Length; j++)
                        {
                            bool found = term.Kind == "prefix" ? tokens[i][j].StartsWith(term.Value, StringComparison.Ordinal)
                                : j + phrase.Length <= tokens[i].Length && tokens[i].Skip(j).Take(phrase.Length).SequenceEqual(phrase);
                            if (!found) continue;
                            hit = true;
                            int e = term.Kind == "phrase" || tokens[i][j] == term.Value ? 1 : 0;
                            if (e > bestExact || (e == bestExact && weight > bestField)) { bestExact = e; bestField = weight; }
                        }
                    }
                }
                else hit = term.Kind switch {
                    "type" => d.Type.Equals(term.Value, StringComparison.OrdinalIgnoreCase),
                    "from" => d.Sender.Equals(term.Value, StringComparison.OrdinalIgnoreCase),
                    _ => d.Name.EndsWith(term.Value, StringComparison.OrdinalIgnoreCase)
                };
                if (hit == term.Negative) { matches = false; break; }
                if (!term.Negative) { exact += bestExact; field += bestField; }
            }
            if (matches) ranked.Add((d, exact, field));
        }
        var page = ranked.OrderByDescending(x => x.Exact).ThenByDescending(x => x.Field)
            .ThenBy(x => x.Record.Id, StringComparer.Ordinal).Take(limit).Select(x => x.Record).ToArray();
        foreach (var record in page) offered.Add(record.Id);
        return new(page, ranked.Count > limit);
    }
}

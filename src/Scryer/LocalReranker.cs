using System.Globalization;
using System.Text;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Scryer.Tests")]

namespace Scryer;

// BERT uncased basic tokenization followed by greedy WordPiece. The vocabulary
// and ONNX model must be supplied locally and belong to the same model.
public sealed class MiniLmReranker : IDisposable
{
    private const int SequenceLimit = 512;
    private readonly Dictionary<string, int> vocabulary;
    private readonly InferenceSession session;
    private readonly int cls, sep, unknown;

    public MiniLmReranker(string modelPath, string vocabularyPath)
    {
        try
        {
            var info = new FileInfo(vocabularyPath);
            if (info.Length > 4_000_000) throw new ScryException("Local reranker vocabulary is too large.");
            var lines = File.ReadAllLines(vocabularyPath);
            vocabulary = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < lines.Length; i++)
                if (!vocabulary.TryAdd(lines[i], i)) throw new ScryException("Local reranker vocabulary contains duplicate tokens.");
            cls = vocabulary["[CLS]"]; sep = vocabulary["[SEP]"]; unknown = vocabulary["[UNK]"];
            using var options = new SessionOptions { IntraOpNumThreads = 1, InterOpNumThreads = 1 };
            session = new InferenceSession(modelPath, options);
            if (!session.InputMetadata.ContainsKey("input_ids") || !session.InputMetadata.ContainsKey("attention_mask") ||
                session.InputMetadata.Keys.Any(k => k != "input_ids" && k != "attention_mask" && k != "token_type_ids") ||
                session.OutputMetadata.Count != 1)
            {
                session.Dispose();
                throw new ScryException("Local reranker model has an unsupported input or output signature.");
            }
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or KeyNotFoundException or OnnxRuntimeException or ArgumentException)
        { throw new ScryException("Could not load the local reranker model or BERT vocabulary; check the files and model compatibility."); }
    }

    public float Score(string query, string document)
    {
        if (query.Length > EdgeWalk.MaxInquiry || document.Length > 8000)
            throw new ScryException("Local reranker input exceeds its character limit.");
        List<int> a, b;
        try { a = Tokenize(query, vocabulary, unknown); b = Tokenize(document, vocabulary, unknown); }
        catch (ArgumentException) { throw new ScryException("Local reranker input contains invalid Unicode."); }
        while (a.Count + b.Count > SequenceLimit - 3)
        {
            var longest = a.Count > b.Count ? a : b;
            longest.RemoveAt(longest.Count - 1);
        }
        var ids = new List<long> { cls };
        ids.AddRange(a.Select(x => (long)x)); ids.Add(sep);
        var firstLength = ids.Count;
        ids.AddRange(b.Select(x => (long)x)); ids.Add(sep);
        var mask = Enumerable.Repeat(1L, ids.Count).ToArray();
        var types = Enumerable.Range(0, ids.Count).Select(i => i < firstLength ? 0L : 1L).ToArray();
        var dimensions = new[] { 1, ids.Count };
        var inputs = new List<NamedOnnxValue> {
            NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(ids.ToArray(), dimensions)),
            NamedOnnxValue.CreateFromTensor("attention_mask", new DenseTensor<long>(mask, dimensions))
        };
        if (session.InputMetadata.ContainsKey("token_type_ids"))
            inputs.Add(NamedOnnxValue.CreateFromTensor("token_type_ids", new DenseTensor<long>(types, dimensions)));
        try
        {
            using var result = session.Run(inputs);
            var scores = result.Single().AsTensor<float>().ToArray();
            if (scores.Length != 1 || !float.IsFinite(scores[0]))
                throw new ScryException("Local reranker returned an invalid score.");
            return scores[0];
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is OnnxRuntimeException or InvalidOperationException or ArgumentException or InvalidCastException)
        { throw new ScryException("Local reranker inference failed; check model compatibility."); }
    }

    internal static List<int> Tokenize(string text, IReadOnlyDictionary<string, int> vocabulary, int unknown)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]))
            {
                if (++i >= text.Length || !char.IsLowSurrogate(text[i]))
                    throw new ArgumentException("Invalid UTF-16.");
            }
            else if (char.IsLowSurrogate(text[i])) throw new ArgumentException("Invalid UTF-16.");
        }
        var words = new List<string>();
        var current = new StringBuilder();
        void Flush() { if (current.Length > 0) { words.Add(current.ToString()); current.Clear(); } }
        void BasicTokenize(string part)
        {
            foreach (var rune in part.ToLowerInvariant().Normalize(NormalizationForm.FormD).EnumerateRunes())
            {
                var category = Rune.GetUnicodeCategory(rune);
                if (Rune.IsWhiteSpace(rune)) { Flush(); continue; }
                if (category == UnicodeCategory.NonSpacingMark || category == UnicodeCategory.Control ||
                    category == UnicodeCategory.Format || rune.Value is 0 or 0xfffd) continue;
                var value = rune.Value;
                var chinese = value is >= 0x4e00 and <= 0x9fff or >= 0x3400 and <= 0x4dbf or
                    >= 0x20000 and <= 0x2a6df or >= 0x2a700 and <= 0x2b73f or
                    >= 0x2b740 and <= 0x2b81f or >= 0x2b820 and <= 0x2ceaf or
                    >= 0xf900 and <= 0xfaff or >= 0x2f800 and <= 0x2fa1f;
                var punctuation = category is UnicodeCategory.ConnectorPunctuation or UnicodeCategory.DashPunctuation or
                    UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation or UnicodeCategory.InitialQuotePunctuation or
                    UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.OtherPunctuation ||
                    value is >= 33 and <= 47 or >= 58 and <= 64 or >= 91 and <= 96 or >= 123 and <= 126;
                if (chinese || punctuation) { Flush(); words.Add(rune.ToString()); }
                else current.Append(rune.ToString());
            }
            Flush();
        }
        // Hugging Face BERT tokenizers preserve these added tokens verbatim.
        string[] special = ["[UNK]", "[SEP]", "[PAD]", "[CLS]", "[MASK]"];
        var offset = 0;
        while (offset < text.Length)
        {
            var next = special.Select(token => (token, index: text.IndexOf(token, offset, StringComparison.Ordinal)))
                .Where(x => x.index >= 0 && vocabulary.ContainsKey(x.token)).OrderBy(x => x.index).FirstOrDefault();
            if (next.token is null) { BasicTokenize(text[offset..]); break; }
            BasicTokenize(text[offset..next.index]);
            words.Add(next.token);
            offset = next.index + next.token.Length;
        }
        var tokens = new List<int>();
        foreach (var word in words)
        {
            if (word.EnumerateRunes().Count() > 100) { tokens.Add(unknown); continue; }
            var pieces = new List<int>();
            var start = 0;
            while (start < word.Length)
            {
                var end = word.Length;
                while (end > start && !vocabulary.ContainsKey((start == 0 ? "" : "##") + word[start..end]))
                {
                    end--;
                    if (end > start && char.IsLowSurrogate(word[end])) end--;
                }
                if (end == start) { pieces.Clear(); pieces.Add(unknown); break; }
                pieces.Add(vocabulary[(start == 0 ? "" : "##") + word[start..end]]);
                start = end;
            }
            tokens.AddRange(pieces);
        }
        return tokens;
    }

    public void Dispose() => session.Dispose();
}

public sealed class RerankedKnowledgeSearch(IKnowledgeSearch inner, Func<string, string, float> score) : IKnowledgeSearch
{
    public void Validate() => inner.Validate();
    public IReadOnlyList<SearchHit> Search(string inquiry)
    {
        if (inquiry.Length > EdgeWalk.MaxInquiry) throw new ScryException("Inquiry exceeds the 2,000 character limit.");
        var hits = inner.Search(inquiry);
        // Only the existing bounded lexical candidate set is reordered, never expanded.
        return hits.Take(StartSelection.CandidateLimit).Select((hit, index) =>
        {
            var section = hit.Section;
            var text = section.Title + "\n" + section.Heading + "\n" + section.Text;
            if (text.Length > 8000)
            {
                var splitPair = char.IsHighSurrogate(text[7999]) && char.IsLowSurrogate(text[8000]);
                text = text[..8000];
                if (splitPair) text = text[..^1];
            }
            var value = score(inquiry, text);
            if (!float.IsFinite(value)) throw new ScryException("Local reranker returned an invalid score.");
            return (hit, index, value);
        }).OrderByDescending(x => x.value).ThenBy(x => x.index).Select(x => x.hit).ToArray();
    }
    public CompositionEvidence GetArticle(string path) => inner.GetArticle(path);
    public CompositionEvidence? GetArticleContext(SearchHit hit) => inner.GetArticleContext(hit);
    public IReadOnlyList<SearchHit> GetLinkedCandidates(IReadOnlyList<string> paths) => inner.GetLinkedCandidates(paths);
    public IReadOnlyList<CandidateLink> GetCandidateLinks(IReadOnlyList<SearchHit> candidates) => inner.GetCandidateLinks(candidates);
}

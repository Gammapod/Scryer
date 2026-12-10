using System.Text;
using System.Text.Json;
using LLama;
using LLama.Common;
using LLama.Sampling;

namespace Scryer;

// GGUF files are native input: use only a trusted model from a trusted source.
public sealed class QwenTwoCallSelector(string modelPath) : ITwoCallSelector, IDisposable
{
    private const int ContextTokens = 32768;
    private const int OutputTokens = 128;
    private LLamaWeights? weights;

    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request)
    {
        try
        {
            if (!File.Exists(modelPath)) throw new ScryException("Local Qwen selector model not found.");
            weights ??= LLamaWeights.LoadFromFile(new ModelParams(modelPath) { GpuLayerCount = 0 });
            // JSON serialization escapes '<', preventing data from introducing ChatML tokens.
            var prompt = "<|im_start|>system\n" + TwoCall.InstructionsFor(request) +
                " Return exactly JSON: {\"handles\":[\"c1\"]}. No markdown or explanation.<|im_end|>\n" +
                "<|im_start|>user\n" + TwoCall.Input(request) + " /no_think<|im_end|>\n" +
                "<|im_start|>assistant\n<think>\n\n</think>\n\n";
            var tokens = weights.Tokenize(prompt, true, true, Encoding.UTF8);
            if (tokens.Length + OutputTokens > ContextTokens)
                throw new ScryException("Local Qwen selector input exceeds its token budget.");
            return Generate(prompt).GetAwaiter().GetResult();
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            throw new ScryException("Local Qwen selector failed or returned invalid output; no provider fallback was attempted.");
        }
    }

    private async Task<IReadOnlyList<string>> Generate(string prompt)
    {
        var parameters = new ModelParams(modelPath) { ContextSize = ContextTokens, GpuLayerCount = 0 };
        var executor = new StatelessExecutor(weights!, parameters) { ApplyTemplate = false };
        var inference = new InferenceParams {
            MaxTokens = OutputTokens,
            AntiPrompts = ["<|im_end|>"],
            SamplingPipeline = new DefaultSamplingPipeline { Temperature = 0 }
        };
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var output = new StringBuilder();
        await foreach (var part in executor.InferAsync(prompt, inference, timeout.Token))
        {
            output.Append(part);
            if (output.Length > 4096) throw new JsonException();
        }
        timeout.Token.ThrowIfCancellationRequested();
        return TwoCall.Parse(output.ToString().Trim());
    }

    public void Dispose() => weights?.Dispose();
}

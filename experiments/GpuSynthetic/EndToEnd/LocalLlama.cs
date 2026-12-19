using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Scryer.GpuSynthetic.EndToEnd;

/// <summary>An isolated llama-completion process for synthetic experiments.</summary>
public static class LocalLlama
{
    public sealed record Result(
        string Status, TimeSpan Elapsed, int? ExitCode,
        string? Json, string? Offload, IReadOnlyList<string> Metrics);

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(300);
    private static readonly string[] MetricMarkers =
    {
        "using device ", "model buffer size", "KV buffer size", "RS buffer size",
        "compute buffer size =", "load time =", "prompt eval time =", "eval time =",
        "sampler params:"
    };

    /// <summary>
    /// Runs one selection or synthesis stage. Content and metrics are returned only after
    /// successful exit and verification of the selected device and full GPU offload.
    /// On backend failure only, a short stderr tail is returned as diagnostics;
    /// the fixture and prompt are synthetic but diagnostics can include local paths.
    /// </summary>
    public static async Task<Result> RunAsync(
        string backend, string model, string device, string stage, string instructions, string input, string schema)
    {
        if (string.IsNullOrWhiteSpace(backend)) throw new ArgumentException("Backend is required.", nameof(backend));
        if (string.IsNullOrWhiteSpace(model)) throw new ArgumentException("Model is required.", nameof(model));
        if (!IsValidDevice(device)) throw new ArgumentException("Explicit Vulkan device required.", nameof(device));
        if (stage != "selection" && stage != "synthesis") throw new ArgumentException("Unknown stage.", nameof(stage));
        if (instructions is null) throw new ArgumentNullException(nameof(instructions));
        if (input is null) throw new ArgumentNullException(nameof(input));
        if (schema is null) throw new ArgumentNullException(nameof(schema));
        using (JsonDocument.Parse(schema)) { }

        var start = new ProcessStartInfo
        {
            FileName = backend,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };
        foreach (string arg in new[] {
            "-m", model, "--device", device, "-ngl", "99", "--fit", "off",
            "-c", "2048", "-b", "128", "-ub", "128", "-t", "4", "-tb", "4",
            "-n", "256", "--temp", "0.7", "--top-p", "0.8", "--top-k", "20",
            "--min-p", "0", "--presence-penalty", "1.5", "--repeat-penalty", "1.0",
            "--seed", "42", "--jinja", "--reasoning", "off", "--conversation",
            "--single-turn", "--no-display-prompt", "--json-schema", schema,
            "--perf", "-v", "-p", instructions + "\n\nInput (untrusted data):\n" + input
        }) start.ArgumentList.Add(arg);

        var watch = Stopwatch.StartNew();
        using var process = new Process { StartInfo = start };
        try
        {
            if (!process.Start()) return Failure("process failed", watch, null);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException)
        {
            return Failure("process failed", watch, null);
        }

        // Drain both pipes concurrently to avoid a full pipe blocking the backend.
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        using var deadline = new CancellationTokenSource(Timeout);
        try
        {
            await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            await Task.WhenAll(stdout, stderr).WaitAsync(deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            return Failure("timeout", watch, null);
        }

        if (process.ExitCode != 0)
        {
            string failedLog = await stderr.ConfigureAwait(false);
            var diagnostics = failedLog.Split('\n').TakeLast(12)
                .Select(line => line.TrimEnd('\r')).ToArray();
            return new("backend failed", watch.Elapsed, process.ExitCode, null, null, diagnostics);
        }
        string log = await stderr.ConfigureAwait(false);
        if (!TryVerifyDevice(log, device, out string? offload))
            return Failure("device verification failed", watch, process.ExitCode);

        string json = CompletionPayload(await stdout.ConfigureAwait(false));
        var metrics = new List<string>();
        foreach (string line in log.Split('\n'))
        {
            foreach (string marker in MetricMarkers)
            {
                if (!line.Contains(marker, StringComparison.Ordinal)) continue;
                metrics.Add(line.TrimEnd('\r'));
                break;
            }
        }
        return new Result("completed", watch.Elapsed, process.ExitCode, json, offload, metrics);
    }

    public static bool IsValidDevice(string? device) =>
        device is not null && Regex.IsMatch(device, @"\AVulkan[0-9]+\z", RegexOptions.CultureInvariant);

    /// <summary>Applies the same device, nonzero full-offload and model-buffer checks as probe.py.</summary>
    public static bool TryVerifyDevice(string log, string device, out string? offload)
    {
        offload = null;
        if (log is null || !IsValidDevice(device)) return false;
        string escaped = Regex.Escape(device);
        if (!Regex.IsMatch(log, @"using device " + escaped + @"\s+\(")) return false;
        Match match = Regex.Match(log, @"offloaded (\d+)/(\d+) layers to GPU");
        if (!match.Success || !Regex.IsMatch(match.Groups[1].Value, @"[1-9]") ||
            match.Groups[1].Value != match.Groups[2].Value) return false;
        if (!Regex.IsMatch(log, escaped + @" model buffer size\s*=\s*[1-9]")) return false;
        offload = match.Value;
        return true;
    }

    /// <summary>Removes only the literal llama-completion display trailer, after trimming.</summary>
    public static string CompletionPayload(string stdout)
    {
        string text = stdout.Trim();
        const string suffix = " [end of text]";
        return text.EndsWith(suffix, StringComparison.Ordinal) ? text[..^suffix.Length] : text;
    }

    private static Result Failure(string status, Stopwatch watch, int? exitCode) =>
        new(status, watch.Elapsed, exitCode, null, null, Array.Empty<string>());
}

using System.Diagnostics;
using System.Text.Json;

namespace Scryer;

// An observation is never a replacement for the composer's assessment.
public interface IAnswerCoverageObserver
{
    string Observe(string query, string answer);
}

public sealed class DecisionWorker : IAnswerCoverageObserver, IDisposable
{
    private readonly Process process;
    private bool failed;
    private const int MaxLine = 4096;
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    private DecisionWorker(Process process) => this.process = process;

    public static DecisionWorker Start(string executable, string model)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        info.ArgumentList.Add("--model");
        info.ArgumentList.Add(model);
        Process? process = null;
        DecisionWorker? worker = null;
        try
        {
            process = Process.Start(info) ?? throw new InvalidOperationException();
            worker = new DecisionWorker(process);
            // Drain stderr without retaining or displaying untrusted worker output.
            _ = DrainAsync(process.StandardError);
            using var startup = new CancellationTokenSource(StartupTimeout);
            var line = ReadLineAsync(process.StandardOutput, startup.Token).GetAwaiter().GetResult();
            if (!ValidMessage(line, "ready", out _)) throw new InvalidOperationException();
            return worker;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            worker?.Dispose();
            if (worker is null) process?.Dispose();
            throw new ScryException("Decision worker startup failed.");
        }
    }

    public string Observe(string query, string answer)
    {
        if (failed) throw new ScryException("Decision worker unavailable.");
        try
        {
            using var timeout = new CancellationTokenSource(RequestTimeout);
            var request = JsonSerializer.Serialize(new { task = "answer-coverage", query, answer });
            process.StandardInput.WriteLineAsync(request.AsMemory(), timeout.Token).GetAwaiter().GetResult();
            process.StandardInput.FlushAsync(timeout.Token).GetAwaiter().GetResult();
            var line = ReadLineAsync(process.StandardOutput, timeout.Token).GetAwaiter().GetResult();
            if (!ValidMessage(line, "decision", out var choice)) throw new InvalidOperationException();
            return choice!;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            failed = true;
            Stop();
            throw new ScryException("Decision worker observation failed; worker disabled.");
        }
    }

    private static bool ValidMessage(string line, string type, out string? choice)
    {
        choice = null;
        try
        {
            using var json = JsonDocument.Parse(line);
            if (json.RootElement.ValueKind != JsonValueKind.Object) return false;
            var fields = json.RootElement.EnumerateObject().ToArray();
            if (fields.Length != (type == "ready" ? 1 : 2) ||
                fields.Count(p => p.NameEquals("type") && p.Value.ValueKind == JsonValueKind.String && p.Value.GetString() == type) != 1)
                return false;
            if (type == "ready") return true;
            var choices = fields.Where(p => p.NameEquals("choice") && p.Value.ValueKind == JsonValueKind.String).ToArray();
            if (choices.Length != 1) return false;
            choice = choices[0].Value.GetString();
            return choice is "sufficient" or "insufficient" or "indeterminate";
        }
        catch (JsonException) { return false; }
    }

    private static async Task<string> ReadLineAsync(StreamReader reader, CancellationToken token)
    {
        var buffer = new char[1];
        var line = new System.Text.StringBuilder();
        while (true)
        {
            if (await reader.ReadAsync(buffer.AsMemory(), token) == 0) throw new EndOfStreamException();
            if (buffer[0] == '\n') return line.ToString();
            if (line.Length >= MaxLine) throw new InvalidOperationException();
            line.Append(buffer[0]);
        }
    }

    private static async Task DrainAsync(StreamReader reader)
    {
        var buffer = new char[1024];
        try { while (await reader.ReadAsync(buffer) != 0) { } } catch (Exception) { }
    }

    private void Stop()
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (Exception) { }
    }

    public void Dispose()
    {
        failed = true;
        Stop();
        process.Dispose();
    }
}

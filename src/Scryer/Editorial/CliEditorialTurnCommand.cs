namespace Scryer.Editorial;

/// <summary>CLI provider approval and packet history are session-local.</summary>
public sealed class CliEditorialTurnCommand(
    Func<IEditorialSources> createSources,
    Func<IEditorialJsonProvider?> selectedProvider,
    Action ensureHealthy,
    TextReader input,
    TextWriter output)
{
    private EditorialRunner? runner;
    private readonly HashSet<string> approvedSelections = new(StringComparer.Ordinal);
    private IEditorialJsonProvider? approvedTurnProvider;

    private EditorialRunner GetRunner() => runner ??= new EditorialRunner(createSources(),
        new EditorialGuardedGeneration(() =>
        {
            var current = selectedProvider();
            return ReferenceEquals(current, approvedTurnProvider) ? current : null;
        }, ensureHealthy));

    public void Initialize(string openingText)
    {
        var packet = GetRunner().Initialize(openingText);
        Render(packet);
    }

    public void Export()
    {
        output.WriteLine("SENSITIVE: This exports all retained packets, including questions, answers, source excerpts and identifiers, projected requests, diagnostics, provider/model information and per-turn metrics when available. Packet Direct and Adjacent graphs and the derived metrics report are omitted. Content is untrusted and may include secrets or private material. Projections are not exact wire prompts/responses. A running turn may be incomplete; metrics can be disabled or unavailable. Review before sharing. Mounted or synchronized folders may transmit files. Existing files are not overwritten; a crash may leave a temporary file.");
        output.Write("New local file path (empty cancels): ");
        output.Flush();
        var path = input.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(path)) { output.WriteLine("Export cancelled."); return; }
        try
        {
            EditorialExportFile.SaveNew(path, GetRunner().ExportSnapshot);
            output.WriteLine("Export saved. Review it before sharing.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException or System.Text.Json.JsonException)
        {
            output.WriteLine("Export failed; no existing destination was overwritten. A temporary file may remain after interruption.");
        }
    }

    public void Execute(string query)
    {
        IEditorialJsonProvider? provider;
        try
        {
            ensureHealthy();
            provider = selectedProvider();
        }
        catch (Exception)
        {
            output.WriteLine("Editorial turn unavailable: provider health or selection could not be verified.");
            return;
        }
        if (provider is not IEditorialSelectionIdentity { SelectionIdentity: { Length: > 0 } identity } ||
            !EditorialText.Safe(identity, 512) || identity.IndexOfAny(['\r', '\n', '\t']) >= 0)
        {
            output.WriteLine("Editorial turn unavailable: choose an available provider and exact model first.");
            return;
        }

        if (!approvedSelections.Contains(identity))
        {
            output.WriteLine($"Editorial turns in this session send questions, bounded selected package excerpts, recent editorial chat, research titles and Oracle topic labels to {identity}.");
            if (!Confirm("Allow editorial turns to this provider/model for this session? [y/N] ")) return;
            approvedSelections.Add(identity);
        }

        var priorPacket = runner?.Packets.LastOrDefault(packet => !packet.IsStaticOpening);
        var prior = priorPacket is null ? null : priorPacket.ProviderSelection ?? "unbound";
        var transfer = prior is not null && prior != identity;
        if (transfer)
        {
            output.WriteLine($"Recent packet chat context will also be sent to {identity}; it was previously used with {prior}.");
            if (!Confirm("Transfer that context? [y/N] ")) return;
        }

        EditorialPacket packet;
        try
        {
            approvedTurnProvider = provider;
            packet = GetRunner().RunAsync(query, confirmContextTransfer: transfer).GetAwaiter().GetResult();
        }
        catch (EditorialException e)
        {
            output.WriteLine(e.Failure switch
            {
                EditorialFailure.Recovery => "Editorial turn stopped: provider recovery is required.",
                EditorialFailure.ContextTransferRequired => "Editorial turn stopped: provider/model changed; confirm context transfer and retry.",
                _ => "Editorial turn stopped safely; no unvalidated response was accepted."
            });
            return;
        }
        catch (OperationCanceledException)
        {
            output.WriteLine("Editorial turn cancelled; late provider output was discarded.");
            return;
        }
        catch (Exception)
        {
            output.WriteLine("Editorial turn stopped safely; package or host state is unavailable.");
            return;
        }
        finally
        {
            approvedTurnProvider = null;
        }

        Render(packet);
    }

    private void Render(EditorialPacket packet)
    {
        output.WriteLine(packet.IsStaticOpening
            ? "Editorial turn 0: static opening"
            : $"Editorial turn {packet.Turn}: {packet.Status}");
        foreach (var stage in packet.IsStaticOpening ? [] : packet.Stages)
        {
            var reference = stage.DiagnosticReference is null ? "" : $"; request_id={stage.DiagnosticReference}";
            output.WriteLine($"  {stage.Stage}: {stage.Status} ({stage.Reason}{reference})");
        }
        foreach (var response in packet.Responses)
        {
            output.WriteLine($"  [{(response.Origin == EditorialResponseOrigin.NullReading ? "Null Reading" : response.Mode.ToString())}] {response.Text}");
            var citations = EditorialTopicDisplay.Citations(runner!.SourceGraph, packet, response);
            if (!citations.IsEmpty) output.WriteLine($"    Sources: {string.Join("; ", citations)}");
        }
        var suggestions = EditorialTopicDisplay.Suggestions(runner!.SourceGraph, packet);
        if (!suggestions.IsEmpty)
        {
            output.WriteLine("  Oracle suggestions (read-only):");
            foreach (var suggestion in suggestions) output.WriteLine($"    {suggestion}");
        }
    }

    private bool Confirm(string prompt)
    {
        output.Write(prompt);
        output.Flush();
        var answer = input.ReadLine()?.Trim();
        return string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase);
    }
}

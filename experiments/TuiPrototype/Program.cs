using Terminal.Gui;

Application.Init();
try
{
    var top = Application.Top;
    var transcript = new TextView
    {
        X = 0, Y = 0, Width = Dim.Percent(65), Height = Dim.Fill(2),
        ReadOnly = true, WordWrap = true, CanFocus = false
    };
    var stateHeader = new Label("[STATE — SYNTHETIC]\nIdle")
    {
        X = Pos.Right(transcript), Y = 0, Width = Dim.Fill(), Height = 2
    };
    var state = new TextView
    {
        X = Pos.Right(transcript), Y = 2, Width = Dim.Fill(), Height = Dim.Fill(2),
        ReadOnly = true, WordWrap = true, CanFocus = false
    };
    var hint = new Label("Enter: submit | PgUp/PgDn: transcript | Ctrl+PgUp/PgDn: state | Ctrl+End: latest | Ctrl+Q: exit")
    {
        X = 0, Y = Pos.AnchorEnd(2), Width = Dim.Fill(), Height = 1
    };
    var prompt = new Label("> ") { X = 0, Y = Pos.AnchorEnd(1), Width = 2, Height = 1 };
    var input = new TextField("")
    {
        X = 2, Y = Pos.AnchorEnd(1), Width = Dim.Fill(), Height = 1
    };
    top.Add(transcript, stateHeader, state, hint, prompt, input);

    var transcriptParts = new List<Func<string>>();
    var scenario = new List<PreviewEntry>();
    var scenarioStep = 0;
    var following = true;
    var simulationRunning = false;
    var topicsAvailable = false;
    var stateFollowing = true;
    var trace = new List<string>();
    var status = "Idle";

    void RenderState()
    {
        var oldTop = state.TopRow;
        stateHeader.Text = "[STATE — SYNTHETIC]\n" + status;
        state.Text = "[TRACE HISTORY]\n" + string.Join("\n", trace);
        state.TopRow = stateFollowing
            ? Math.Max(0, state.Lines - Math.Max(1, state.Frame.Height))
            : oldTop;
        state.SetNeedsDisplay();
        stateHeader.SetNeedsDisplay();
    }

    void Trace(string entry)
    {
        trace.Add("· " + entry);
        RenderState();
    }

    void Render()
    {
        var oldTop = transcript.TopRow;
        transcript.Text = string.Concat(transcriptParts.Select(part => part()));
        transcript.TopRow = following
            ? Math.Max(0, transcript.Lines - Math.Max(1, transcript.Frame.Height))
            : oldTop;
        transcript.SetNeedsDisplay();
    }

    void Append(string value)
    {
        transcriptParts.Add(() => value);
        Render();
    }

    void AddScenario()
    {
        if (scenario.Count > 0)
        {
            scenarioStep = (scenarioStep + 1) % 3;
            Render();
            Trace($"Synthetic preview snapshot {scenarioStep + 1}/3");
            return;
        }

        // These are supplied fixture snapshots, not a session-window implementation.
        var fixtures = new[]
        {
            new PreviewEntry("scry", "Where is the lantern?", "Near the harbor.",
                ["eligible", "outside", "outside"], ["eligible", "outside", "outside"],
                ["eligible", "outside", "outside"], ["eligible", "outside", "outside"]),
            new PreviewEntry("speculate", "Who lit it?", "Perhaps the night watch.",
                ["eligible", "eligible", "outside"], ["not projected", "not projected", "not projected"],
                ["eligible", "eligible", "outside"], ["eligible", "eligible", "outside"]),
            new PreviewEntry("scry", "What does the light mean?", "No matching material was found.",
                ["eligible", "eligible", "eligible"], ["eligible", "eligible", "eligible"],
                ["eligible", "eligible", "eligible"], ["eligible", "eligible", "eligible"]),
            new PreviewEntry("apocrypha", "Tell a tale of the light.", "A fictional keeper watched the sea.",
                ["unknown", "eligible", "eligible"], ["not projected", "not projected", "not projected"],
                ["unknown", "eligible", "eligible"], ["unknown", "eligible", "eligible"])
        };
        transcriptParts.Add(() => "[CONTEXT SCENARIO — SYNTHETIC]\n" +
               $"Supplied snapshot {scenarioStep + 1}/3, not actual requests. Run context again to advance.\n" +
               "S=selection, Y=synthesis; E=eligible, -=outside/not projected, ?=unknown.\n" +
               "Markers describe history fields only; they do not describe evidence.\n\n");
        foreach (var entry in fixtures)
        {
            scenario.Add(entry);
            transcriptParts.Add(() => entry.Render(scenarioStep));
        }
        Append("[SYNTHETIC TIMELINE — additional commands, no exchange shown]\n" +
               "> help\n> record\n> help\n> help\n> record\n> help\n" +
               "> help\n> record\n> help\n> help\n> record\n> help\n\n");
        Append("[END CONTEXT SCENARIO]\n\n");
        Trace("Synthetic preview snapshot 1/3");
    }

    Append("[SYNTHETIC TERMINAL UI PROTOTYPE]\n" +
           "No vault, provider, or production shell is connected.\n" +
           "Try help, stream, record, context, or any other input.\n\n");
    RenderState();

    input.KeyPress += args =>
    {
        switch (args.KeyEvent.Key)
        {
            case Key.CtrlMask | Key.Q:
                Application.RequestStop();
                args.Handled = true;
                break;
            case Key.CtrlMask | Key.PageUp:
                stateFollowing = false;
                state.TopRow = Math.Max(0, state.TopRow - Math.Max(1, state.Frame.Height - 1));
                args.Handled = true;
                break;
            case Key.CtrlMask | Key.PageDown:
                state.TopRow = Math.Min(
                    Math.Max(0, state.Lines - Math.Max(1, state.Frame.Height)),
                    state.TopRow + Math.Max(1, state.Frame.Height - 1));
                args.Handled = true;
                break;
            case Key.PageUp:
                following = false;
                transcript.TopRow = Math.Max(0, transcript.TopRow - Math.Max(1, transcript.Frame.Height - 1));
                args.Handled = true;
                break;
            case Key.PageDown:
                transcript.TopRow = Math.Min(
                    Math.Max(0, transcript.Lines - Math.Max(1, transcript.Frame.Height)),
                    transcript.TopRow + Math.Max(1, transcript.Frame.Height - 1));
                args.Handled = true;
                break;
            case Key.End | Key.CtrlMask:
                following = true;
                stateFollowing = true;
                Render();
                RenderState();
                args.Handled = true;
                break;
            case Key.Enter:
                var command = input.Text.ToString() ?? "";
                if (simulationRunning && command.Trim().ToLowerInvariant() != "exit")
                {
                    args.Handled = true;
                    break;
                }
                input.Text = "";
                following = true;
                Append($"> {command}\n");
                switch (command.Trim().ToLowerInvariant())
                {
                    case "exit":
                        Application.RequestStop();
                        break;
                    case "help":
                        Append("[HELP]\n  · stream: simulated incremental response\n" +
                                "  · record: show a synthetic record\n" +
                               "  · context: add / advance synthetic context snapshots\n" +
                               "  · 1 or 2: select a fixture topic after stream\n  · exit: close\n\n");
                        break;
                    case "context":
                        AddScenario();
                        break;
                    case "record":
                        Append("[SAMPLE RECORD — SYNTHETIC]\n" +
                               "To: Night watch\nFrom: Harbor office\n\n" +
                               "The blue lantern is lit for the evening shift.\n" +
                               "No reply is required.\n\n");
                        break;
                    case "stream":
                        simulationRunning = true;
                        topicsAvailable = false;
                        status = "Simulated dowsing / search";
                        Trace("Entered simulated dowsing / search (no search)");
                        Append("[SCRY — SIMULATED]\n");
                        var chunks = new[] { "A distant ", "light appears ", "at the harbor. ",
                            "This is ", "fixture text, ", "not a provider response.\n\n" };
                        var index = 0;
                        var phase = 0;
                        Application.MainLoop.AddTimeout(TimeSpan.FromMilliseconds(500), _ =>
                        {
                            if (phase == 0)
                            {
                                phase++;
                                status = "Simulated augury / selection";
                                Trace("Entered simulated augury / selection (no selection)");
                                return true;
                            }
                            if (phase == 1)
                            {
                                phase++;
                                status = $"Streaming fixture: {index}/{chunks.Length} chunks";
                                Trace("Started simulated stream");
                                return true;
                            }
                            Append(chunks[index++]);
                            status = $"Streaming fixture: {index}/{chunks.Length} chunks";
                            RenderState();
                            if (index < chunks.Length) return true;
                            simulationRunning = false;
                            status = "Complete";
                            Trace("Simulated stream complete");
                            Append("[RELATED TOPICS — FIXTURE]\n" +
                                   "  1. Harbor lights\n  2. Night watch\n" +
                                   "Enter 1 or 2 to select a fixture topic.\n\n");
                            topicsAvailable = true;
                            return false;
                        });
                        break;
                    case "1":
                    case "2":
                        if (!topicsAvailable)
                        {
                            Append("[No fixture topics available yet. Run stream first.]\n\n");
                            break;
                        }
                        var topic = command.Trim() == "1" ? "Harbor lights" : "Night watch";
                        topicsAvailable = false;
                        status = "Fixture topic selected";
                        Trace($"Selected fixture topic: {topic}");
                        Append($"[TOPIC — SYNTHETIC]\n{topic}\n" +
                               "No search or model was invoked.\n\n");
                        break;
                    case "":
                        Append("\n");
                        break;
                    default:
                        Append("[SIMULATION] Input received; no search or model was invoked.\n\n");
                        break;
                }
                args.Handled = true;
                break;
        }
    };
    input.SetFocus();
    Application.Run();
}
finally
{
    Application.Shutdown();
}

// The UI consumes supplied field-level states; it does not derive context policy.
internal sealed record PreviewEntry(
    string Kind, string Query, string Response,
    string[] SelectionQuery, string[] SelectionResponse,
    string[] SynthesisQuery, string[] SynthesisResponse)
{
    private static string Mark(string status) => status switch
    {
        "eligible" => "E",
        "outside" => "-outside",
        "not projected" => "-not projected",
        _ => "?"
    };

    public string Render(int step) =>
        $"[S:{Mark(SelectionQuery[step])} Y:{Mark(SynthesisQuery[step])}] > {Kind}: {Query}\n" +
        $"[S:{Mark(SelectionResponse[step])} Y:{Mark(SynthesisResponse[step])}] {Response}\n\n";
}

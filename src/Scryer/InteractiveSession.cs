namespace Scryer;

// Owns the interactive loop; command semantics and state remain in Shell.
public sealed class InteractiveSession(TextReader input, TextWriter output, Shell shell, Action<string?>? recordInput = null,
    Action? ensureProviderHealthy = null)
{
    public void Run()
    {
        while (true)
        {
            output.Write("> ");
            output.Flush();
            var line = input.ReadLine();
            recordInput?.Invoke(line);
            if (line is null) return;
            ensureProviderHealthy?.Invoke();
            bool keepGoing;
            try { keepGoing = shell.Execute(line); }
            finally { ensureProviderHealthy?.Invoke(); }
            if (!keepGoing) return;
        }
    }
}

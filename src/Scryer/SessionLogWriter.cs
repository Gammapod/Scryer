using System.Text;

namespace Scryer;

// Duplicates public shell output; user input is recorded separately after ReadLine.
public sealed class SessionLogWriter(TextWriter terminal, TextWriter log) : TextWriter
{
    public override Encoding Encoding => terminal.Encoding;
    public override void Write(char value) { terminal.Write(value); log.Write(value); }
    public override void Write(string? value) { terminal.Write(value); log.Write(value); }
    public override void WriteLine(string? value) { terminal.WriteLine(value); log.WriteLine(value); }
    public override void Flush() { terminal.Flush(); log.Flush(); }
    public void RecordInput(string? input)
    {
        if (input is not null) log.WriteLine(input);
        log.Flush();
    }
}

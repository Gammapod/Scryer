using System.Text;
using System.Diagnostics;
using RecordRetrieval;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}

var s = new RecordSession(SyntheticRecords.Create());
Check(s.Open("notice-1").Status == "not_found" && !s.IsOpen("notice-1") &&
      s.Find("blue lantern").Record == new Descriptor("notice-1", "notice", false) &&
      !s.IsOpen("notice-1"), "RECORD find and open are distinct");
var payload = s.Open("notice-1");
Check(payload.Status == "opened" && payload.Payload!.SequenceEqual(Encoding.UTF8.GetBytes("A blue lantern is lit.\nEnd of notice.\n")) &&
      s.IsOpen("notice-1") && !new RecordSession(SyntheticRecords.Create()).IsOpen("notice-1"),
    "RECORD exact UTF-8 bytes and session reset");
Check(s.Find("shared handle").Status == "ambiguous" && s.Open("duplicate-1").Status == "not_found" &&
      s.Find("missing").Status == "not_found" && s.Find("harbor signal").Status == "found" &&
      s.Open("message-1", "wrong").Status == "denied" && !s.IsOpen("message-1") &&
      s.Open("message-1", "tide").Status == "opened", "RECORD ambiguity and key failure recover");
Check(s.Find("").Status == "invalid" && s.Find("Blue lantern").Status == "not_found" &&
      s.Find("blue lantern ").Status == "not_found" && s.Find("blue\u001blantern").Status == "invalid",
    "RECORD exact handle matching and invalid input");
foreach (var bad in new[] { "a\u001bb", "a\rb", "a\tb", "a\u009bb", "a\u202eb", "a\u2028b", "\ud800" })
{
    var unsafeSession = new RecordSession([new("x", "notice", "handle", null, bad)]);
    unsafeSession.Find("handle");
    Check(unsafeSession.Open("x").Status == "unsafe_payload" && !unsafeSession.IsOpen("x"),
        "RECORD unsafe payload rejected " + Convert.ToHexString(Encoding.Unicode.GetBytes(bad)));
}
var duplicates = new RecordSession([new("same", "notice", "one", null, "ok"), new("same", "notice", "two", null, "ok")]);
Check(duplicates.Find("one").Status == "ambiguous", "RECORD duplicate identity fails closed");

var start = new ProcessStartInfo("dotnet")
{
    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
    UseShellExecute = false
};
start.ArgumentList.Add(typeof(RecordSession).Assembly.Location);
using var process = Process.Start(start)!;
process.StandardInput.Write("find shared handle\nopen duplicate-1\nfind blue lantern\nopen notice-1\nexit\n");
process.StandardInput.Close();
using var output = new MemoryStream();
var copy = process.StandardOutput.BaseStream.CopyToAsync(output);
var errors = process.StandardError.ReadToEndAsync();
await Task.WhenAll(copy, errors);
await process.WaitForExitAsync();
Check(process.ExitCode == 0 && output.ToArray().SequenceEqual(Encoding.UTF8.GetBytes("A blue lantern is lit.\nEnd of notice.\n")) &&
      errors.Result.Contains("ambiguous") && errors.Result.Contains("not_found") && errors.Result.Contains("found id=notice-1"),
    "RECORD standalone separates status and exact payload");

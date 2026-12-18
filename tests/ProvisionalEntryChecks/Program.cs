using Scryer;
using System.Text;

static void Check(string json, string expected, bool valid)
{
    for (int chunk = 1; chunk <= Math.Max(1, json.Length); chunk++)
    {
        var decoder = new ProvisionalEntryDecoder();
        var output = new StringBuilder();
        for (int i = 0; i < json.Length; i += chunk)
            output.Append(decoder.Append(json.Substring(i, Math.Min(chunk, json.Length - i))));
        bool complete = decoder.Complete();
        if (output.ToString() != expected || complete != valid)
            throw new Exception($"chunk {chunk}: {json}: got [{output}], valid {complete}, failed {decoder.Failed}");
    }
}

Check("{\"entry\":\"hello\"}", "hello", true);
Check("{\"metadata\":{\"entry\":\"secret\"},\"entry\":\"a\\n\\u001b\\ud83d\\ude00\"}", "a\\u000A\\u001B😀", true);
Check("{\"\\u0065ntry\":\"a\\\"b\\\\c\"}", "a\"b\\c", true);
Check("{\"entry\":\"first\",\"entry\":\"secret\"}", "first", false);
Check("{\"entry\":\"unterminated", "unterminated", false);
Check("{\"entry\":\"ok\"} trailing", "ok", false);
Check("{\"entry\":42}", "", false);
Check("{\"other\":\"secret\"}", "", false);
Check("[]", "", false);
Check("{\"entry\":\"\\ud83d\\ude00\"}", "😀", true);
Check("{\"entry\":\"\\ud83dx\"}", "", false);
Check("{\"entry\":\"\\udc00\"}", "", false);
Check("{\"entry\":\"a\\u202eb\"}", "a\\u202Eb", true);
Check("{\"entry\":\"\\q\"}", "", false);
var limited = new ProvisionalEntryDecoder();
if (limited.Append(new string('x', 1_048_577)) != "" || !limited.Failed || limited.Complete())
    throw new Exception("input limit");
var fragmented = new ProvisionalEntryDecoder();
if (fragmented.Append("{\"entry\":\"ok\",\"metadata\":\"") != "ok")
    throw new Exception("fragmented prefix");
var allocationBefore = GC.GetAllocatedBytesForCurrentThread();
for (var i = 0; i < 12000; i++)
    if (fragmented.Append("x") != "") throw new Exception("post-entry output");
var allocated = GC.GetAllocatedBytesForCurrentThread() - allocationBefore;
if (allocated > 8_000_000 || fragmented.Append("\"}") != "" || !fragmented.Complete())
    throw new Exception("fragmented post-entry allocation or completion");
Console.WriteLine("PASS: DECODER fragmented post-entry bounded copying");
Console.WriteLine("Provisional entry checks passed.");

using Scryer;

namespace Scryer.Desktop.View;

// Snapshot-derived presentation links, not live session offers.
public static class OpenedRecordLinks
{
    public static Dictionary<RecordSelectionReference, string> FromSnapshot(InquirySnapshot snapshot)
    {
        var result = new Dictionary<RecordSelectionReference, string>();
        foreach (var line in snapshot.Transcript)
            if (line.ResponseId == HandoffResponseId.Record &&
                line.Status == InquiryResponseStatus.Accepted && !line.IsError &&
                line.RecordSelection is { Number: > 0 } reference)
                result[reference] = line.Text;
        return result;
    }
}

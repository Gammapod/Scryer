using Scryer;
using System.Threading.Channels;

// This project must compile and run with the contract project alone.
var fixture = new SyntheticSession();
IInquirySession session = fixture;
using (var view = session.Attach())
{
    if (view.Initial.Revision != 0 || !session.SubmitInquiryAsync("test").GetAwaiter().GetResult() ||
        !view.Updates.TryRead(out var update) || update.Revision != 1 ||
        update.Transcript.Single().Text != "test")
        throw new Exception("Standalone fixture subscription failed");
}
if (!fixture.Detached) throw new Exception("View did not detach");
var references = typeof(IInquirySession).Assembly.GetReferencedAssemblies();
if (references.Any(a => a.Name == "Scryer"))
    throw new Exception("Contract depends on the engine");
Console.WriteLine("CONTRACT standalone frontend surface passed");

sealed class SyntheticSession : IInquirySession
{
    private readonly Channel<InquirySnapshot> updates = Channel.CreateUnbounded<InquirySnapshot>();
    public bool Detached { get; private set; }
    public InquiryView Attach() => new(new(0, InquiryActivity.Ready, [], []), updates.Reader,
        () => Detached = true);
    public Task<bool> SubmitInquiryAsync(string inquiry)
    {
        updates.Writer.TryWrite(new(1, InquiryActivity.Ready,
            [new(1, null, inquiry, Action: InquiryActionKind.Scry)], []));
        return Task.FromResult(true);
    }
    public Task<bool> SubmitActionAsync(InquiryAction action) => Task.FromResult(false);
    public Task<bool> SelectRecordAsync(long menuId, int number) => Task.FromResult(false);
    public Task<bool> SelectRelatedTopicAsync(long menuId, int number) => Task.FromResult(false);
}

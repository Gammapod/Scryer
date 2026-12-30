using Avalonia.Controls;
using Scryer;

namespace Scryer.Desktop.View;

// Desktop shell; the session presentation is shared with the browser probe.
public sealed class SessionWindow : Window
{
    private readonly SessionView sessionView;

    public long AppliedRevision => sessionView.AppliedRevision;
    public bool IsInputEmpty => sessionView.IsInputEmpty;
    public string CurrentThemeName => sessionView.CurrentThemeName;
    public bool SelectThemeForCapture(string name) => sessionView.SelectThemeForCapture(name);
    public static string StageLine(EditorialTurnStageOutcome stage) => SessionView.StageLine(stage);

    public SessionWindow(IInquirySession session)
    {
        Title = "Scryer — interface experiment";
        Width = 1100; Height = 720; MinWidth = 700; MinHeight = 450;
        sessionView = new SessionView(session);
        Content = sessionView;
        Closed += (_, _) => sessionView.Dispose();
    }
}

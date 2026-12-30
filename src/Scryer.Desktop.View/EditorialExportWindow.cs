using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Scryer;

namespace Scryer.Desktop.View;

public static class EditorialExportPresentation
{
    public const string Disclosure =
        "The requested export contains all retained turn packets and available per-packet metrics, including sensitive " +
        "questions, answers, excerpts, source identifiers and provider information. It is not a capture of exact wire " +
        "prompts or responses. Packet Direct and Adjacent graphs and the derived metrics report are omitted. A concurrent export may include an " +
        "in-progress packet with null metrics; other metrics can also be unavailable. Untrusted input may include " +
        "secrets. This material can reveal private content, activity and configuration. Review the file before sharing. " +
        "Mounted or cloud-synchronized folders may sync it. " +
        "A new file is created; existing files are never overwritten. A crash may leave a temporary file.";
    public const string PacketScope = "All retained turn packets and available per-packet metrics";
    public static bool CanSave(bool resultsSelected, bool busy) => resultsSelected && !busy;
    public static bool SupportsSnapshot(EditorialExportSnapshot snapshot) => snapshot.Schema == 3;
}

internal sealed class EditorialExportWindow : Window
{
    private readonly IEditorialExportSession session;
    private readonly RadioButton results = new() { Content = EditorialExportPresentation.PacketScope, GroupName = "scope" };
    private readonly Button save = new() { Content = "Choose location and save" };
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap };
    private bool busy;

    public EditorialExportWindow(IEditorialExportSession session)
    {
        this.session = session;
        Title = "Export editorial session";
        Width = 600;
        Height = 480;
        MinWidth = 450;
        MinHeight = 380;
        var close = new Button { Content = "Close" };
        close.Click += (_, _) => Close();
        results.IsCheckedChanged += (_, _) => UpdateSave();
        save.Click += async (_, _) => await Save();
        UpdateSave();
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(20), Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "EXPORT EDITORIAL SESSION", FontWeight = FontWeight.Bold },
                    new TextBlock { Text = EditorialExportPresentation.Disclosure, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = "Choose what to export:", FontWeight = FontWeight.Bold },
                    results,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { save, close } },
                    message
                }
            }
        };
    }

    private void UpdateSave() => save.IsEnabled = EditorialExportPresentation.CanSave(results.IsChecked == true, busy);

    private async Task Save()
    {
        if (!EditorialExportPresentation.CanSave(results.IsChecked == true, busy)) return;
        busy = true;
        UpdateSave();
        message.Text = "";
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save editorial export as a new file",
                SuggestedFileName = "scryer-session.json",
                FileTypeChoices = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
            });
            if (file is null) return;
            var path = file.TryGetLocalPath();
            if (path is null)
            {
                message.Text = "Choose a local filesystem path. No file was saved.";
                return;
            }
            var snapshot = session.ExportSnapshot;
            if (!EditorialExportPresentation.SupportsSnapshot(snapshot))
            {
                message.Text = "Export unavailable: the session returned an unsupported export format. No file was saved.";
                return;
            }
            EditorialExportFile.SaveNew(path, snapshot);
            message.Text = "Export saved. Review it before sharing.";
        }
        catch (Exception)
        {
            message.Text = "Export failed. The destination may already exist or be inaccessible; no existing file was overwritten. A temporary file may remain.";
        }
        finally { busy = false; UpdateSave(); }
    }
}

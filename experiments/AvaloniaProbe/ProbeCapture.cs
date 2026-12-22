using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Scryer;

using Scryer.Desktop.View;

namespace AvaloniaProbe;

// This captures only a newly rasterized, in-process synthetic view, never desktop pixels.
internal static class ProbeCapture
{
    private static readonly string OutputDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "AppData", "Local", "Temp", "opencode", "scryer-synthetic-capture-" + Guid.NewGuid().ToString("N"));

    public static async Task<string> CaptureAsync(SessionWindow window, IInquirySession session, InquirySnapshot expected, string? theme)
    {
        if (theme is not null && theme is not ("Phosphor" or "Amber"))
            throw new ArgumentException("Expected capture theme Phosphor or Amber.");
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            var result = await Dispatcher.UIThread.InvokeAsync(() =>
            {
                void VerifySession()
                {
                    using var current = session.Attach();
                    if (current.Initial.Revision != expected.Revision)
                        throw new InvalidOperationException("Session changed since checkpoint; request a fresh snapshot.");
                }
                VerifySession();
                if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop ||
                    !ReferenceEquals(desktop.MainWindow, window) || window.GetType() != typeof(SessionWindow) ||
                    !window.IsVisible || window.Content is not Control root)
                    throw new InvalidOperationException("Synthetic window is not available.");
                if (!window.IsInputEmpty)
                    throw new InvalidOperationException("Clear window input before synthetic capture.");
                if (window.AppliedRevision > expected.Revision)
                    throw new InvalidOperationException("View advanced past checkpoint; request a fresh snapshot.");
                if (window.AppliedRevision != expected.Revision)
                    return null;
                if (theme is not null && !window.SelectThemeForCapture(theme))
                    throw new InvalidOperationException("Synthetic theme is unavailable.");
                var selectedTheme = window.CurrentThemeName;
                if (theme is not null && selectedTheme != theme)
                    throw new InvalidOperationException("Synthetic theme did not apply.");
                root.UpdateLayout();
                VerifySession();
                if (window.AppliedRevision != expected.Revision || !window.IsInputEmpty || window.CurrentThemeName != selectedTheme)
                    throw new InvalidOperationException("View changed during capture.");
                var width = (int)Math.Ceiling(window.Bounds.Width);
                var height = (int)Math.Ceiling(window.Bounds.Height);
                if (width <= 0 || height <= 0 || width > 4096 || height > 4096)
                    throw new InvalidOperationException("Synthetic view has invalid capture dimensions.");
                Directory.CreateDirectory(OutputDirectory);
                var suffix = theme is null ? "" : $"-{theme.ToLowerInvariant()}";
                var path = Path.Combine(OutputDirectory, $"revision-{expected.Revision}{suffix}.png");
                using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
                bitmap.Render(window);
                VerifySession();
                if (window.AppliedRevision != expected.Revision || !window.IsInputEmpty || window.CurrentThemeName != selectedTheme)
                    throw new InvalidOperationException("View changed during capture.");
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                bitmap.Save(file);
                return path;
            });
            if (result is not null) return result;
            await Task.Delay(25);
        }
        throw new TimeoutException("View did not display the requested revision.");
    }
}

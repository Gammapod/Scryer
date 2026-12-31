using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Threading;
using RealSessionHost;
using Scryer;

internal static class Program
{
    internal static string Scenario = "";
    internal static int Result = 1;
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length != 1) return 2;
        Scenario = args[0];
        AppBuilder.Configure<TestApp>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);
        return Result;
    }
}

public sealed class TestApp : Application
{
    public override void OnFrameworkInitializationCompleted()
    {
        var desktop = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var backend = new Backend
        {
            Mismatch = Program.Scenario is "mismatch" or "offline-settings-error" or "openrouter-error",
            SavedOffline = Program.Scenario == "offline-settings"
        };
        var offline = Program.Scenario is "offline-settings" or "offline-plain" or "offline-settings-error";
        var provider = Program.Scenario == "openrouter-error" ? "openrouter" : "chatgpt";
        var request = new LaunchRequest(offline ? new("offline", "") : new(provider, "synthetic-model"), "synthetic-source")
        { EnableSavedSettings = Program.Scenario is "offline-settings" or "offline-settings-error" or "openrouter-error" };
        Window? sessionWindow = null;
        var failed = false;
        var shutdowns = 0;
        var startup = new StartupWindow(request, backend, desktop, () => failed = true,
            _ => Program.Scenario == "handoff-failure"
                ? throw new InvalidOperationException("Synthetic window failure")
                : sessionWindow = new Window { Title = "Synthetic session" }, () => shutdowns++);
        desktop.MainWindow = startup;
        startup.Opened += async (_, _) =>
        {
            try
            {
                var panel = (StackPanel)((ScrollViewer)startup.Content!).Content!;
                var message = (TextBlock)panel.Children[0];
                var buttons = (StackPanel)panel.Children[1];
                var approve = (Button)buttons.Children[0];
                var decline = (Button)buttons.Children[1];
                if (backend.Mismatch)
                {
                    await Wait(() => message.Text!.Contains("could not complete"));
                    Check(!approve.IsEnabled && backend.Compiles == 0 && backend.Starts == 0, "mismatch fails closed");
                    if (Program.Scenario is "offline-settings-error" or "openrouter-error")
                        Check(message.Text!.Contains("--offline") && message.Text.Contains("recovery") &&
                            !message.Text.Contains("--settings") && !message.Text.Contains("Scryer CLI"),
                            "provider-neutral failure guidance");
                    Click(decline);
                }
                else
                {
                await Wait(() => approve.IsEnabled);
                if (offline)
                {
                    Check(message.Text!.Contains("synthetic-source") && message.Text.Contains("plaintext") &&
                        message.Text.Contains("no provider is connected") && message.Text.Contains("model-dependent actions are unavailable"),
                        "offline disclosure shows request");
                    if (request.EnableSavedSettings)
                        Check(message.Text.Contains("credential-only connection") && message.Text.Contains("saved switching") &&
                            message.Text.Contains("exact-model selection and change") && message.Text.Contains("confirmed removal") &&
                            message.Text.Contains("OpenRouter and ChatGPT model discovery require separate network authorization") &&
                            message.Text.Contains("cancellation or failure during refresh may require recovery") &&
                            message.Text.Contains("Connection alone does not activate a model") &&
                            message.Text.Contains("separate approval") && message.Text.Contains("removal requires confirmation"),
                            "settings disclosure describes capabilities and approvals");
                    else
                        Check(!message.Text.Contains("provider settings service"), "plain offline does not advertise settings");
                }
                else
                    Check(message.Text!.Contains("synthetic-source") && message.Text.Contains("synthetic-model") &&
                        message.Text.Contains("plaintext") && message.Text.Contains("no provider or model fallback"),
                        "first disclosure shows request");
                Check(backend.Compiles == 0 && backend.Starts == 0, "no work before approval");
                if (Program.Scenario == "decline")
                {
                    Click(decline);
                    await Wait(() => !startup.IsEnabled);
                    Check(backend.Compiles == 0 && backend.Starts == 0, "decline does no work");
                }
                else
                {
                    backend.BlockCompile = Program.Scenario == "close-compile";
                    Click(approve);
                    await Wait(() => backend.Compiles == 1);
                    if (backend.BlockCompile)
                    {
                        startup.Close();
                        Check(!startup.IsEnabled && backend.Package.Disposals == 0, "close waits for compile");
                        backend.CompileGate.SetResult();
                        await Wait(() => backend.Package.Disposals == 1);
                        Check(backend.Starts == 0 && sessionWindow is null, "no handoff after close");
                    }
                    else
                    {
                        await Wait(() => approve.IsEnabled);
                        Check(message.Text!.Contains("synthetic-package") && message.Text.Contains("plaintext") &&
                            message.Text.Contains("Approve this package separately") && backend.Starts == 0,
                            "package disclosure precedes second approval");
                        if (Program.Scenario == "decline-package")
                        {
                            Click(decline);
                            await Wait(() => backend.Package.Disposals == 1);
                            Check(backend.Starts == 0, "package decline prevents start");
                        }
                        else
                        {
                            backend.BlockStart = Program.Scenario == "close-start";
                            Click(approve);
                            await Wait(() => backend.Starts == 1);
                            if (backend.BlockStart)
                            {
                                startup.Close();
                                Check(!startup.IsEnabled && backend.Package.Disposals == 0, "close waits for start");
                                backend.StartGate.SetResult();
                                await Wait(() => backend.Package.Disposals == 1);
                                Check(backend.Hosted.Disposals == 1 && sessionWindow is null, "close prevents handoff");
                            }
                            else if (Program.Scenario == "handoff-failure")
                            {
                                await Wait(() => message.Text!.Contains("could not complete"));
                                Check(!approve.IsEnabled && backend.Hosted.Disposals == 1 &&
                                    backend.Package.Disposals == 1, "failed window creation releases handoff");
                                Click(decline);
                            }
                            else
                            {
                                await Wait(() => sessionWindow is { IsVisible: true });
                                Check(ReferenceEquals(desktop.MainWindow, sessionWindow), "main window transferred");
                                Check(backend.Package.Disposals == 0 && backend.Hosted.Disposals == 0, "handoff retains ownership");
                                backend.Hosted.Block = true;
                                sessionWindow!.Close();
                                Check(!sessionWindow.IsEnabled && backend.Hosted.Disposals == 1 &&
                                    backend.Package.Disposals == 0, "session close waits for drain");
                                backend.Hosted.Gate.SetResult();
                                await Wait(() => backend.Package.Disposals == 1);
                                Check(backend.Hosted.Disposals == 1, "handoff cleanup once");
                            }
                        }
                    }
                }
                }
                await Wait(() => shutdowns == 1);
                Check(!failed && Dispatcher.UIThread.CheckAccess(), "cleanup succeeds on UI thread");
                Program.Result = 0;
                Console.WriteLine("PASS WINDOW " + Program.Scenario);
                desktop.Shutdown();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                desktop.Shutdown();
            }
        };
        base.OnFrameworkInitializationCompleted();
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
    }
    private static async Task Wait(Func<bool> predicate)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!predicate())
        {
            if (DateTime.UtcNow > until) throw new TimeoutException("Window checkpoint timed out");
            await Task.Delay(10);
        }
        Check(Dispatcher.UIThread.CheckAccess(), "checkpoint must run on UI thread");
    }

    private sealed class Backend : IStartupBackend
    {
        public int Compiles, Starts;
        public bool BlockCompile, BlockStart, Mismatch, SavedOffline;
        public TaskCompletionSource CompileGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource StartGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Package Package = new();
        public Hosted Hosted = new();
        public Task<RequestedSelection> ReadSavedSelectionAsync() => Task.FromResult(
            SavedOffline ? new RequestedSelection("offline", "") : new RequestedSelection("chatgpt", Mismatch ? "other" : "synthetic-model"));
        public async Task<IStartupPackage> CompileAsync(LaunchRequest request)
        {
            Compiles++;
            if (BlockCompile) await CompileGate.Task;
            return Package;
        }
        public async Task<IHostedSession> StartAsync(LaunchRequest request, IStartupPackage package)
        {
            Starts++;
            if (BlockStart) await StartGate.Task;
            return Hosted;
        }
    }
    private sealed class Package : IStartupPackage
    {
        public string Path => "synthetic-package";
        public int? DocumentCount => 1;
        public int? SectionCount => 2;
        public int? WarningCount => 0;
        public int Disposals;
        public void Dispose() => Disposals++;
    }
    private sealed class Hosted : IHostedSession
    {
        public IInquirySession Session => null!;
        public int Disposals;
        public bool Block;
        public TaskCompletionSource Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async ValueTask DisposeAsync()
        {
            Disposals++;
            if (Block) await Gate.Task;
        }
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Input;
using Avalonia.Threading;
using Scryer;
using System.Globalization;

namespace Scryer.Desktop.View;

public sealed class SessionWindow : Window
{
    private readonly IInquirySession session;
    private readonly InquiryView view;
    private readonly CancellationTokenSource closed = new();
    private readonly TextBox input = new() { PlaceholderText = "Try an inquiry, or search for missing" };
    private readonly TextBox terminalInput = new()
    {
        Background = InterfaceThemes.Player[0].Terminal,
        BorderBrush = InterfaceThemes.Player[0].Terminal,
        BorderThickness = new Thickness(0),
        Padding = new Thickness(0),
        Height = 34,
        VerticalAlignment = VerticalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center,
        CaretBrush = InterfaceThemes.Player[0].Accent,
        FocusAdorner = null
    };
    private readonly TextBlock terminalPlaceholder = new()
    {
        Text = "Ask an editorial question…",
        IsHitTestVisible = false,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly Canvas terminalCursorLayer = new() { IsHitTestVisible = false };
    private readonly TextBlock terminalCursor = new()
    {
        Text = "_",
        IsHitTestVisible = false,
        IsVisible = false
    };
    private readonly TextBlock terminalPrompt = new() { Text = ">", FontSize = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
    private readonly TextBlock terminalBusy = new() { Text = "WORKING... / NOT READY TO SUBMIT", IsVisible = false, Margin = new Thickness(0, 0, 0, 4) };
    private readonly ComboBox mode = new()
    {
        ItemsSource = new[] { "Scour", "Editorial turn" }, SelectedIndex = 0
    };
    private readonly Button send = new() { Content = "Submit" };
    private readonly Button providerSettings = new() { Content = "Provider settings" };
    private readonly Button menuButton = new() { Content = "Menu" };
    private Grid? menuOverlay;
    private readonly List<(Control Control, bool Enabled)> menuDisabled = [];
    private readonly TextBlock status = new();
    private readonly StackPanel conversation = new() { Spacing = 10 };
    private readonly ScrollViewer transcriptScroll = new();
    private readonly ScrollViewer stateScroll = new();
    private readonly StackPanel trace = new() { Spacing = 6 };
    private readonly StackPanel bootLog = new() { Spacing = 4 };
    private readonly DispatcherTimer stateAnimation = new() { Interval = TimeSpan.FromMilliseconds(110) };
    private readonly DispatcherTimer revealAnimation = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private readonly DispatcherTimer cursorBlink = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly TerminalPromptHistory promptHistory = new();
    private bool editorialSubmitting;
    private bool cursorOn = true;
    private readonly Dictionary<(long Turn, EditorialResponseMode Mode), TerminalReveal> reveals = [];
    private readonly Dictionary<(long Turn, EditorialResponseMode Mode), TextBlock> revealBlocks = [];
    private readonly List<(long Turn, EditorialResponseMode Mode)> revealOrder = [];
    private readonly string[] spinnerFrames = ["/", "—", "\\", "|"];
    private int spinnerFrame;
    private TextBlock? animatedStateLine;
    private string animatedStateText = "";
    private InquiryActivity? lastBootActivity;
    private readonly Dictionary<(long Turn, EditorialTurnStage Stage), (string State, TextBlock Line)> editorialStageStates = [];
    private readonly HashSet<long> readyEditorialTurns = [];
    private readonly TextBlock offerStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly List<Button> citationLinks = [];
    private EditorialOfferId? displayedFirstEditorialOffer;
    private readonly Border documentPanel = new() { IsVisible = false };
    private readonly TextBlock documentBody = new() { TextWrapping = TextWrapping.Wrap };
    private long? lastOpenedRecordTurn;
    private InterfaceTheme theme = InterfaceThemes.Player[0];
    private IBrush Ink => theme.Text;
    private IBrush Muted => theme.Muted;
    private IBrush Accent => theme.Accent;
    private readonly Border terminalSurface = new();
    private readonly Border inputSurface = new();
    private readonly GridSplitter terminalSplitter = new();
    private readonly GridSplitter topSplitter = new();
    private readonly GridSplitter stateScryerSplitter = new();
    private readonly GridSplitter asterismEchoSplitter = new();
    private readonly ColumnDefinition leftPanelColumn = new() { Width = new GridLength(2, GridUnitType.Star) };
    private readonly RowDefinition statePanelRow = new() { Height = new GridLength(1, GridUnitType.Star) };
    private readonly RowDefinition inputPanelRow = new() { Height = new GridLength(190) };
    private readonly Border stateSurface = new();
    private readonly TextBlock heading = new();
    private readonly TextBlock offlineWarning = new() { TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock terminalHeading = new();
    private readonly TextBlock inputHeading = new();
    private readonly TextBlock stateHeading = new();
    private readonly TextBlock turnHeading = new();
    private readonly TextBlock documentHeading = new();
    private readonly TextBlock documentSubtitle = new();
    private readonly Button closeDocument = new() { Content = "CLOSE  [×]", HorizontalAlignment = HorizontalAlignment.Right };
    private readonly ComboBox themePicker = new();
    private readonly CheckBox showDebug = new() { Content = "Show debug controls", IsChecked = false };
    private InquirySnapshot? latestSnapshot;
    private bool streamFailed;
    private ResearchView? researchView;
    private ProviderSettingsWindow? settingsPanel;
    private readonly Border metricsPanel = new() { IsVisible = false };
    private readonly StackPanel metricsContent = new() { Spacing = 8 };
    private readonly Button metricsClose = new() { Content = "CLOSE  [×]", HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Button metricsRefresh = new() { Content = "Refresh report" };
    private readonly HashSet<EditorialTurnStage> chartStages = Enum.GetValues<EditorialTurnStage>().ToHashSet();
    private (int Turn, EditorialTurnStage Stage)? selectedMetricPoint;

    // Observed only by the offline synthetic capture host.
    public long AppliedRevision { get; private set; } = -1;
    public bool IsInputEmpty => string.IsNullOrEmpty(input.Text);
    public string CurrentThemeName => theme.Name;

    // Synthetic capture selects through the same control as the debug UI.
    public bool SelectThemeForCapture(string name)
    {
        var index = Array.FindIndex(InterfaceThemes.Player, t => t.Name == name);
        if (index < 0) return false;
        themePicker.SelectedIndex = index;
        return true;
    }

    public SessionWindow(IInquirySession session)
    {
        this.session = session;
        // Keep a dedicated scrollbar gutter without Fluent's wide hover treatment.
        Resources["ScrollBarSize"] = 8d;
        Resources["ScrollBarButtonArrowIconFontSize"] = 0d;
        terminalInput.Classes.Add("terminal-prompt-input");
        Styles.Add(new Style(x => x.OfType<ScrollViewer>())
        {
            Setters = { new Setter(ScrollViewer.AllowAutoHideProperty, false) }
        });
        Styles.Add(new Style(x => x.OfType<TextBox>().Class("terminal-prompt-input"))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, theme.Terminal),
                new Setter(TemplatedControl.BorderBrushProperty, theme.Terminal),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(0)),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(0))
            }
        });
        Styles.Add(new Style(x => x.OfType<TextBox>().Class("terminal-prompt-input").Class(":focus"))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, theme.Terminal),
                new Setter(TemplatedControl.BorderBrushProperty, theme.Terminal),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(0)),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(0))
            }
        });
        Styles.Add(new Style(x => x.OfType<TextBox>().Class("terminal-prompt-input")
            .Class(":focus").Template().OfType<Border>().Name("PART_BorderElement"))
        {
            Setters =
            {
                new Setter(Border.BackgroundProperty, theme.Terminal),
                new Setter(Border.BorderBrushProperty, theme.Terminal),
                new Setter(Border.BorderThicknessProperty, new Thickness(0))
            }
        });
        Styles.Add(new Style(x => x.OfType<TextBox>().Class("terminal-prompt-input")
            .Class(":focus").Template().OfType<TextPresenter>().Name("PART_TextPresenter"))
        {
            Setters =
            {
                new Setter(TextPresenter.CaretBrushProperty, Brushes.Transparent)
            }
        });
        Title = "Scryer — interface experiment";
        Width = 1100; Height = 720; MinWidth = 700; MinHeight = 450;
        WindowState = WindowState.FullScreen;
        view = session.Attach();
        var top = new DockPanel { LastChildFill = true, Margin = new Thickness(24) };
        var header = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 20) };
        string? applicationVersion = null;
        try { applicationVersion = (session as IApplicationVersionSession)?.ApplicationVersion; }
        catch { /* An unavailable host identity must not prevent the session opening. */ }
        heading.Text = ApplicationVersionHeading(applicationVersion); heading.FontSize = 11;
        var headerRow = new DockPanel();
        DockPanel.SetDock(menuButton, Dock.Right);
        headerRow.Children.Add(menuButton);
        void CloseMenu()
        {
            if (menuOverlay is null || Content is not Grid root) return;
            if (providerSettings.Parent is Panel panel) panel.Children.Remove(providerSettings);
            root.Children.Remove(menuOverlay);
            menuOverlay = null;
            foreach (var (control, enabled) in menuDisabled) control.IsEnabled = enabled;
            menuDisabled.Clear();
            menuButton.Focus();
        }
        void OpenMenu()
        {
            if (menuOverlay is not null || Content is not Grid root || root.Children.Count > 3) return;
            var menuTheme = InterfaceThemes.Player[1];
            menuDisabled.Clear();
            foreach (var child in root.Children)
            {
                menuDisabled.Add((child, child.IsEnabled));
                child.IsEnabled = false;
            }
            var exit = new Button { Content = "Close menu", Background = menuTheme.Button, Foreground = menuTheme.Text };
            var fullscreen = new Button
            {
                Content = WindowState == WindowState.FullScreen ? "Exit fullscreen  [F11]" : "Enter fullscreen  [F11]",
                Background = menuTheme.Button, Foreground = menuTheme.Text
            };
            var quit = new Button { Content = "Quit Scryer", Background = menuTheme.Button, Foreground = menuTheme.Text };
            providerSettings.Background = menuTheme.Button;
            providerSettings.Foreground = menuTheme.Text;
            providerSettings.FontFamily = fullscreen.FontFamily = quit.FontFamily = exit.FontFamily = menuTheme.Font;
            var options = new StackPanel { Spacing = 10 };
            options.Children.Add(new TextBlock { Text = "MENU", Foreground = menuTheme.Accent,
                FontFamily = menuTheme.Font, FontWeight = FontWeight.Bold });
            options.Children.Add(providerSettings);
            options.Children.Add(fullscreen);
            options.Children.Add(quit);
            options.Children.Add(exit);
            var card = new Border
            {
                Background = menuTheme.Background, BorderBrush = menuTheme.Accent, BorderThickness = new Thickness(1),
                Padding = new Thickness(24), Width = 340, MaxWidth = 340,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = options
            };
            menuOverlay = new Grid { Background = new SolidColorBrush(Color.FromArgb(180, 0, 0, 0)) };
            menuOverlay.Children.Add(card);
            var currentOverlay = menuOverlay;
            currentOverlay.AddHandler(PointerPressedEvent, (_, e) =>
            {
                if (!ReferenceEquals(e.Source, currentOverlay)) return;
                e.Handled = true;
                CloseMenu();
            }, Avalonia.Interactivity.RoutingStrategies.Bubble);
            menuOverlay.AddHandler(KeyDownEvent, (_, e) =>
            {
                if (e.Key != Key.Tab) return;
                var buttons = new[] { providerSettings, fullscreen, quit, exit }.Where(b => b.IsEnabled).ToArray();
                var current = FocusManager?.GetFocusedElement();
                var index = Array.FindIndex(buttons, b => ReferenceEquals(b, current));
                var direction = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1;
                buttons[index < 0 ? 0 : (index + direction + buttons.Length) % buttons.Length].Focus();
                e.Handled = true;
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            root.Children.Add(menuOverlay);
            exit.Click += (_, _) => CloseMenu();
            fullscreen.Click += (_, _) =>
            {
                WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;
                CloseMenu();
            };
            quit.Click += (_, _) => { CloseMenu(); Close(); };
            Dispatcher.UIThread.Post(() => (providerSettings.IsEnabled ? providerSettings : fullscreen).Focus());
        }
        menuButton.Click += (_, _) => OpenMenu();
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.F11)
            {
                WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;
                if (menuOverlay is not null) CloseMenu();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                if (menuOverlay is not null) { CloseMenu(); e.Handled = true; }
                else if (Content is Grid root && root.Children.Count == 3)
                {
                    OpenMenu();
                    e.Handled = true;
                }
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        var metricsButton = new Button { Content = "Turn metrics" };
        metricsButton.Click += (_, _) => { RefreshMetrics(); metricsPanel.IsVisible = true; };
        if (session is IProviderSettingsSession providerSession)
        {
            providerSettings.Click += (_, _) =>
            {
                if (settingsPanel is not null) return;
                CloseMenu();
                var overlay = new Grid { Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)) };
                top.IsEnabled = false;
                documentPanel.IsEnabled = false;
                settingsPanel = new ProviderSettingsWindow(providerSession.ProviderSettings, this,
                    () => { ((Grid)Content!).Children.Remove(overlay); settingsPanel = null; top.IsEnabled = true; documentPanel.IsEnabled = true; UpdateEditorialInputState(); if (terminalInput.IsEnabled) terminalInput.Focus(); },
                    () => { UpdateProviderLabel(); UpdateEditorialInputState(); }, !streamFailed && latestSnapshot?.Activity == InquiryActivity.Ready,
                    () => (session as IEditorialMetricsSession)?.EditorialMetrics)
                { Margin = new Thickness(100, 65, 100, 65) };
                overlay.Children.Add(settingsPanel);
                overlay.AddHandler(PointerPressedEvent, (_, e) =>
                {
                    if (!ReferenceEquals(e.Source, overlay)) return;
                    e.Handled = true;
                    settingsPanel?.DismissIfIdle();
                }, Avalonia.Interactivity.RoutingStrategies.Bubble);
                ((Grid)Content!).Children.Add(overlay);
                settingsPanel.Focus();
            };
        }
        DockPanel.SetDock(showDebug, Dock.Right);
        headerRow.Children.Add(showDebug);
        headerRow.Children.Add(heading);
        header.Children.Add(headerRow);
        header.Children.Add(offlineWarning);
        DockPanel.SetDock(header, Dock.Top);
        top.Children.Add(header);
        var query = new DockPanel { LastChildFill = true };
        var prompt = new TextBlock { Text = ">", Foreground = InterfaceThemes.DebugAccent, FontSize = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        DockPanel.SetDock(prompt, Dock.Left); query.Children.Add(prompt);
        DockPanel.SetDock(mode, Dock.Left); query.Children.Add(mode);
        DockPanel.SetDock(send, Dock.Right); query.Children.Add(send);
        input.Margin = new Thickness(8, 0, 8, 0);
        query.Children.Add(input);
        input.Background = mode.Background = send.Background = InterfaceThemes.DebugSurface;
        input.Foreground = mode.Foreground = send.Foreground = InterfaceThemes.DebugText;
        status.Foreground = InterfaceThemes.DebugText;
        themePicker.ItemsSource = InterfaceThemes.Player.Select(t => t.Name).ToArray(); themePicker.SelectedIndex = 0;
        themePicker.Background = InterfaceThemes.DebugSurface; themePicker.Foreground = InterfaceThemes.DebugText; themePicker.MinWidth = 120;
        var debugHeading = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        debugHeading.Children.Add(new TextBlock { Text = "DEBUG CONTROLS", Foreground = InterfaceThemes.DebugAccent, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center });
        debugHeading.Children.Add(new TextBlock { Text = "PLAYER THEME:", Foreground = InterfaceThemes.DebugText, VerticalAlignment = VerticalAlignment.Center });
        debugHeading.Children.Add(themePicker);
        debugHeading.Children.Add(metricsButton);
        if (session is IEditorialExportSession exportSession)
        {
            var exportButton = new Button { Content = "Export session" };
            exportButton.Click += async (_, _) => await new EditorialExportWindow(exportSession).ShowDialog(this);
            debugHeading.Children.Add(exportButton);
        }
        else providerSettings.IsEnabled = false;
        var debugContent = new StackPanel { Spacing = 7, Children = { debugHeading, query, status } };
        var debugArea = new Border { Background = InterfaceThemes.DebugBackground, BorderBrush = InterfaceThemes.DebugAccent,
            BorderThickness = new Thickness(1), Padding = new Thickness(10), Margin = new Thickness(0, 12, 0, 0),
            IsVisible = false, Child = debugContent };
        showDebug.IsCheckedChanged += (_, _) => debugArea.IsVisible = showDebug.IsChecked == true;
        DockPanel.SetDock(debugArea, Dock.Bottom);
        top.Children.Add(debugArea);
        terminalSurface.Padding = new Thickness(18, 9, 4, 9);
        transcriptScroll.Content = conversation;
        var terminalPromptRow = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(terminalPrompt, Dock.Left);
        terminalPromptRow.Children.Add(terminalPrompt);
        var terminalEntry = new Grid();
        terminalEntry.Children.Add(terminalInput);
        terminalEntry.Children.Add(terminalPlaceholder);
        terminalEntry.Children.Add(terminalCursorLayer);
        terminalCursorLayer.Children.Add(terminalCursor);
        terminalPromptRow.Children.Add(terminalEntry);
        terminalPromptRow.Background = Brushes.Transparent;
        var terminalLayout = new DockPanel { LastChildFill = true };
        terminalHeading.Text = "◈  SCRYER"; terminalHeading.FontWeight = FontWeight.Bold;
        terminalHeading.Margin = new Thickness(0, 0, 0, 6);
        DockPanel.SetDock(terminalHeading, Dock.Top);
        terminalLayout.Children.Add(terminalHeading);
        terminalLayout.Children.Add(transcriptScroll);
        terminalSurface.Child = terminalLayout;
        inputHeading.Text = "◈  INPUT"; inputHeading.FontWeight = FontWeight.Bold;
        inputSurface.Padding = new Thickness(18, 9, 4, 9);
        inputSurface.Child = new StackPanel { Spacing = 8, Children = { inputHeading, terminalPromptRow, terminalBusy } };
        terminalSplitter.HorizontalAlignment = HorizontalAlignment.Stretch;
        terminalSplitter.VerticalAlignment = VerticalAlignment.Stretch;
        terminalSplitter.ResizeDirection = GridResizeDirection.Rows;
        terminalSplitter.Opacity = 0.45;
        Avalonia.Automation.AutomationProperties.SetName(terminalSplitter, "Resize terminal and input panels");
        stateHeading.Text = "◈  STATE"; stateHeading.FontWeight = FontWeight.Bold;
        stateSurface.Padding = new Thickness(18, 9, 4, 9);
        var stateHeader = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(turnHeading, Dock.Right);
        stateHeader.Children.Add(turnHeading);
        stateHeader.Children.Add(stateHeading);
        stateScroll.Content = new StackPanel { Spacing = 12, Children = { bootLog, trace } };
        var stateLayout = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(stateHeader, Dock.Top);
        stateLayout.Children.Add(stateHeader);
        stateLayout.Children.Add(stateScroll);
        stateSurface.Child = stateLayout;
        researchView = new ResearchView(() => { },
            question => SubmitEditorialTurn(question), SelectEditorialOffer, theme, showClose: false);
        void ConfigureColumnSplitter(GridSplitter splitter, string name, Grid grid, int column)
        {
            splitter.HorizontalAlignment = HorizontalAlignment.Stretch;
            splitter.VerticalAlignment = VerticalAlignment.Stretch;
            splitter.ResizeDirection = GridResizeDirection.Columns;
            splitter.Opacity = 0.45;
            Avalonia.Automation.AutomationProperties.SetName(splitter, name);
            Grid.SetColumn(splitter, column);
            grid.Children.Add(splitter);
        }
        var upperPanels = new Grid { ColumnDefinitions = new ColumnDefinitions { leftPanelColumn,
            new ColumnDefinition(new GridLength(12)), new ColumnDefinition(new GridLength(3, GridUnitType.Star)) } };
        upperPanels.ColumnDefinitions[2].MinWidth = 100;
        var leftPanels = new Grid { RowDefinitions = new RowDefinitions { statePanelRow,
            new RowDefinition(new GridLength(12)), new RowDefinition(new GridLength(2, GridUnitType.Star)),
            new RowDefinition(new GridLength(12)), inputPanelRow } };
        leftPanels.RowDefinitions[2].MinHeight = 80;
        leftPanels.Children.Add(stateSurface);
        stateScryerSplitter.HorizontalAlignment = HorizontalAlignment.Stretch;
        stateScryerSplitter.VerticalAlignment = VerticalAlignment.Stretch;
        stateScryerSplitter.ResizeDirection = GridResizeDirection.Rows;
        stateScryerSplitter.Opacity = 0.45;
        Avalonia.Automation.AutomationProperties.SetName(stateScryerSplitter, "Resize state and Scryer panels");
        Grid.SetRow(stateScryerSplitter, 1);
        leftPanels.Children.Add(stateScryerSplitter);
        Grid.SetRow(terminalSurface, 2);
        leftPanels.Children.Add(terminalSurface);
        Grid.SetRow(terminalSplitter, 3);
        leftPanels.Children.Add(terminalSplitter);
        Grid.SetRow(inputSurface, 4);
        leftPanels.Children.Add(inputSurface);
        upperPanels.Children.Add(leftPanels);
        ConfigureColumnSplitter(topSplitter, "Resize left and right panels", upperPanels, 1);
        var rightPanels = new Grid { RowDefinitions = new RowDefinitions("2*,12,*") };
        rightPanels.RowDefinitions[0].MinHeight = 80;
        rightPanels.RowDefinitions[2].MinHeight = 80;
        rightPanels.Children.Add(researchView);
        asterismEchoSplitter.HorizontalAlignment = HorizontalAlignment.Stretch;
        asterismEchoSplitter.VerticalAlignment = VerticalAlignment.Stretch;
        asterismEchoSplitter.ResizeDirection = GridResizeDirection.Rows;
        asterismEchoSplitter.Opacity = 0.45;
        Avalonia.Automation.AutomationProperties.SetName(asterismEchoSplitter, "Resize asterism and selected echo panels");
        Grid.SetRow(asterismEchoSplitter, 1);
        rightPanels.Children.Add(asterismEchoSplitter);
        Grid.SetRow(researchView.SelectedEchoPanel, 2);
        rightPanels.Children.Add(researchView.SelectedEchoPanel);
        Grid.SetColumn(rightPanels, 2);
        upperPanels.Children.Add(rightPanels);
        top.Children.Add(upperPanels);
        closeDocument.Click += (_, _) => documentPanel.IsVisible = false;
        var documentLayout = new DockPanel { LastChildFill = true };
        var documentHeader = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 0, 18) };
        documentHeader.Children.Add(closeDocument);
        documentHeading.Text = "RECORD / OPEN DOCUMENT"; documentHeading.FontWeight = FontWeight.Bold;
        documentSubtitle.Text = "Opened record  //  retained in this session"; documentSubtitle.TextWrapping = TextWrapping.Wrap;
        documentHeader.Children.Add(documentHeading);
        documentHeader.Children.Add(documentSubtitle);
        DockPanel.SetDock(documentHeader, Dock.Top);
        documentLayout.Children.Add(documentHeader);
        documentLayout.Children.Add(new ScrollViewer
        {
            Content = documentBody,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        documentPanel.BorderThickness = new Thickness(1);
        documentPanel.Padding = new Thickness(24);
        documentPanel.Margin = new Thickness(100, 65, 100, 65);
        documentPanel.Child = documentLayout;
        var layers = new Grid();
        layers.Children.Add(top);
        layers.Children.Add(documentPanel);
        metricsClose.Click += (_, _) => metricsPanel.IsVisible = false;
        metricsRefresh.Click += (_, _) => RefreshMetrics();
        var metricsHeader = new StackPanel { Spacing = 8, Children = {
            metricsClose, new TextBlock { Text = "EDITORIAL TURN METRICS / RECENT WINDOW", FontWeight = FontWeight.Bold },
            metricsRefresh } };
        var metricsLayout = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(metricsHeader, Dock.Top);
        metricsLayout.Children.Add(metricsHeader);
        metricsLayout.Children.Add(new ScrollViewer { Content = metricsContent, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto });
        metricsPanel.BorderThickness = new Thickness(1);
        metricsPanel.Padding = new Thickness(24);
        metricsPanel.Margin = new Thickness(100, 65, 100, 65);
        metricsPanel.Child = metricsLayout;
        layers.Children.Add(metricsPanel);
        layers.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (layers.Children.Count > 3) return;
            var panel = metricsPanel.IsVisible ? metricsPanel : documentPanel.IsVisible ? documentPanel : null;
            if (panel is null || new Rect(panel.Bounds.Size).Contains(e.GetPosition(panel))) return;
            panel.IsVisible = false;
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Content = layers;
        themePicker.SelectionChanged += (_, _) =>
        {
            if (themePicker.SelectedIndex < 0) return;
            theme = InterfaceThemes.Player[themePicker.SelectedIndex];
            ApplyTheme();
            if (latestSnapshot is not null) Render(latestSnapshot);
        };
        ApplyTheme();
        // Initial sizing only: subsequent theme changes must not undo manual resizing.
        statePanelRow.Height = new GridLength(statePanelRow.MinHeight);
        inputPanelRow.Height = new GridLength(inputPanelRow.MinHeight);
        send.Click += async (_, _) => await Submit();
        input.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && send.IsEnabled) { e.Handled = true; await Submit(); }
        };
        terminalInput.KeyDown += async (_, e) =>
        {
            if (e.Key is Key.Up or Key.Down)
            {
                e.Handled = true;
                terminalInput.Text = e.Key == Key.Up
                    ? promptHistory.Previous(terminalInput.Text ?? "")
                    : promptHistory.Next();
                terminalInput.CaretIndex = terminalInput.Text?.Length ?? 0;
                UpdateTerminalCursor();
                return;
            }
            if (e.Key != Key.Enter || !terminalInput.IsEnabled) return;
            e.Handled = true;
            if (editorialSubmitting || latestSnapshot?.Activity != InquiryActivity.Ready)
            {
                status.Text = "Session is busy; your next prompt is ready to send when the session is ready.";
                return;
            }
            var question = terminalInput.Text ?? "";
            promptHistory.Add(question);
            terminalInput.Clear();
            await SubmitEditorialTurn(question, restoreOnBusy: true);
            UpdateEditorialInputState();
        };
        terminalInput.TextChanged += (_, _) =>
        {
            UpdateTerminalCursor();
            terminalPlaceholder.IsVisible = string.IsNullOrEmpty(terminalInput.Text) && !terminalInput.IsFocused;
        };
        terminalInput.KeyUp += (_, _) => UpdateTerminalCursor();
        terminalInput.PointerReleased += (_, _) => UpdateTerminalCursor();
        terminalInput.GotFocus += (_, _) =>
        {
            cursorOn = true;
            cursorBlink.Start();
            terminalPlaceholder.IsVisible = string.IsNullOrEmpty(terminalInput.Text) && !terminalInput.IsFocused;
            Dispatcher.UIThread.Post(UpdateTerminalCursor);
        };
        terminalInput.LostFocus += (_, _) =>
        {
            cursorBlink.Stop();
            terminalCursor.IsVisible = false;
            terminalPlaceholder.IsVisible = string.IsNullOrEmpty(terminalInput.Text);
        };
        Opened += (_, _) => Dispatcher.UIThread.Post(() => { if (terminalInput.IsEnabled) terminalInput.Focus(); });
        Closed += (_, _) => { settingsPanel?.Shutdown(); closed.Cancel(); view.Dispose(); };
        stateAnimation.Tick += (_, _) =>
        {
            spinnerFrame = (spinnerFrame + 1) % spinnerFrames.Length;
            if (animatedStateLine is not null)
                animatedStateLine.Text = $"{spinnerFrames[spinnerFrame]}  {animatedStateText}";
        };
        Closed += (_, _) => stateAnimation.Stop();
        revealAnimation.Tick += (_, _) => AdvanceReveal();
        Closed += (_, _) => revealAnimation.Stop();
        cursorBlink.Tick += (_, _) => { cursorOn = !cursorOn; terminalCursor.IsVisible = terminalInput.IsFocused && cursorOn; };
        Closed += (_, _) => cursorBlink.Stop();
        Render(view.Initial);
        UpdateProviderLabel();
        UpdateEditorialInputState();
        _ = Observe();
    }

    private async Task Submit()
    {
        if (mode.SelectedIndex == 1)
        {
            await SubmitEditorialTurn(input.Text ?? string.Empty);
            return;
        }
        if (mode.SelectedIndex != 0)
        {
            status.Text = "Choose a debug action.";
            return;
        }
        try { await session.SubmitActionAsync(new(InquiryActionKind.Scour, input.Text ?? string.Empty)); }
        catch (Exception) { status.Text = "Action failed; see session state. No automatic retry."; }
    }

    private Task SubmitEditorialTurn(string question, bool restoreOnBusy = false) =>
        RunEditorialTurn((editorial, confirmation) => editorial.SubmitEditorialTurnAsync(question, confirmation),
            restoreOnBusy ? question : null);

    private Task SelectEditorialOffer(EditorialOfferId offerId) =>
        RunEditorialTurn((editorial, confirmation) => editorial.SelectEditorialOfferAsync(offerId, confirmation),
            fromOffer: true);

    private async Task RunEditorialTurn(
        Func<IEditorialInquirySession, Guid?, Task<EditorialTurnSubmission>> submit,
        string? restoreOnBusy = null, bool fromOffer = false)
    {
        if (editorialSubmitting || streamFailed) return;
        editorialSubmitting = true;
        var initiatingSelection = fromOffer ? researchView?.CaptureSelection() : null;
        if (fromOffer)
        {
            offerStatus.Text = "";
            researchView?.SetActionMessage("");
        }
        UpdateOracleLinks();
        try
        {
            if (session is not IEditorialInquirySession editorial)
            {
                status.Text = "Editorial turns are unavailable in this session.";
                if (fromOffer) offerStatus.Text = status.Text;
                return;
            }

            // Availability is host-owned and is deliberately re-read immediately before
            // submission; persisted settings are not authorization.
            var availability = editorial.EditorialAvailability;
            if (availability != EditorialCapabilityStatus.Available)
            {
                status.Text = availability == EditorialCapabilityStatus.RecoveryRequired
                    ? "Editorial turn unavailable: provider recovery is required."
                    : "Editorial turns are unavailable.";
                if (fromOffer) offerStatus.Text = status.Text;
                return;
            }

            var result = await submit(editorial, null);
            if (result.Status == EditorialTurnSubmissionStatus.ContextTransferRequired &&
                result.ContextTransfer is { } transfer)
            {
                if (!await ConfirmContextTransfer(transfer))
                {
                    if (fromOffer) offerStatus.Text = "Context transfer declined; no follow-up was started.";
                    return;
                }
                // Check current host capability again before using the single-use ID.
                if (editorial.EditorialAvailability != EditorialCapabilityStatus.Available)
                {
                    status.Text = "Editorial capability changed; no context was transferred.";
                    if (fromOffer) offerStatus.Text = status.Text;
                    return;
                }
                result = await submit(editorial, transfer.ConfirmationId);
            }

            status.Text = result.Status switch
            {
                EditorialTurnSubmissionStatus.Completed => "Editorial turn completed.",
                EditorialTurnSubmissionStatus.Partial => "Editorial turn completed partially.",
                EditorialTurnSubmissionStatus.Failed => "Editorial turn failed.",
                EditorialTurnSubmissionStatus.Cancelled => "Editorial turn cancelled.",
                EditorialTurnSubmissionStatus.Busy => "Session is busy.",
                EditorialTurnSubmissionStatus.Unavailable => "Editorial turns are unavailable.",
                EditorialTurnSubmissionStatus.RecoveryRequired => "Provider recovery is required.",
                EditorialTurnSubmissionStatus.InvalidConfirmation => "Context confirmation expired or no longer matches; no retry was made.",
                EditorialTurnSubmissionStatus.ContextTransferRequired => "Context transfer confirmation is required.",
                EditorialTurnSubmissionStatus.StaleOffer => "This offer is no longer available.",
                _ => "Editorial turn ended."
            };
            if (fromOffer) offerStatus.Text = EditorialResponsePresentation.OracleOfferMessage(result.Status) ?? "";
            if (restoreOnBusy is not null && result.Status == EditorialTurnSubmissionStatus.Busy &&
                string.IsNullOrEmpty(terminalInput.Text))
            {
                terminalInput.Text = restoreOnBusy;
                terminalInput.CaretIndex = restoreOnBusy.Length;
            }
        }
        catch (Exception)
        {
            status.Text = "Editorial turn failed; see session state. No automatic retry.";
            if (fromOffer) offerStatus.Text = status.Text;
        }
        finally
        {
            editorialSubmitting = false;
            if (fromOffer) researchView?.SetActionMessageForSelection(offerStatus.Text ?? "", initiatingSelection);
            UpdateEditorialInputState();
            if (metricsPanel.IsVisible) RefreshMetrics();
        }
    }

    private async Task<bool> ConfirmContextTransfer(EditorialContextTransfer transfer)
    {
        return await InAppConfirmation.ShowAsync(this, theme, "CONFIRM EDITORIAL CONTEXT TRANSFER",
            "Continuing would transfer earlier editorial context between provider/model identities. Review the identities before deciding.\n\n" +
            $"From: {string.Join(", ", transfer.From)}\nTo: {transfer.To}",
            null, "Transfer context and continue");
    }

    private async Task Observe()
    {
        try
        {
            await foreach (var snapshot in view.Updates.ReadAllAsync(closed.Token))
                await Dispatcher.UIThread.InvokeAsync(() => Render(snapshot));
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                status.Text = "Display stream ended. Restart the probe to reattach.";
                streamFailed = true;
                researchView?.MarkStale();
                terminalBusy.IsVisible = false;
                revealAnimation.Stop();
                foreach (var (key, reveal) in reveals)
                {
                    reveal.Complete();
                    if (revealBlocks.TryGetValue(key, out var block)) block.Text = reveal.Text;
                }
                send.IsEnabled = false;
                UpdateEditorialInputState();
                settingsPanel?.SetTurnReady(false);
            });
        }
    }

    private void Render(InquirySnapshot snapshot)
    {
        var initial = latestSnapshot is null;
        var followTranscript = transcriptScroll.Extent.Height <= transcriptScroll.Viewport.Height ||
            transcriptScroll.Offset.Y + transcriptScroll.Viewport.Height >= transcriptScroll.Extent.Height - 24;
        var followState = stateScroll.Extent.Height <= stateScroll.Viewport.Height ||
            stateScroll.Offset.Y + stateScroll.Viewport.Height >= stateScroll.Extent.Height - 24;
        latestSnapshot = snapshot;
        researchView?.Apply(snapshot);
        terminalBusy.IsVisible = ShowTerminalBusy(snapshot.Activity, streamFailed);
        if (metricsPanel.IsVisible) RefreshMetrics();
        var turnIds = snapshot.Transcript.Select(line => line.TurnId);
        if (snapshot.EditorialTurn is { } currentTurn) turnIds = turnIds.Append(currentTurn.Turn);
        var latestTurn = turnIds.Select(turn => (long?)turn).Max();
        turnHeading.Text = latestTurn is null ? "Turn: —" : $"Turn: {latestTurn}";
        UpdateProviderLabel();
        UpdateEditorialInputState();
        if (!streamFailed) status.Text = $"SESSION • {snapshot.Activity} • revision {snapshot.Revision}";
        send.IsEnabled = !streamFailed && snapshot.Activity == InquiryActivity.Ready;
        settingsPanel?.SetTurnReady(!streamFailed && snapshot.Activity == InquiryActivity.Ready);
        var openedRecords = OpenedRecordLinks.FromSnapshot(snapshot);
        conversation.Children.Clear();
        citationLinks.Clear();
        foreach (var line in snapshot.Transcript)
        {
            if (EditorialResponsePresentation.RepresentedByProjection(line, snapshot.EditorialTurn))
                continue;
            if (line.RecordSearch is { } report)
            {
                conversation.Children.Add(new TextBlock { Text = "Record search", FontWeight = FontWeight.Bold });
                if (report.Status != RecordSearchStatus.Success)
                    conversation.Children.Add(new TextBlock { Text = report.Status switch
                    {
                        RecordSearchStatus.InvalidQuery => "Invalid scour query.",
                        RecordSearchStatus.Unavailable => "Records are unavailable.",
                        _ => "Record search could not complete."
                    } });
                else if (report.Rows.IsEmpty)
                    conversation.Children.Add(new TextBlock { Text = "No matching records." });
                for (var i = 0; i < report.Rows.Length; i++)
                {
                    var number = i + 1;
                    var row = report.Rows[i];
                    var content = $"{number}. " + string.Join(" | ", row.Cells.Select(c => $"{c.Column}: {c.Value}")) +
                        (row.Locked ? " [encrypted]" : "");
                    var active = send.IsEnabled && report.MenuId is not null && snapshot.RecordSearch?.MenuId == report.MenuId;
                    if (report.MenuId is { } menuId &&
                        openedRecords.TryGetValue(new RecordSelectionReference(menuId, number), out var openedBody))
                    {
                        var button = new Button { Content = content + "  [OPENED]", Foreground = Ink, Background = theme.Button };
                        button.Click += (_, _) => ShowDocument(openedBody);
                        conversation.Children.Add(button);
                    }
                    else if (active && report.MenuId is { } id)
                    {
                        var button = new Button { Content = content, Foreground = Ink, Background = theme.Button };
                        button.Click += async (_, _) => await Select(() => session.SelectRecordAsync(id, number));
                        conversation.Children.Add(button);
                    }
                    else conversation.Children.Add(new TextBlock { Text = content, TextWrapping = TextWrapping.Wrap });
                }
                if (report.More) conversation.Children.Add(new TextBlock { Text = "More results omitted." });
                if (report.UnsafeMetadataOmitted) conversation.Children.Add(new TextBlock { Text = "Unsafe metadata omitted." });
                continue;
            }
            if (line.ResponseId == HandoffResponseId.Record && !line.IsError && line.Status == InquiryResponseStatus.Accepted)
            {
                var body = line.Text;
                if (line.RecordSelection is null)
                {
                    var openDocument = new Button { Content = "RECORD OPENED  /  VIEW DOCUMENT", Foreground = Ink, Background = theme.Button };
                    openDocument.Click += (_, _) => ShowDocument(body);
                    conversation.Children.Add(openDocument);
                }
                else
                    conversation.Children.Add(new TextBlock { Text = "Record opened. Select its result above to view it again.", Foreground = Muted, TextWrapping = TextWrapping.Wrap });
                if (lastOpenedRecordTurn is null || line.TurnId > lastOpenedRecordTurn)
                {
                    lastOpenedRecordTurn = line.TurnId;
                    ShowDocument(body);
                }
                continue;
            }
            if (line.ResponseId is null)
            {
                conversation.Children.Add(new SelectableTextBlock { Text = $"> {line.Text}", TextWrapping = TextWrapping.Wrap, Foreground = Ink });
                continue;
            }
            var label = EditorialResponsePresentation.TranscriptLabel(line.ResponseId.Value, line.Status, line.IsError, line.EditorialOrigin);
            conversation.Children.Add(new TextBlock { Text = label, FontWeight = FontWeight.Bold,
                Foreground = line.Status == InquiryResponseStatus.Provisional ? theme.Provisional :
                    line.IsError || line.Status is InquiryResponseStatus.Rejected or InquiryResponseStatus.Interrupted ? theme.Error : Accent });
            conversation.Children.Add(new SelectableTextBlock { Text = line.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(18, 0, 0, 0) });
            if (line.Status == InquiryResponseStatus.Accepted && !line.IsError &&
                !line.EditorialCitations.IsDefaultOrEmpty)
                AddCitations(line.EditorialCitations);
            else if (EditorialResponsePresentation.TranscriptCitations(line, snapshot.EditorialTurn) is { } historicalCitations)
                conversation.Children.Add(new TextBlock { Text = historicalCitations, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(18, 0, 0, 0) });
        }
        AppendBootUpdates(snapshot);
        trace.Children.Clear();
        foreach (var item in snapshot.Stages)
            trace.Children.Add(new TextBlock { Text = $"Turn {item.TurnId}: {item.Stage}" });
        foreach (var item in snapshot.Trace)
            trace.Children.Add(new TextBlock { Text = $"Turn {item.TurnId}: oracle fallback ({item.Reason})" });
        foreach (var item in snapshot.Diagnostics)
            trace.Children.Add(new TextBlock { Text = $"Turn {item.TurnId}: {item.Kind}" });
        revealBlocks.Clear();
        revealOrder.Clear();
        var currentReveals = new HashSet<(long Turn, EditorialResponseMode Mode)>();
        if (snapshot.EditorialTurn is { } editorialTurn)
        {
            foreach (var response in editorialTurn.Responses.OrderBy(response =>
                         EditorialResponsePresentation.RevealOrder(response.Mode)))
            {
                var key = (editorialTurn.Turn, response.Mode);
                currentReveals.Add(key);
                revealOrder.Add(key);
                if (!reveals.TryGetValue(key, out var reveal))
                    reveals[key] = reveal = new TerminalReveal();
                if (response.Status == EditorialTurnResponseStatus.Accepted)
                    reveal.Accept(response.Text, initial || editorialTurn.IsStaticOpening);
                else
                    reveal.Update(response.Text, initial || response.Status != EditorialTurnResponseStatus.Provisional);
                conversation.Children.Add(new TextBlock
                {
                    Text = EditorialResponsePresentation.Label(response.Mode, response.Status, response.Origin),
                    FontWeight = FontWeight.Bold,
                    Foreground = EditorialResponsePresentation.StatusBrush(response.Status, theme)
                });
                var responseBlock = new SelectableTextBlock { Text = reveal.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(18, 0, 0, 0) };
                revealBlocks[key] = responseBlock;
                conversation.Children.Add(responseBlock);
                if (response.Status == EditorialTurnResponseStatus.Accepted && !response.EditorialCitations.IsDefaultOrEmpty)
                    AddCitations(response.EditorialCitations);
                else if (EditorialResponsePresentation.ResponseCitations(response) is { } citations)
                    conversation.Children.Add(new TextBlock { Text = citations, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(18, 0, 0, 0) });
            }
            EditorialCapabilityStatus? capability = null;
            try { capability = (session as IEditorialInquirySession)?.EditorialAvailability; }
            catch { /* Unknown capability must not be presented as permission to retry. */ }
            if (EditorialFailurePresentation.Message(editorialTurn, capability) is { } failure)
                conversation.Children.Add(new TextBlock { Text = failure, Foreground = theme.Error,
                    TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.Bold });
        }
        foreach (var key in reveals.Keys.Where(key => !currentReveals.Contains(key)).ToArray())
            reveals.Remove(key);
        if (NextReveal() is { } nextReveal)
        {
            revealAnimation.Interval = nextReveal.Interval;
            revealAnimation.Start();
        }
        else revealAnimation.Stop();
        if (followTranscript)
            Dispatcher.UIThread.Post(() => transcriptScroll.ScrollToEnd());
        if (followState)
            Dispatcher.UIThread.Post(() => stateScroll.ScrollToEnd());
        var firstOffer = snapshot.EditorialTurn is { OracleOffers.IsDefaultOrEmpty: false } turnWithOffers
            ? turnWithOffers.OracleOffers[0].Id : (EditorialOfferId?)null;
        if (displayedFirstEditorialOffer != firstOffer)
        {
            displayedFirstEditorialOffer = firstOffer;
            offerStatus.Text = "";
        }
        UpdateOracleLinks();
        AppliedRevision = snapshot.Revision;
    }

    private void AdvanceReveal()
    {
        var follow = transcriptScroll.Extent.Height <= transcriptScroll.Viewport.Height ||
            transcriptScroll.Offset.Y + transcriptScroll.Viewport.Height >= transcriptScroll.Extent.Height - 24;
        var index = NextRevealIndex();
        if (index >= 0)
        {
            var key = revealOrder[index];
            var reveal = reveals[key];
            reveal.Advance();
            if (revealBlocks.TryGetValue(key, out var block)) block.Text = reveal.Text;
        }
        if (NextReveal() is not { } nextReveal) revealAnimation.Stop();
        else revealAnimation.Interval = nextReveal.Interval;
        if (follow) Dispatcher.UIThread.Post(() => transcriptScroll.ScrollToEnd());
    }

    private int NextRevealIndex() =>
        TerminalReveal.NextPendingIndex(revealOrder.Select(key => reveals[key]).ToArray());

    private TerminalReveal? NextReveal()
    {
        var index = NextRevealIndex();
        return index < 0 ? null : reveals[revealOrder[index]];
    }

    private void AppendBootUpdates(InquirySnapshot snapshot)
    {
        var latestTurnId = snapshot.Transcript.IsEmpty ? 0 : snapshot.Transcript[^1].TurnId;
        if (snapshot.EditorialTurn is { } turn &&
            (snapshot.Activity == InquiryActivity.EditorialTurn || latestTurnId <= turn.Turn))
        {

            foreach (var stage in turn.Stages)
            {
                if (stage.Status == EditorialTurnStageStatus.Pending) continue;
                if (stage.Status == EditorialTurnStageStatus.Skipped)
                {
                    var skippedKey = (turn.Turn, stage.Stage);
                    if (editorialStageStates.Remove(skippedKey, out var skipped))
                    {
                        bootLog.Children.Remove(skipped.Line);
                        if (animatedStateLine == skipped.Line)
                        {
                            animatedStateLine = null;
                            stateAnimation.Stop();
                        }
                    }
                    continue;
                }
                var state = $"{stage.Status}|{stage.Reason}";
                var key = (turn.Turn, stage.Stage);
                if (editorialStageStates.TryGetValue(key, out var prior) && prior.State == state) continue;
                var text = StageLine(stage);
                if (editorialStageStates.TryGetValue(key, out prior))
                {
                    prior.Line.Text = stage.Status == EditorialTurnStageStatus.Running
                        ? $"{spinnerFrames[spinnerFrame]}  {text}"
                        : $"•  {text}";
                    prior.Line.Foreground = StageBrush(stage.Status, stage.Stage, stage.Reason);
                    prior.Line.FontWeight = stage.Status == EditorialTurnStageStatus.Running ? FontWeight.Bold : FontWeight.Normal;
                    editorialStageStates[key] = (state, prior.Line);
                    if (stage.Status == EditorialTurnStageStatus.Running)
                    {
                        animatedStateLine = prior.Line;
                        animatedStateText = text;
                        if (!stateAnimation.IsEnabled) stateAnimation.Start();
                    }
                    else if (animatedStateLine == prior.Line)
                    {
                        animatedStateLine = null;
                        stateAnimation.Stop();
                    }
                }
                else
                {
                    var line = new TextBlock
                    {
                        Text = stage.Status == EditorialTurnStageStatus.Running
                            ? $"{spinnerFrames[spinnerFrame]}  {text}" : $"•  {text}",
                        Foreground = StageBrush(stage.Status, stage.Stage, stage.Reason),
                        FontWeight = stage.Status == EditorialTurnStageStatus.Running ? FontWeight.Bold : FontWeight.Normal,
                        TextWrapping = TextWrapping.Wrap
                    };
                    bootLog.Children.Add(line);
                    editorialStageStates[key] = (state, line);
                    if (stage.Status == EditorialTurnStageStatus.Running)
                    {
                        animatedStateLine = line;
                        animatedStateText = text;
                        if (!stateAnimation.IsEnabled) stateAnimation.Start();
                    }
                }
            }
            if (snapshot.Activity == InquiryActivity.Ready && turn.Status != EditorialTurnStatus.Running &&
                readyEditorialTurns.Add(turn.Turn))
            {
                AppendBootLine("READY", Muted);
                lastBootActivity = InquiryActivity.Ready;
            }
            return;
        }

        if (lastBootActivity is null && snapshot.Activity == InquiryActivity.Ready)
        {
            lastBootActivity = InquiryActivity.Ready;
            return;
        }
        if (lastBootActivity == snapshot.Activity) return;
        lastBootActivity = snapshot.Activity;
        if (snapshot.Activity == InquiryActivity.Ready)
            AppendBootLine("READY", Muted);
        else
            AppendBootLine(snapshot.Activity.ToString().ToUpperInvariant(), Accent, true);
    }

    private TextBlock AppendBootLine(string text, IBrush color, bool animate = false)
    {
        TextBlock line;
        if (animate)
        {
            animatedStateText = text;
            line = new TextBlock { Text = $"{spinnerFrames[spinnerFrame]}  {text}", Foreground = color, FontWeight = FontWeight.Bold };
            animatedStateLine = line;
            bootLog.Children.Add(line);
            if (!stateAnimation.IsEnabled) stateAnimation.Start();
            return line;
        }

        animatedStateLine = null;
        stateAnimation.Stop();
        line = new TextBlock { Text = $"•  {text}", Foreground = color, TextWrapping = TextWrapping.Wrap };
        bootLog.Children.Add(line);
        return line;
    }

    public static string StageLine(EditorialTurnStageOutcome stage)
    {
        var label = stage.Stage switch
        {
            EditorialTurnStage.Scry => "SCRYING",
            _ => stage.Stage.ToString().ToUpperInvariant()
        };
        var outcome = stage.Status switch
        {
            EditorialTurnStageStatus.Running => "",
            EditorialTurnStageStatus.Succeeded => stage.Reason switch
            {
                "no_offers" => "No fresh results",
                "no_adjacent_candidates" => "No adjacent results",
                "empty_selection" => "No selection",
                "insufficient_interpretable" => "Triggered by insufficient interpretation",
                "hypothetical_preference" => "Triggered by hypothetical preference",
                "follow_up_preference" => "Triggered by follow-up preference",
                "answer_validated" when stage.Stage == EditorialTurnStage.Scry => "Accepted (sufficiency not exposed)",
                _ => "Successful"
            },
            EditorialTurnStageStatus.Skipped => $"Skipped — {ExplainEditorialSkip(stage.Reason)}",
            EditorialTurnStageStatus.Failed => stage.Reason switch
            {
                "provider_failure" => "Failed — Provider request failed.",
                "invalid_proposal" => "Failed — Response or request validation failed.",
                _ => "Failed — Reason unavailable."
            },
            EditorialTurnStageStatus.Cancelled => "Cancelled",
            _ => "Pending"
        };
        return $"{label}...{outcome}";
    }

    public static bool ShowTerminalBusy(InquiryActivity activity, bool streamFailed) =>
        !streamFailed && activity != InquiryActivity.Ready;

    private IBrush StageBrush(EditorialTurnStageStatus stageStatus, EditorialTurnStage? stage = null, string? reason = null)
    {
        if (stageStatus == EditorialTurnStageStatus.Succeeded &&
            (reason == "no_offers" || reason == "no_adjacent_candidates" || reason == "empty_selection"))
            return theme.Error;
        if (stageStatus == EditorialTurnStageStatus.Succeeded && stage == EditorialTurnStage.Scry)
            return theme.Provisional;
        return stageStatus switch
        {
            EditorialTurnStageStatus.Succeeded => Brush.Parse("#78D6A0"),
            EditorialTurnStageStatus.Failed => theme.Error,
            EditorialTurnStageStatus.Skipped => theme.Provisional,
            EditorialTurnStageStatus.Cancelled or EditorialTurnStageStatus.Pending => Muted,
            _ => theme.Accent
        };
    }

    private static string ExplainEditorialSkip(string reason) => reason switch
    {
        "no_offers" => "No material was available to this stage, so it was skipped.",
        "no_fitting_offers" => "The matching material did not fit the available context, so this stage was skipped.",
        "empty_selection" => "No material was selected, so this stage was skipped.",
        "no_selected_evidence" => "There was no selected evidence to work from, so this stage was skipped.",
        "requires_accepted_sufficient_scry" => "This stage requires an accepted, sufficient Scry result, which is not available.",
        "eligible_connectivity_below_threshold" => "There was not enough eligible connected material to continue.",
        "eligible_bodies_do_not_fit" => "The eligible material could not fit in the available context.",
        "no_direct_research" => "There was no direct research to work from, so this stage was skipped.",
        "no_fitting_direct_research" => "The direct research did not fit the available context, so this stage was skipped.",
        "no_research_graph" => "There was no research graph to use, so this stage was skipped.",
        "no_positive_speculation_signal" => "The research did not meet the current criteria for speculation.",
        "upstream_failure" => "An earlier stage failed, so this stage was not run.",
        "recovery_required" => "Recovery is required before this stage can run.",
        _ => "This stage was skipped because its requirements were not met."
    };

    private void ApplyTheme()
    {
        Background = theme.Background; Foreground = theme.Text; FontFamily = theme.Font;
        menuButton.Background = InterfaceThemes.Player[1].Button;
        menuButton.Foreground = InterfaceThemes.Player[1].Text;
        offlineWarning.Foreground = theme.Error;
        UpdatePanelMinimums();
        showDebug.Foreground = theme.Text;
        terminalSurface.Background = inputSurface.Background = theme.Terminal; stateSurface.Background = theme.State;
        terminalSplitter.Background = topSplitter.Background = stateScryerSplitter.Background =
            asterismEchoSplitter.Background = theme.Muted;
        terminalInput.Background = theme.Terminal; terminalInput.BorderBrush = theme.Terminal;
        terminalInput.Foreground = theme.Text; terminalPlaceholder.Foreground = theme.Muted;
        terminalCursor.Foreground = theme.Accent;
        terminalBusy.Foreground = theme.Accent;
        terminalCursor.FontFamily = theme.Font;
        terminalInput.CaretBrush = Brushes.Transparent;
        terminalInput.CaretBrush = theme.Accent; terminalPrompt.Foreground = theme.Accent;
        heading.Foreground = terminalHeading.Foreground = inputHeading.Foreground = stateHeading.Foreground = documentHeading.Foreground = theme.Accent;
        turnHeading.Foreground = documentSubtitle.Foreground = theme.Muted;
        offerStatus.Foreground = theme.Muted;
        documentPanel.Background = theme.Document; documentPanel.BorderBrush = theme.Accent;
        metricsPanel.Background = theme.Document; metricsPanel.BorderBrush = theme.Accent;
        metricsClose.Foreground = metricsRefresh.Foreground = theme.Text;
        metricsClose.Background = metricsRefresh.Background = theme.Button;
        closeDocument.Foreground = theme.Text; closeDocument.Background = theme.Button;
        researchView?.ApplyTheme(theme);
    }

    private void UpdatePanelMinimums()
    {
        var typeface = new Typeface(theme.Font);
        double Width(string text, double size) => new FormattedText(text, CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, typeface, size, theme.Text).WidthIncludingTrailingWhitespace;
        double Height(string text, double size) => new FormattedText(text, CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, typeface, size, theme.Text).Height;
        var widest = Enumerable.Range(32, 95).Max(c => Width(((char)c).ToString(), transcriptScroll.FontSize));
        leftPanelColumn.MinWidth = PanelMinimums.ScryerWidth(widest, 18, 4, 18, 8);
        statePanelRow.MinHeight = PanelMinimums.StateHeight(
            Height("Ag", stateScroll.FontSize), Height("STATE", stateHeading.FontSize));
        inputPanelRow.MinHeight = PanelMinimums.InputHeight(
            Height("INPUT", inputHeading.FontSize), Height(terminalBusy.Text ?? "", terminalBusy.FontSize));
        MinWidth = Math.Max(700, leftPanelColumn.MinWidth + 100 + 12 + 48);
        MinHeight = Math.Max(450, statePanelRow.MinHeight + inputPanelRow.MinHeight + 80 + 24 + 150);
    }

    private void UpdateProviderLabel()
    {
        if (session is not IProviderSettingsSession providerSession)
        {
            EditorialCapabilityStatus? capability = null;
            try { capability = (session as IEditorialInquirySession)?.EditorialAvailability; }
            catch { /* An unreadable capability is unknown, not proof of offline state. */ }
            offlineWarning.Text = ProviderMenuPresentation.OfflineWarningWithoutSettings(capability);
            offlineWarning.IsVisible = offlineWarning.Text is not null;
            return;
        }
        try
        {
            var snapshot = providerSession.ProviderSettings.Snapshot();
            providerSettings.Content = $"Provider settings — {ProviderMenuPresentation.ActiveName(snapshot)}";
            offlineWarning.Text = ProviderMenuPresentation.OfflineWarning(snapshot);
            offlineWarning.IsVisible = offlineWarning.Text is not null;
        }
        catch
        {
            providerSettings.Content = "Provider settings — unavailable";
            offlineWarning.Text = "Warning: Provider status unavailable.";
            offlineWarning.IsVisible = true;
        }
    }

    public static string ApplicationVersionHeading(string? version) =>
        string.IsNullOrWhiteSpace(version) ? "SCRYER / VERSION UNAVAILABLE" : $"SCRYER / {version.Trim()}";

    private void UpdateEditorialInputState()
    {
        var enabled = !streamFailed &&
            session is IEditorialInquirySession;
        if (enabled && latestSnapshot?.Activity == InquiryActivity.Ready &&
            session is IEditorialInquirySession editorial)
        {
            try { enabled = editorial.EditorialAvailability == EditorialCapabilityStatus.Available; }
            catch { enabled = false; }
        }
        terminalInput.IsEnabled = enabled;
        terminalInput.Opacity = enabled ? 1.0 : 0.65;
        UpdateOracleLinks();
    }

    private void UpdateOracleLinks()
    {
        var capability = EditorialCapabilityStatus.Unavailable;
        if (!streamFailed && !editorialSubmitting && latestSnapshot?.Activity == InquiryActivity.Ready)
        {
            try
            {
                if (session is IEditorialInquirySession editorial)
                    capability = editorial.EditorialAvailability;
            }
            catch { }
        }
        var enabled = EditorialResponsePresentation.OracleOffersEnabled(streamFailed, editorialSubmitting,
            latestSnapshot?.Activity, capability);
        researchView?.SetActionsEnabled(enabled);
        foreach (var link in citationLinks)
        {
            link.IsEnabled = enabled;
            link.Opacity = enabled ? 1.0 : 0.6;
        }
    }

    private void AddCitations(System.Collections.Immutable.ImmutableArray<EditorialCitation> citations)
    {
        var panel = new WrapPanel { Margin = new Thickness(18, 0, 0, 0) };
        panel.Children.Add(new TextBlock { Text = "Citations: ", Foreground = Muted,
            VerticalAlignment = VerticalAlignment.Center });
        foreach (var group in EditorialResponsePresentation.CitationGroups(citations))
        {
            panel.Children.Add(new TextBlock { Text = "| ", Foreground = Muted,
                VerticalAlignment = VerticalAlignment.Center });
            if (group.ArticleTitle is null)
            {
                var citation = group.Citations[0];
                panel.Children.Add(new TextBlock { Text = $"[{citation.Label}]", Foreground = Muted,
                    Margin = new Thickness(2, 3), VerticalAlignment = VerticalAlignment.Center });
                continue;
            }
            panel.Children.Add(new TextBlock { Text = $"{group.ArticleTitle}: ", Foreground = Muted,
                VerticalAlignment = VerticalAlignment.Center });
            foreach (var citation in group.Citations)
            {
                var link = EditorialResponsePresentation.CitationLink(citation, citation.SubsectionTitle!, theme, false,
                    question => SubmitEditorialTurn(question));
                citationLinks.Add(link);
                panel.Children.Add(link);
            }
        }
        panel.Children.Add(new TextBlock { Text = "|", Foreground = Muted,
            VerticalAlignment = VerticalAlignment.Center });
        conversation.Children.Add(panel);
    }

    private void UpdateTerminalCursor()
    {
        terminalPlaceholder.IsVisible = string.IsNullOrEmpty(terminalInput.Text) && !terminalInput.IsFocused;
        if (!terminalInput.IsFocused)
        {
            terminalCursor.IsVisible = false;
            return;
        }
        var text = terminalInput.Text ?? "";
        var index = Math.Clamp(terminalInput.CaretIndex, 0, text.Length);
        var prefix = text[..index];
        var typeface = new Typeface(theme.Font);
        var measured = new FormattedText(prefix, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            typeface, terminalInput.FontSize, theme.Text);
        var lineMetrics = new FormattedText("M", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            typeface, terminalInput.FontSize, theme.Text);
        Canvas.SetLeft(terminalCursor, measured.WidthIncludingTrailingWhitespace);
        terminalCursor.Height = lineMetrics.Height;
        Canvas.SetTop(terminalCursor, Math.Max(0, (terminalInput.Height - lineMetrics.Height) / 2));
        terminalCursor.FontSize = terminalInput.FontSize;
        cursorOn = true;
        terminalCursor.IsVisible = true;
    }

    private void ShowDocument(string body)
    {
        documentBody.Text = body;
        documentPanel.IsVisible = true;
    }

    private void RefreshMetrics()
    {
        EditorialMetricsSnapshot? snapshot = null;
        var supported = session is IEditorialMetricsSession;
        try { if (session is IEditorialMetricsSession metrics) snapshot = metrics.EditorialMetrics; }
        catch { /* A report failure must not affect the session. */ }
        var inProgress = editorialSubmitting || latestSnapshot?.Activity == InquiryActivity.EditorialTurn;
        metricsContent.Children.Clear();
        var report = EditorialMetricsPresentation.Build(snapshot, supported, inProgress);
        foreach (var line in report.Introduction)
            metricsContent.Children.Add(new SelectableTextBlock { Text = line, Foreground = Ink, TextWrapping = TextWrapping.Wrap });
        if (report.TurnHistory.Count > 0)
        {
            if (snapshot is not null)
            {
                var detail = new StackPanel { Spacing = 4 };
                void RenderDetail()
                {
                    detail.Children.Clear();
                    var lines = selectedMetricPoint is { } selected
                        ? EditorialStageDetail.Lines(snapshot, selected.Turn, selected.Stage)
                        : ["Select a chart point or a value in Stage values (text) to inspect it."];
                    foreach (var line in lines)
                        detail.Children.Add(new SelectableTextBlock { Text = line, Foreground = Ink, TextWrapping = TextWrapping.Wrap });
                }
                metricsContent.Children.Add(EditorialStageChart.Create(snapshot.RecentTurns, Ink, chartStages,
                    (turn, stage) => { selectedMetricPoint = (turn, stage); RenderDetail(); }));
                RenderDetail();
                metricsContent.Children.Add(new Border { BorderBrush = Accent, BorderThickness = new Thickness(1),
                    Padding = new Thickness(10), Child = detail });
            }
            var totalChart = new StackPanel { Spacing = 6 };
            totalChart.Children.Add(new TextBlock
            {
                Text = "TURN DURATION / RECENT ENDED TURNS",
                Foreground = Ink, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 8, 0, 0)
            });
            totalChart.Children.Add(new TextBlock
            {
                Text = "Bars start at zero; height is relative to the longest shown. Duration is runner time, not screen rendering. Incomplete turns are labeled.",
                Foreground = Ink, TextWrapping = TextWrapping.Wrap
            });
            var chart = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach (var point in report.TurnHistory)
            {
                var barArea = new Grid { Height = 120 };
                var bar = new Border
                {
                    Width = 38, Height = 120 * point.RelativeHeight,
                    Background = point.IsComplete ? Accent : Muted,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                barArea.Children.Add(bar);
                var column = new StackPanel { Width = 84, Spacing = 3 };
                column.Children.Add(new TextBlock { Text = point.DurationLabel, Foreground = Ink, HorizontalAlignment = HorizontalAlignment.Center });
                column.Children.Add(barArea);
                column.Children.Add(new TextBlock { Text = $"Turn {point.Turn}", Foreground = Ink, HorizontalAlignment = HorizontalAlignment.Center });
                column.Children.Add(new TextBlock { Text = point.Outcome, Foreground = Ink, HorizontalAlignment = HorizontalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center });
                chart.Children.Add(column);
            }
            totalChart.Children.Add(new ScrollViewer { Content = chart,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled });
            metricsContent.Children.Add(new Expander { Header = "Total turn duration", Content = totalChart });
        }
        if (report.Rows.Count > 0)
        {
            var table = new Grid { ColumnDefinitions = new ColumnDefinitions("110,100,120,120,140,210"), MinWidth = 800 };
            void AddCell(string text, int row, int column, bool heading = false)
            {
                var cell = new SelectableTextBlock { Text = text, Foreground = Ink, TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(4, 5), FontWeight = heading ? FontWeight.Bold : FontWeight.Normal };
                Grid.SetRow(cell, row); Grid.SetColumn(cell, column); table.Children.Add(cell);
            }
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var headers = new[] { "STAGE", "STATUS", "STAGE TIME", "CALL TIME", "FIRST FRAGMENT", "TOKENS IN / OUT" };
            for (var c = 0; c < headers.Length; c++) AddCell(headers[c], 0, c, true);
            for (var i = 0; i < report.Rows.Count; i++)
            {
                table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                var item = report.Rows[i];
                var values = new[] { item.Stage, item.Status, item.StageTime, item.CallTime, item.FirstFragment, item.Tokens };
                for (var c = 0; c < values.Length; c++) AddCell(values[c], i + 1, c);
            }
            metricsContent.Children.Add(table);
        }
        if (report.Details.Count > 0)
        {
            var content = new StackPanel { Spacing = 4 };
            foreach (var line in report.Details)
                content.Children.Add(new SelectableTextBlock { Text = line, Foreground = Ink, TextWrapping = TextWrapping.Wrap });
            metricsContent.Children.Add(new Expander { Header = "Recent turns and call details", Content = content });
        }
    }

    private async Task Select(Func<Task<bool>> operation)
    {
        try
        {
            if (!await operation()) status.Text = "Choice expired or the session is busy.";
        }
        catch (Exception) { status.Text = "Action failed; see session state. No automatic retry."; }
    }
}


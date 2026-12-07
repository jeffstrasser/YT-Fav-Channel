using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace CnbcTv;

public partial class MainWindow : Window
{
    private readonly AppSettings settings;
    private readonly MutePolicy mute;
    private readonly DispatcherTimer hideTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer detectorTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer liveTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly List<DetectorSlot> detectors;
    private DateTime liveDeadline;
    private bool liveReading, closing, applyingMute, initialized, awaitingPlay;
    private string? activeChannelPage;
    private string? resolvedWatch;
    private string? error;
    private string? notice;
    private string? muteFailure;
    private string? configurationError;
    private bool settingFavorite;
    private string StartupChannelName => settings.ConfirmedChannelName
        ?? (settings.ChannelPage == AppSettings.DefaultChannelPage ? "CNBC" : "favorite channel");

    public MainWindow()
    {
        InitializeComponent();
        InitializeStatusBar();
        try
        {
            settings = SettingsStore.Load();
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            settings = new AppSettings { UserMuted = true };
            configurationError = $"Settings could not be loaded: {exception.Message}. Safe defaults are muted.";
        }

        Title = settings.WindowTitle;
        mute = new(settings.UserMuted);
        var teams = new TeamsActivityDetector();
        var zoom = new CallActivityDetector();
        detectors =
        [
            new("Teams", teams.Inspect, teams.Unavailable),
            new("Zoom", zoom.InspectZoomDesktop, zoom.Unavailable)
        ];
        Topmost = settings.AlwaysOnTop;
        PinButton.IsChecked = Topmost;
        hideTimer.Tick += OnHideControls;
        detectorTimer.Tick += OnDetectorTick;
        liveTimer.Tick += OnLiveTick;
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); SaveSettings(); };
        RenderStatus();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WindowMessage);
        if (settings.Bounds is not { } bounds)
        {
            return;
        }

        try
        {
            WindowPlacement.Restore(this, bounds);
        }
        catch (Exception exception) when (exception is Win32Exception or COMException or ArgumentException)
        {
            error = $"Window placement could not be restored: {exception.Message}";
            RenderStatus();
        }
    }

    private IntPtr WindowMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x007E)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (!closing && WindowState == WindowState.Normal)
                {
                    try { WindowPlacement.Restore(this, WindowPlacement.Capture(this)); }
                    catch (Exception exception) when (exception is Win32Exception or COMException or ArgumentException)
                    {
                        error = $"Display change could not be handled: {exception.Message}";
                        RenderStatus();
                    }
                }
            });
        }
        return IntPtr.Zero;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        StartUpdateChecks();
        detectorTimer.Start();
        OnDetectorTick(sender, e);
        ShowControls();
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(
                userDataFolder: Path.Combine(SettingsStore.DirectoryPath, "WebView2Probe"));
            await Player.EnsureCoreWebView2Async(environment);
            if (closing) return;
            var core = Player.CoreWebView2
                ?? throw new InvalidOperationException("WebView2 initialized without a browser instance.");
            core.IsMuted = mute.EffectiveMuted;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.IsMutedChanged += (_, _) => ApplyMute();
            core.NavigationCompleted += OnNavigationCompleted;
            core.ProcessFailed += (_, args) =>
            {
                error = $"Browser process failed ({args.ProcessFailedKind}); mute cannot be confirmed. Restart Favorite TV.";
                ApplyMute();
            };
            core.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                notice = "A site popup was blocked. Sign in through the YouTube TV page; no embedded-login workaround is provided.";
                RenderStatus();
            };
            core.PermissionRequested += (_, args) =>
            {
                if (args.PermissionKind is CoreWebView2PermissionKind.Camera or CoreWebView2PermissionKind.Microphone)
                    args.State = CoreWebView2PermissionState.Deny;
            };
            core.WebMessageReceived += OnWebMessage;
            await core.AddScriptToExecuteOnDocumentCreatedAsync(InteractionScript);
            if (closing) return;
            initialized = true;
            SetFavoriteMenu.IsEnabled = true;
            ReloadLive();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            if (closing) return;
            error = "Microsoft Edge WebView2 Runtime is missing. Install it, then restart Favorite TV.";
            RenderStatus();
            ShowMissingWebView2Prompt();
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException or COMException or InvalidOperationException or ArgumentException)
        {
            error = $"TV browser initialization failed: {exception.Message}";
            RenderStatus();
        }
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!e.IsSuccess)
        {
            error = $"TV navigation failed: {e.WebErrorStatus} (HTTP {e.HttpStatusCode}).";
            ApplyMute();
            return;
        }

        if (Player.Source is { } source && source.Host == "tv.youtube.com"
            && source.AbsolutePath.StartsWith("/watch/", StringComparison.Ordinal))
        {
            ApplyMute();
        }
        else if (Player.Source?.Host != "tv.youtube.com")
        {
            notice = "YouTube TV sign-in is required. Sign in yourself; call detection remains best-effort.";
            RenderStatus();
        }
    }

    private void ReloadLive()
    {
        if (!initialized) return;
        error = null;
        activeChannelPage = settings.ChannelPage;
        resolvedWatch = null;
        awaitingPlay = false;
        ApplyMute();
        notice = $"Opening {StartupChannelName}'s current live program...";
        liveDeadline = DateTime.UtcNow.AddSeconds(30);
        liveTimer.Start();
        Player.CoreWebView2.Navigate(activeChannelPage);
    }

    private async void OnLiveTick(object? sender, EventArgs e)
    {
        if (liveReading || Player.CoreWebView2 is not { } core) return;
        if (!awaitingPlay && DateTime.UtcNow >= liveDeadline)
        {
            liveTimer.Stop();
            error = resolvedWatch is null
                ? $"{StartupChannelName} live link was not found. No alternate stream was substituted."
                : $"Live {StartupChannelName} opened but playback did not start. Use YouTube TV's Play button.";
            RenderStatus();
            return;
        }

        var path = Player.Source?.GetLeftPart(UriPartial.Path);
        var onChannel = activeChannelPage is not null && path == activeChannelPage;
        var onWatch = resolvedWatch is not null && path == resolvedWatch;
        if (!onChannel && !onWatch) return;
        liveReading = true;
        try
        {
            var result = await core.ExecuteScriptAsync(onChannel ? LiveLinkScript : PlayScript);
            if (closing || !liveTimer.IsEnabled) return;
            if (onChannel)
            {
                var links = JsonSerializer.Deserialize<string[]>(result);
                if (links is not { Length: 1 } || !Uri.TryCreate(links[0], UriKind.Absolute, out var target)
                    || target.Scheme != Uri.UriSchemeHttps || target.Host != "tv.youtube.com"
                    || target.Port != 443 || target.UserInfo.Length > 0
                    || !target.AbsolutePath.StartsWith("/watch/", StringComparison.Ordinal)
                    || target.AbsoluteUri.Length > 2048 || Player.Source?.GetLeftPart(UriPartial.Path) != activeChannelPage)
                    return;
                resolvedWatch = target.GetLeftPart(UriPartial.Path);
                core.Navigate(target.AbsoluteUri);
            }
            else
            {
                if (Player.Source?.GetLeftPart(UriPartial.Path) != resolvedWatch) return;
                var playback = JsonSerializer.Deserialize<string>(result);
                if (playback == "playing")
                {
                    liveTimer.Stop();
                    awaitingPlay = false;
                    notice = null;
                    error = null;
                    RenderStatus();
                }
                else if (playback == "needs-click")
                {
                    awaitingPlay = true;
                    notice = $"Live {StartupChannelName} is ready. YouTube TV requires a Play click; autoplay restrictions are not bypassed.";
                    RenderStatus();
                }
                else if (playback?.StartsWith("failed:", StringComparison.Ordinal) == true)
                {
                    liveTimer.Stop();
                    error = $"Live player did not start ({playback[7..]}). Use YouTube TV's Play button.";
                    RenderStatus();
                }
            }
        }
        catch (Exception exception) when (exception is COMException or InvalidOperationException or JsonException)
        {
            liveTimer.Stop();
            error = $"Live startup failed: {exception.Message}. Use the site's live channel selection.";
            RenderStatus();
        }
        finally { liveReading = false; }
    }

    private void OnDetectorTick(object? sender, EventArgs e)
    {
        if (closing) return;
        foreach (var detector in detectors)
        {
            if (detector.Scan is { } scan)
            {
                if (!scan.IsCompleted)
                {
                    if (DateTime.UtcNow - detector.Started > TimeSpan.FromSeconds(10))
                        detector.SetUnavailable($"{detector.Name} scan timed out; waiting for it to finish.");
                    continue;
                }

                try
                {
                    var snapshot = scan.GetAwaiter().GetResult();
                    if (DateTime.UtcNow - detector.Started <= TimeSpan.FromSeconds(10))
                        detector.Set(snapshot);
                    else
                        detector.SetUnavailable($"{detector.Name} scan completed too late; waiting for a fresh scan.");
                }
                catch (Exception exception)
                {
                    detector.SetUnavailable($"{detector.Name} scan failed: {exception.GetType().Name}.");
                }
                detector.Scan = null;
            }
            detector.Started = DateTime.UtcNow;
            detector.Scan = Task.Run(detector.Inspect);
        }
        mute.UpdateCalls(detectors[0].Snapshot.State, detectors[1].Snapshot.State);
        ApplyMute();
    }

    internal sealed class DetectorSlot(string name, Func<ActivitySnapshot> inspect, Func<string, ActivitySnapshot> unavailable)
    {
        public string Name { get; } = name;
        public Func<ActivitySnapshot> Inspect { get; } = inspect;
        public Task<ActivitySnapshot>? Scan { get; set; }
        public DateTime Started { get; set; }
        public ActivitySnapshot Snapshot { get; private set; } = new(ActivityState.Unknown, $"{name} detector is initializing.");
        public void Set(ActivitySnapshot snapshot) => Snapshot = snapshot;
        public void SetUnavailable(string detail) => Set(unavailable(detail));
    }

    private void ApplyMute()
    {
        if (applyingMute || closing) return;
        applyingMute = true;
        try
        {
            if (Player.CoreWebView2 is { } core)
            {
                core.IsMuted = mute.EffectiveMuted;
                muteFailure = core.IsMuted == mute.EffectiveMuted ? null : "Browser mute state did not match the requested state.";
            }
        }
        catch (Exception exception) when (exception is COMException or InvalidOperationException)
        {
            muteFailure = $"TV mute could not be applied: {exception.Message}. Protection is not confirmed.";
        }
        finally
        {
            applyingMute = false;
            RenderStatus();
        }
    }

    private void RenderStatus()
    {
        MuteButton.Content = muteFailure is not null ? "Mute failed"
            : mute.EffectiveMuted ? "Unmute" : "Mute";
        var reportedDetectors = detectors.Where(d => d.Snapshot.State != ActivityState.Inactive).ToArray();
        var reason = string.Join(" ", reportedDetectors.Select(d => d.Snapshot.State == ActivityState.Active
            ? $"{d.Name} call detected." : $"{d.Name} detection unavailable."));
        if (!reportedDetectors.Any(d => d.Snapshot.State == ActivityState.Active))
            reason = $"No Teams or Zoom calls detected. {reason}".TrimEnd();
        var details = string.Join(" ", reportedDetectors.Select(d => $"{d.Name}: {d.Snapshot.Detail}"));
        MuteButton.ToolTip = $"{details} Mute/unmute TV (Ctrl+Shift+M). Manual control is always available, including during calls. Call detection is best-effort and desktop-only.";
        AutomationProperties.SetName(MuteButton, MuteButton.Content.ToString());
        var favoriteWarning = settings.FavoriteChannelNameNeedsRefresh
            ? "The saved favorite name needs verification. Use Set current channel as favorite to refresh it; the startup channel is unchanged."
            : null;
        var messages = new[] { updateStatus, StatusText.SummarizeError(muteFailure), favoriteWarning,
            StatusText.SummarizeError(configurationError), StatusText.SummarizeError(error), reason, notice };
        var text = string.Join(" ", messages.Where(message => !string.IsNullOrWhiteSpace(message))).ReplaceLineEndings(" ");
        if (Status.Text != text)
        {
            Status.Text = text;
            RestartStatusScroll();
        }
        var fullDetails = new[] { updateError ?? updateStatus, muteFailure, configurationError, favoriteWarning, error, reason, notice, details };
        StatusBar.ToolTip = string.Join("\n", fullDetails.Where(message => !string.IsNullOrWhiteSpace(message)));
        RefreshStatusBarVisibility();
    }

    private void ShowControls()
    {
        RevealStrip.Visibility = Visibility.Collapsed;
        Controls.Visibility = Visibility.Visible;
        hideTimer.Stop();
        hideTimer.Start();
    }

    private void OnRevealStrip(object sender, MouseEventArgs e) { ShowControls(); ShowStatusBar(); }

    private void OnHideControls(object? sender, EventArgs e)
    {
        try
        {
            if (!Controls.IsMouseOver && !Controls.IsKeyboardFocusWithin
                && WindowState != WindowState.Maximized && !WindowPlacement.CoversWorkArea(this))
            {
                Controls.Visibility = Visibility.Collapsed;
                RevealStrip.Visibility = Visibility.Visible;
                hideTimer.Stop();
            }
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            hideTimer.Stop();
            configurationError = $"Window placement could not be checked: {exception.Message}";
            RenderStatus();
        }
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!Uri.TryCreate(e.Source, UriKind.Absolute, out var source)
            || source.Scheme != Uri.UriSchemeHttps || source.Host != "tv.youtube.com" || source.Port != 443)
            return;
        string message;
        try { message = e.TryGetWebMessageAsString(); }
        catch (ArgumentException) { return; }
        if (message == "pointer") { ShowControls(); ShowStatusBar(); }
        else if (message == "focus") { ShowControls(); MuteButton.Focus(); }
        else if (message == "mute") OnMute(this, new RoutedEventArgs());
        else if (message == "pin") TogglePin();
    }

    private void OnMute(object sender, RoutedEventArgs e)
    {
        ShowControls();
        mute.ToggleManual();
        notice = null;
        settings.UserMuted = mute.UserMuted;
        ApplyMute();
        ScheduleSave();
    }

    private void TogglePin()
    {
        Topmost = !Topmost;
        PinButton.IsChecked = Topmost;
        settings.AlwaysOnTop = Topmost;
        ShowControls();
        ScheduleSave();
    }
    private void OnPin(object sender, RoutedEventArgs e) => TogglePin();
    private void OnActivated(object? sender, EventArgs e) => ShowControls();
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F6) { ShowControls(); MuteButton.Focus(); e.Handled = true; }
        else if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            if (e.Key == Key.M) { OnMute(sender, e); e.Handled = true; }
            else if (e.Key == Key.P) { TogglePin(); e.Handled = true; }
        }
    }
    private void OnDragStrip(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        try
        {
            if (WindowState == WindowState.Maximized || WindowPlacement.CoversWorkArea(this))
                WindowPlacement.RestoreForDrag(this);
            DragMove();
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            error = $"Window could not be moved: {exception.Message}";
            RenderStatus();
        }
    }
    private void OnMenu(object sender, RoutedEventArgs e)
    {
        SetFavoriteMenu.IsEnabled = initialized && !settingFavorite;
        if (sender is Button { ContextMenu: { } menu } button) { menu.PlacementTarget = button; menu.IsOpen = true; }
    }
    private async void OnSetCurrentChannelAsFavorite(object sender, RoutedEventArgs e)
    {
        if (closing || settingFavorite) return;
        settingFavorite = true;
        SetFavoriteMenu.IsEnabled = false;
        try
        {
            var core = Player.CoreWebView2
                ?? throw new InvalidOperationException("The TV browser is not ready yet.");
            var source = new Uri(core.Source);
            var json = await core.ExecuteScriptAsync(FavoriteChannel.ReadScript);
            if (closing) return;
            if (core.Source != source.AbsoluteUri)
                throw new InvalidOperationException("The channel changed while it was being read. Try setting the favorite again.");
            FavoriteChannel? knownChannel = null;
            if (source.GetLeftPart(UriPartial.Path) == resolvedWatch && activeChannelPage == settings.ChannelPage
                && (settings.ConfirmedChannelName is not null || settings.ChannelPage == AppSettings.DefaultChannelPage))
                knownChannel = new(settings.ChannelPage, StartupChannelName);
            var channel = FavoriteChannel.Read(json, source, knownChannel);
            var previousPage = settings.ChannelPage;
            var previousName = settings.FavoriteChannelName;
            var previousNameVersion = settings.FavoriteChannelNameVersion;
            settings.SetFavoriteChannel(channel.Page, channel.Name);
            try { SettingsStore.Save(settings); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                settings.ChannelPage = previousPage;
                settings.FavoriteChannelName = previousName;
                settings.FavoriteChannelNameVersion = previousNameVersion;
                throw;
            }
            Title = settings.WindowTitle;
            liveTimer.Stop();
            activeChannelPage = channel.Page;
            resolvedWatch = source.AbsolutePath.StartsWith("/watch/", StringComparison.Ordinal)
                ? source.GetLeftPart(UriPartial.Path) : null;
            awaitingPlay = false;
            error = null;
            configurationError = null;
            notice = $"{channel.Name} is your favorite. Favorite TV will open its current live program at startup.";
            RenderStatus();
            ShowStatusBar();
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or COMException or InvalidOperationException or JsonException or ArgumentException)
        {
            if (closing) return;
            error = $"The favorite was not changed: {exception.Message}";
            RenderStatus();
            MessageBox.Show(this, error, "Favorite TV", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            settingFavorite = false;
            if (!closing) SetFavoriteMenu.IsEnabled = initialized;
        }
    }
    private void OnAbout(object sender, RoutedEventArgs e) =>
        MessageBox.Show(this, "Automatic mute uses best-effort English accessibility controls in the Teams and Zoom desktop apps. Browser calls are not monitored. When a meeting is first detected, TV mute turns on. You can always mute or unmute manually; detector refreshes and overlapping calls do not cancel your override. When no call remains detected, the mute preference from before the call returns. Manual changes during a call apply only to that call. Unknown detection or unavailable playback never forces or locks mute. Hidden, changed or localized controls can be missed.\n\nWebcam-triggered muting is not monitored. No media or meeting/chat content is captured.\n\nMove the pointer to reveal controls. Drag the top strip, resize window edges, use F6 for controls or Alt+F4 to close.",
            "Favorite TV", MessageBoxButton.OK, MessageBoxImage.Information);
    private void OnPrivacy(object sender, RoutedEventArgs e)
    {
        using var stream = typeof(App).Assembly.GetManifestResourceStream("CnbcTv.Privacy")
            ?? throw new InvalidOperationException("The bundled privacy information is missing.");
        using var reader = new StreamReader(stream);
        new Window
        {
            Owner = this,
            Title = "Privacy information",
            Width = 640,
            Height = 520,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Content = new TextBox
            {
                Text = reader.ReadToEnd(),
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Margin = new Thickness(12)
            }
        }.ShowDialog();
    }
    private void OnAboutApp(object sender, RoutedEventArgs e)
    {
        var projectLink = new Hyperlink(new Run("GitHub project"))
        {
            ToolTip = "https://github.com/jeffstrasser/youtube-CNBC-desktop"
        };
        projectLink.Click += OnOpenProject;
        var content = new StackPanel { Margin = new Thickness(16) };
        content.Children.Add(new TextBlock
        {
            Text = "Favorite TV", FontSize = 18, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 8)
        });
        content.Children.Add(new TextBlock
        {
            Text = typeof(App).Assembly.GetName().Version is { } build
                ? $"Build {build}" : "Build information unavailable"
        });
        content.Children.Add(new TextBlock
        {
            Inlines = { projectLink }, Margin = new Thickness(0, 8, 0, 0)
        });
        content.Children.Add(new Button
        {
            Content = "Close", IsDefault = true, IsCancel = true, MinWidth = 72,
            Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 16, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right
        });
        new Window
        {
            Owner = this, Title = "About Favorite TV", Width = 320,
            SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false, Content = content
        }.ShowDialog();
    }
    private void OnOpenProject(object sender, RoutedEventArgs e) =>
        OpenExternalPage("https://github.com/jeffstrasser/youtube-CNBC-desktop", "The GitHub project");
    private void ShowMissingWebView2Prompt()
    {
        var downloadLink = new Hyperlink(new Run("Download Microsoft Edge WebView2 Runtime"))
        {
            ToolTip = "https://developer.microsoft.com/microsoft-edge/webview2/"
        };
        downloadLink.Click += OnInstallWebView2;
        var content = new StackPanel { Margin = new Thickness(16) };
        content.Children.Add(new TextBlock
        {
            Text = "Favorite TV could not load because the Microsoft Edge WebView2 Runtime is missing. " +
                "Install Microsoft's Evergreen Runtime, then restart Favorite TV.",
            TextWrapping = TextWrapping.Wrap
        });
        content.Children.Add(new TextBlock
        {
            Inlines = { downloadLink }, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 0)
        });
        content.Children.Add(new Button
        {
            Content = "Close", IsDefault = true, IsCancel = true, MinWidth = 72,
            Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 16, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right
        });
        new Window
        {
            Owner = this, Title = "WebView2 Runtime required", Width = 420,
            SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false, Content = content
        }.ShowDialog();
    }
    private void OnInstallWebView2(object sender, RoutedEventArgs e) =>
        OpenExternalPage("https://developer.microsoft.com/microsoft-edge/webview2/", "Microsoft's WebView2 download page");
    private void OpenExternalPage(string address, string description)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(address)
            {
                UseShellExecute = true
            }) ?? throw new InvalidOperationException("Windows did not open the browser.");
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            error = $"{description} could not be opened: {exception.Message}";
            RenderStatus();
        }
    }
    private void OnClose(object sender, RoutedEventArgs e) => Close();
    private void OnBoundsChanged(object? sender, EventArgs e) => ScheduleSave();
    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => ScheduleSave();
    private void ScheduleSave()
    {
        if (closing || !initialized) return;
        if (WindowState == WindowState.Normal)
        {
            try { settings.Bounds = WindowPlacement.Capture(this); }
            catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
            {
                configurationError = $"Current window bounds could not be captured: {exception.Message}";
                RenderStatus();
            }
        }
        saveTimer.Stop();
        saveTimer.Start();
    }
    private void SaveSettings()
    {
        try
        {
            if (WindowState == WindowState.Normal) settings.Bounds = WindowPlacement.Capture(this);
            SettingsStore.Save(settings);
            configurationError = null;
            RenderStatus();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException)
        {
            configurationError = $"Settings were not saved: {exception.Message}";
            RenderStatus();
            if (closing) MessageBox.Show(this, configurationError, "Favorite TV", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
    private void OnClosing(object? sender, CancelEventArgs e) { closing = true; SaveSettings(); }
    private void OnClosed(object? sender, EventArgs e)
    {
        updateTimer.Stop();
        updateStatusTimer.Stop();
        statusHideTimer.Stop();
        updateCancellation.Cancel();
        updateClient.Dispose();
        hideTimer.Stop(); liveTimer.Stop(); detectorTimer.Stop(); saveTimer.Stop();
        Player.Dispose();
    }

    private const string InteractionScript = """
        if (location.origin === 'https://tv.youtube.com') {
          let last = 0;
          document.addEventListener('pointermove', () => {
            const now = performance.now();
            if (now - last > 500) { last = now; chrome.webview.postMessage('pointer'); }
          }, { passive: true });
          document.addEventListener('keydown', e => {
            if (e.code === 'F6') { e.preventDefault(); chrome.webview.postMessage('focus'); }
            else if (e.ctrlKey && e.shiftKey && ['KeyM','KeyP'].includes(e.code)) {
              e.preventDefault(); chrome.webview.postMessage(e.code === 'KeyM' ? 'mute' : 'pin');
            }
          });
        }
        """;
    private const string LiveLinkScript = """
        (() => {
          const links = new Set();
          function visit(root) {
            for (const a of root.querySelectorAll('a[href]')) {
              const url = new URL(a.href, location.href);
              if (url.origin !== 'https://tv.youtube.com' || !url.pathname.startsWith('/watch/')) continue;
              const children = [...a.querySelectorAll('*')];
              const lines = (a.innerText || a.textContent || '').split(/[\r\n]+/).map(x => x.trim());
              const live = a.getAttribute('aria-label') === 'Live' || lines.includes('Live') ||
                children.some(e => (e.getAttribute('aria-label') === 'Live' || e.textContent.trim() === 'Live') &&
                  e.getClientRects().length > 0);
              if (live && (a.getClientRects().length > 0 || children.some(e => e.getClientRects().length > 0)))
                links.add(url.href);
            }
            for (const e of root.querySelectorAll('*')) if (e.shadowRoot) visit(e.shadowRoot);
          }
          visit(document);
          return [...links];
        })()
        """;
    private const string PlayScript = """
        (() => {
          const video = document.querySelector('video');
          if (!video) return 'not-ready';
          if (!video.paused) return 'playing';
          if (window.__cnbcPlayResult) return window.__cnbcPlayResult;
          window.__cnbcPlayResult = 'pending';
          video.play().then(() => { window.__cnbcPlayResult = 'playing'; })
            .catch(error => { window.__cnbcPlayResult =
              error.name === 'NotAllowedError' ? 'needs-click' : 'failed:' + error.name; });
          return 'pending';
        })()
        """;
}

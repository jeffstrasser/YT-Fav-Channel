using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Xunit;

namespace CnbcTv.Tests;

public class StatusBarTests
{
    [Fact]
    public Task StartupTitleIsCnbcAndTheFavoritePickerIsRemoved() => OnSta(() =>
    {
        var window = new MainWindow();
        window.ApplyTemplate();
        var text = Assert.IsType<TextBlock>(window.FindName("WindowTitleText"));
        text.GetBindingExpression(TextBlock.TextProperty)?.UpdateTarget();
        Assert.Equal("Favorite TV - CNBC", window.Title);
        Assert.Equal(window.Title, text.Text);
        Assert.Null(window.FindName("SetFavoriteMenu"));
        Assert.Null(window.FindName("FindFavoriteMenu"));
    });

    [Fact]
    public Task MuteButtonWorksBeforePlaybackAndAllowsOverridesDuringCalls() => OnSta(() =>
    {
        var window = new MainWindow();
        var mute = Field<MutePolicy>(window, "mute");
        var button = Assert.IsType<Button>(window.FindName("MuteButton"));
        if (mute.UserMuted) mute.ToggleManual();
        Render(window);
        Assert.Equal("Mute", button.Content);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("Unmute", button.Content);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.False(mute.EffectiveMuted);

        mute.UpdateTeams(ActivityState.Active);
        Render(window);
        Assert.True(button.IsEnabled);
        Assert.Equal("Unmute", button.Content);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.False(mute.EffectiveMuted);
        Assert.Equal("Mute", button.Content);
        mute.UpdateTeams(ActivityState.Active);
        mute.UpdateZoomDesktop(ActivityState.Active);
        Render(window);
        Assert.False(mute.EffectiveMuted);
        Assert.Equal("Mute", button.Content);
        Assert.DoesNotContain("locked", Assert.IsType<TextBlock>(window.FindName("Status")).Text);
    });

    [Fact]
    public Task StatusStaysOneLineAndScrollsOnlyWhenItOverflows() => OnSta(() =>
    {
        var window = new MainWindow();
        MovePointer(window);
        var bar = (Border)window.FindName("StatusBar");
        var viewport = (Canvas)window.FindName("StatusViewport");
        var text = (TextBlock)window.FindName("Status");
        var offset = (TranslateTransform)text.RenderTransform;
        text.Text = string.Concat(Enumerable.Repeat("Long status message. ", 20));
        bar.Measure(new Size(480, double.PositiveInfinity));
        bar.Arrange(new Rect(0, 0, 480, bar.DesiredSize.Height));
        bar.UpdateLayout();

        Assert.Equal(Colors.Black, ((SolidColorBrush)bar.Background).Color);
        Assert.Equal(24, bar.ActualHeight);
        Assert.Equal(TextWrapping.NoWrap, text.TextWrapping);
        Assert.True(viewport.ClipToBounds);
        Assert.True(text.ActualWidth > viewport.ActualWidth);
        Assert.True(offset.HasAnimatedProperties);

        var clock = MainWindow.CreateStatusScroll(text.ActualWidth - viewport.ActualWidth).CreateClock();
        offset.ApplyAnimationClock(TranslateTransform.XProperty, clock);
        Assert.NotNull(clock.Controller);
        clock.Controller.SeekAlignedToLastTick(TimeSpan.FromSeconds(1), TimeSeekOrigin.BeginTime);
        Assert.Equal(0, offset.X);
        clock.Controller.SeekAlignedToLastTick(TimeSpan.FromSeconds(3), TimeSeekOrigin.BeginTime);
        Assert.InRange(offset.X, -40.01, -39.99);

        var wide = text.ActualWidth + 32;
        bar.Measure(new Size(wide, double.PositiveInfinity));
        bar.Arrange(new Rect(0, 0, wide, bar.DesiredSize.Height));
        bar.UpdateLayout();
        Assert.Equal(24, bar.ActualHeight);
        Assert.False(offset.HasAnimatedProperties);
        Assert.Equal(0, offset.X);
    });

    [Theory]
    [InlineData(WindowState.Normal)]
    [InlineData(WindowState.Maximized)]
    public Task MouseActivityRevealsStatusButOrdinaryRefreshesDoNot(WindowState state) => OnSta(() =>
    {
        var window = new MainWindow { WindowState = state };
        var bar = (Border)window.FindName("StatusBar");
        Assert.Equal(Visibility.Collapsed, bar.Visibility);
        window.SetUpdateStatus("Up to date.");
        Assert.Equal(Visibility.Collapsed, bar.Visibility);

        MovePointer(window);
        Assert.Equal(Visibility.Visible, bar.Visibility);
        var timer = Field<DispatcherTimer>(window, "statusHideTimer");
        Assert.Equal(TimeSpan.FromSeconds(3), timer.Interval);
        timer.Interval = TimeSpan.FromMilliseconds(1);
        PumpDispatcher();
        Assert.Equal(Visibility.Collapsed, bar.Visibility);
        Assert.False(timer.IsEnabled);
        Render(window);
        Assert.Equal(Visibility.Collapsed, bar.Visibility);
    });

    [Theory]
    [InlineData("Up to date.")]
    [InlineData("Update failed.")]
    [InlineData("Checking for updates...")]
    public Task UpdateStatusExpiresAndDoesNotReturnUntilANewCheck(string message) => OnSta(() =>
    {
        var window = new MainWindow();
        var text = (TextBlock)window.FindName("Status");
        var bar = (Border)window.FindName("StatusBar");
        window.SetUpdateStatus(message, "Old update details");
        Assert.Contains(message, text.Text);
        Assert.Contains("Old update details", Assert.IsType<string>(bar.ToolTip));

        var timer = Field<DispatcherTimer>(window, "updateStatusTimer");
        Assert.Equal(TimeSpan.FromSeconds(30), timer.Interval);
        timer.Interval = TimeSpan.FromMilliseconds(1);
        PumpDispatcher();
        Assert.DoesNotContain(message, text.Text);
        Assert.DoesNotContain("Old update details", Assert.IsType<string>(bar.ToolTip));
        Assert.Contains("No Teams or Zoom calls detected.", text.Text);
        Assert.False(timer.IsEnabled);

        Render(window);
        MovePointer(window);
        Assert.DoesNotContain(message, text.Text);
        timer.Interval = TimeSpan.FromSeconds(30);
        window.SetUpdateStatus("Checking for updates...");
        Assert.Contains("Checking for updates...", text.Text);
        Assert.True(timer.IsEnabled);
    });

    [Theory]
    [InlineData(ActivityState.Active, ActivityState.Inactive)]
    [InlineData(ActivityState.Inactive, ActivityState.Active)]
    [InlineData(ActivityState.Active, ActivityState.Active)]
    public Task ActiveCallsKeepStatusVisibleUntilAllCallsEnd(ActivityState teams, ActivityState zoom) => OnSta(() =>
    {
        var window = new MainWindow();
        var bar = (Border)window.FindName("StatusBar");
        var mute = Field<MutePolicy>(window, "mute");
        mute.UpdateTeams(teams);
        mute.UpdateZoomDesktop(zoom);
        Render(window);
        Assert.Equal(Visibility.Visible, bar.Visibility);

        MovePointer(window);
        Field<DispatcherTimer>(window, "statusHideTimer").Interval = TimeSpan.FromMilliseconds(1);
        PumpDispatcher();
        Assert.Equal(Visibility.Visible, bar.Visibility);

        mute.UpdateTeams(ActivityState.Inactive);
        Render(window);
        Assert.Equal(zoom == ActivityState.Active ? Visibility.Visible : Visibility.Collapsed, bar.Visibility);
        mute.UpdateZoomDesktop(ActivityState.Inactive);
        Render(window);
        Assert.Equal(Visibility.Collapsed, bar.Visibility);
        Assert.False(mute.HasActiveCall);
        mute.UpdateTeams(ActivityState.Unknown);
        mute.UpdateZoomDesktop(ActivityState.Unknown);
        Render(window);
        Assert.Equal(Visibility.Collapsed, bar.Visibility);
    });

    private static void MovePointer(MainWindow window) =>
        window.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseMoveEvent });

    private static T Field<T>(MainWindow window, string name) =>
        Assert.IsType<T>(typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(window));

    private static void Render(MainWindow window)
    {
        var render = typeof(MainWindow).GetMethod("RenderStatus", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(render);
        render.Invoke(window, null);
    }

    private static void PumpDispatcher()
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static async Task OnSta(Action action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                action();
                completion.SetResult();
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(15));
    }
}

using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace CnbcTv;

public partial class MainWindow
{
    private readonly DispatcherTimer statusHideTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool statusRevealed;

    private void InitializeStatusBar()
    {
        statusHideTimer.Tick += (_, _) =>
        {
            if (StatusBar.IsMouseOver) return;
            statusHideTimer.Stop();
            statusRevealed = false;
            RefreshStatusBarVisibility();
        };
        updateStatusTimer.Tick += (_, _) =>
        {
            updateStatusTimer.Stop();
            updateStatus = null;
            updateError = null;
            RenderStatus();
        };
    }

    private void OnStatusPointerMoved(object sender, MouseEventArgs e) => ShowStatusBar();

    private void ShowStatusBar()
    {
        if (closing) return;
        statusRevealed = true;
        statusHideTimer.Stop();
        statusHideTimer.Start();
        RefreshStatusBarVisibility();
    }

    private void RefreshStatusBarVisibility()
    {
        var activeCall = mute.Teams == ActivityState.Active || mute.ZoomDesktop == ActivityState.Active;
        var visibility = (statusRevealed || activeCall) && Status.Text.Length > 0
            ? Visibility.Visible : Visibility.Collapsed;
        if (StatusBar.Visibility == visibility) return;
        StatusBar.Visibility = visibility;
        RestartStatusScroll();
    }

    private void OnStatusSizeChanged(object sender, SizeChangedEventArgs e) => RestartStatusScroll();

    private void RestartStatusScroll()
    {
        StatusOffset.BeginAnimation(TranslateTransform.XProperty, null);
        StatusOffset.X = 0;
        var overflow = Status.ActualWidth - StatusViewport.ActualWidth;
        if (StatusBar.Visibility != Visibility.Visible || overflow <= 0 || StatusViewport.ActualWidth <= 0) return;

        StatusOffset.BeginAnimation(TranslateTransform.XProperty, CreateStatusScroll(overflow));
    }

    internal static DoubleAnimationUsingKeyFrames CreateStatusScroll(double overflow)
    {
        var travel = TimeSpan.FromSeconds(overflow / 40);
        var scroll = new DoubleAnimationUsingKeyFrames
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever
        };
        scroll.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        scroll.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2))));
        scroll.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2) + travel)));
        scroll.KeyFrames.Add(new DiscreteDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(4) + travel)));
        return scroll;
    }
}

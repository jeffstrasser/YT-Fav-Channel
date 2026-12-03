using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;

namespace CnbcTv;

public partial class MainWindow
{
    private readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromMinutes(15) };
    private readonly DispatcherTimer updateStatusTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly CancellationTokenSource updateCancellation = new();
    private readonly HttpClient updateClient = UpdateService.CreateClient();
    private DateTimeOffset? previousUpdateCheck;
    private bool checkingUpdate;
    private string? updateStatus;
    private string? updateError;

    internal void SetUpdateStatus(string status, string? detail = null)
    {
        updateStatusTimer.Stop();
        updateStatus = status;
        updateError = detail;
        updateStatusTimer.Start();
        RenderStatus();
    }

    private void StartUpdateChecks()
    {
        updateTimer.Tick += async (_, _) => await CheckForUpdatesAsync(false);
        updateTimer.Start();
        _ = CheckForUpdatesAsync(false);
    }

    private async void OnCheckForUpdates(object sender, RoutedEventArgs e) =>
        await CheckForUpdatesAsync(true);

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (closing || checkingUpdate
            || !manual && !UpdateSchedule.IsDue(DateTimeOffset.UtcNow, previousUpdateCheck)) return;
        checkingUpdate = true;
        previousUpdateCheck = DateTimeOffset.UtcNow;
        try
        {
            SetUpdateStatus("Checking for updates...");
            var current = Assembly.GetExecutingAssembly().GetName().Version
                ?? throw new InvalidDataException("The current application version is missing.");
            var service = new UpdateService(updateClient);
            var update = await service.CheckAsync(current, updateCancellation.Token);
            if (closing) return;
            if (update is null)
            {
                SetUpdateStatus("Up to date.");
                if (manual) MessageBox.Show(this, $"Version {current} is up to date.", "CNBC TV updates",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            SetUpdateStatus($"Update available: {update.Version}.");
            if (MessageBox.Show(this,
                $"CNBC TV {update.Version} is available (current: {current}).\n\nDownload and install it now? " +
                "After verification, CNBC TV will close, update silently for your Windows user account, and restart. " +
                "Settings and sign-in are preserved. Portable copies are not replaced; the installed copy is updated or created.\n\n" +
                "This downloads the full unified installer, not a differential patch. No update is installed without your approval.",
                "CNBC TV update available", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes)
                return;

            SetUpdateStatus("Downloading and verifying the CNBC TV update. Keep this window open; playback can continue.");
            var directory = Path.Combine(SettingsStore.DirectoryPath, "Updates", Guid.NewGuid().ToString("N"));
            var installer = await service.DownloadAsync(update, directory, updateCancellation.Token);
            await UpdateInstaller.StartAsync(installer, update, updateCancellation.Token);
            if (!closing) Close();
        }
        catch (OperationCanceledException) when (updateCancellation.IsCancellationRequested)
        {
            // Closing the app intentionally cancels any in-flight update work.
        }
        catch (Exception exception) when (UpdateService.IsExpectedFailure(exception))
        {
            if (closing) return;
            var detail = $"{exception.Message} Use ... > Check for updates to retry.";
            SetUpdateStatus("Update failed.", detail);
            if (manual) MessageBox.Show(this, detail, "CNBC TV update failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { checkingUpdate = false; }
    }
}

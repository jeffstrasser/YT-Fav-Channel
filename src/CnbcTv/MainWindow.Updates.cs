using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace CnbcTv;

public partial class MainWindow
{
    private readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromMinutes(15) };
    private readonly CancellationTokenSource updateCancellation = new();
    private readonly HttpClient updateClient = UpdateService.CreateClient();
    private DateTimeOffset? previousUpdateCheck;
    private bool checkingUpdate;
    private bool? packaged;
    private string? updateStatus;

    private void StartUpdateChecks()
    {
        try
        {
            packaged = UpdateService.IsPackaged();
            if (packaged.Value) return;
            updateTimer.Tick += async (_, _) => await CheckForUpdatesAsync(false);
            updateTimer.Start();
            _ = CheckForUpdatesAsync(false);
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            updateStatus = $"Automatic updates unavailable: {exception.Message}";
            RenderStatus();
        }
    }

    private async void OnCheckForUpdates(object sender, RoutedEventArgs e)
    {
        if (packaged is null)
        {
            MessageBox.Show(this, updateStatus ?? "Update availability could not be determined. Restart the app to retry.",
                "CNBC TV updates", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (packaged.Value)
        {
            MessageBox.Show(this, "This packaged installation uses Microsoft Store updates. Check Library > Get updates in the Store.",
                "CNBC TV updates", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        await CheckForUpdatesAsync(true);
    }

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (closing || checkingUpdate || packaged != false
            || !manual && !UpdateSchedule.IsDue(DateTimeOffset.UtcNow, previousUpdateCheck)) return;
        checkingUpdate = true;
        previousUpdateCheck = DateTimeOffset.UtcNow;
        try
        {
            updateStatus = null;
            RenderStatus();
            var current = Assembly.GetExecutingAssembly().GetName().Version
                ?? throw new InvalidDataException("The current application version is missing.");
            var service = new UpdateService(updateClient);
            var update = await service.CheckAsync(current, updateCancellation.Token);
            if (closing) return;
            if (update is null)
            {
                if (manual) MessageBox.Show(this, $"Version {current} is up to date.", "CNBC TV updates",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (MessageBox.Show(this,
                $"CNBC TV {update.Version} is available (current: {current}).\n\nDownload and install it now? " +
                "After verification, CNBC TV will close, update silently for your Windows user account, and restart. " +
                "Settings and sign-in are preserved. Portable copies are not replaced; the installed copy is updated or created.\n\n" +
                "This downloads the full unified installer, not a differential patch. No update is installed without your approval.",
                "CNBC TV update available", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes)
                return;

            updateStatus = "Downloading and verifying the CNBC TV update. Keep this window open; playback can continue.";
            RenderStatus();
            var directory = Path.Combine(SettingsStore.DirectoryPath, "Updates", Guid.NewGuid().ToString("N"));
            var installer = await service.DownloadAsync(update, directory, updateCancellation.Token);
            await UpdateInstaller.StartAsync(installer, update, updateCancellation.Token);
            if (!closing) Close();
        }
        catch (OperationCanceledException) when (updateCancellation.IsCancellationRequested)
        {
            // Closing the app intentionally cancels any in-flight update work.
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException
            or JsonException or CryptographicException or InvalidOperationException or System.ComponentModel.Win32Exception
            or OperationCanceledException)
        {
            if (closing) return;
            updateStatus = $"Update failed: {exception.Message} Use ... > Check for updates to retry. No successful installation is assumed.";
            RenderStatus();
            if (manual) MessageBox.Show(this, updateStatus, "CNBC TV update failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { checkingUpdate = false; }
    }
}

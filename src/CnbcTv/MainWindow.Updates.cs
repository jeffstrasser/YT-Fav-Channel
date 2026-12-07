using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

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
        var downloadRequested = false;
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
                $"Favorite Channel TV {update.Version} is available (current: {current}).\n\nDownload the installer? " +
                "Choose where to save it. After verification, close the app and run Setup yourself. " +
                "The app will not install, close or restart automatically. Settings and sign-in are preserved.\n\n" +
                "Windows security checks remain enabled. If Windows blocks Setup, do not bypass the block. " +
                "This downloads the full unified installer, not a differential patch.",
                "CNBC TV update available", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes)
                return;

            var save = new SaveFileDialog
            {
                Title = "Save Favorite Channel TV installer",
                Filter = "Windows installer (*.exe)|*.exe",
                FileName = Path.GetFileName(update.InstallerUrl.LocalPath),
                DefaultExt = ".exe",
                AddExtension = true,
                CheckPathExists = true,
                OverwritePrompt = false
            };
            save.FileOk += (_, args) =>
            {
                if (!File.Exists(save.FileName)) return;
                args.Cancel = true;
                MessageBox.Show(this, "That file already exists. Choose a different filename.",
                    "Save update", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            if (save.ShowDialog(this) != true) return;

            downloadRequested = true;
            SetUpdateStatus("Downloading and verifying the installer. Keep this window open; playback can continue.");
            var directory = Path.Combine(SettingsStore.DirectoryPath, "Updates", Guid.NewGuid().ToString("N"));
            await UpdateDownload.SaveAsync(service, update, directory, save.FileName, updateCancellation.Token);
            if (closing) return;
            var instructions = $"Verified installer saved:\n{save.FileName}\n\n" +
                "When ready, close Favorite Channel TV, then open this file in File Explorer and follow Setup. " +
                "Launch the app yourself when installation finishes. Nothing has been installed automatically.\n\n" +
                "Settings and sign-in are preserved. Portable copies are not replaced; Setup updates or creates the installed copy. " +
                "If Windows blocks the installer, leave the protection enabled and do not bypass the block.";
            SetUpdateStatus("Installer saved. Install manually when ready.", instructions);
            MessageBox.Show(this, instructions, "Favorite Channel TV download complete",
                MessageBoxButton.OK, MessageBoxImage.Information);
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
            if (manual || downloadRequested) MessageBox.Show(this, detail, "Favorite Channel TV download failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { checkingUpdate = false; }
    }
}

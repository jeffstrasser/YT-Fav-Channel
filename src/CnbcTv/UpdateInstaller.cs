using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace CnbcTv;

internal static class UpdateInstaller
{
    public static async Task StartAsync(string installer, AppUpdate update, CancellationToken cancellationToken)
    {
        await Task.Run(() => InstallerSignature.Verify(installer), cancellationToken);
        var actualVersion = FileVersionInfo.GetVersionInfo(installer).FileVersion;
        if (!UpdateService.TryParseVersion(actualVersion?.Trim(), out var version) || version != update.Version)
            throw new InvalidDataException("The signed installer version does not match the latest release.");

        var directory = Path.GetDirectoryName(installer)
            ?? throw new InvalidDataException("The update directory is missing.");
        var source = Path.Combine(AppContext.BaseDirectory, "UpdateHelper");
        var destination = Path.Combine(directory, "UpdateHelper");
        await Task.Run(() =>
        {
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var target = Path.Combine(destination, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, false);
            }
        }, cancellationToken);
        using var executable = LockHelper(Path.Combine(destination, "CnbcTv.Updater.exe"));
        using var assembly = LockHelper(Path.Combine(destination, "CnbcTv.Updater.dll"));
        var readyName = @"Local\CnbcTv.Update." + Guid.NewGuid().ToString("N");
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, readyName);
        var start = CreateStartInfo(installer, update, readyName);
        using var worker = Process.Start(start) ?? throw new InvalidOperationException("The update helper could not be started.");
        await Task.Run(() =>
        {
            var elapsed = Stopwatch.StartNew();
            while (elapsed.Elapsed < TimeSpan.FromSeconds(60))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (ready.WaitOne(200)) return;
                if (worker.HasExited)
                    throw new InvalidOperationException($"The update helper exited before it was ready (exit code {worker.ExitCode}). " +
                        $"The app has not been closed. See {Path.Combine(directory, "update.log")}.");
            }
            throw new InvalidOperationException("The update helper was not ready within one minute. The app has not been closed; see the update logs.");
        }, cancellationToken);
    }

    private static FileStream LockHelper(string path)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            InstallerSignature.Verify(path);
            if (!Version.TryParse(FileVersionInfo.GetVersionInfo(path).FileVersion?.Trim(), out var version)
                || version != Assembly.GetExecutingAssembly().GetName().Version)
                throw new InvalidDataException("The signed update helper version does not match this app.");
            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    internal static ProcessStartInfo CreateStartInfo(string installer, AppUpdate update, string readyName)
    {
        var start = new ProcessStartInfo
        {
            FileName = Path.Combine(Path.GetDirectoryName(installer)!, "UpdateHelper", "CnbcTv.Updater.exe"),
            WorkingDirectory = Path.GetDirectoryName(installer)!,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in new[]
        {
            "-ParentId", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-ParentStartTicks", GetParentStartTicks(),
            "-InstallerPath", installer, "-ExpectedHash", update.Sha256,
            "-ExpectedVersion", update.Version.ToString(4), "-ReadyEvent", readyName
        })
            start.ArgumentList.Add(argument);
        return start;
    }

    private static string GetParentStartTicks()
    {
        using var process = Process.GetCurrentProcess();
        return process.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}

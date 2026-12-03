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
        foreach (var name in new[] { "Install-Update.ps1", "InstallerSignature.cs" })
        {
            using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("CnbcTv." + name)
                ?? throw new InvalidDataException("An update helper is missing.");
            using var destination = new FileStream(Path.Combine(directory, name), FileMode.CreateNew);
            await source.CopyToAsync(destination, cancellationToken);
        }
        var readyName = @"Local\CnbcTv.Update." + Guid.NewGuid().ToString("N");
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, readyName);
        var start = CreateStartInfo(installer, update, readyName);
        using var worker = Process.Start(start) ?? throw new InvalidOperationException("The update helper could not be started.");
        var signaled = await Task.Run(() => WaitHandle.WaitAny([ready, cancellationToken.WaitHandle], TimeSpan.FromSeconds(60)), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (signaled != 0)
            throw new InvalidOperationException("The update helper was not ready within one minute. The app has not been closed; see the update logs.");
    }

    internal static ProcessStartInfo CreateStartInfo(string installer, AppUpdate update, string readyName)
    {
        var start = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                @"WindowsPowerShell\v1.0\powershell.exe"),
            WorkingDirectory = Path.GetDirectoryName(installer)!,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in new[]
        {
            "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
            "-File", Path.Combine(Path.GetDirectoryName(installer)!, "Install-Update.ps1"),
            "-ParentId", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-InstallerPath", installer, "-ExpectedHash", update.Sha256,
            "-ExpectedVersion", update.Version.ToString(4), "-ReadyEvent", readyName
        })
            start.ArgumentList.Add(argument);
        return start;
    }
}

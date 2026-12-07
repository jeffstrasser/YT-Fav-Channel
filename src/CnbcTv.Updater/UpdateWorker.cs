using System.ComponentModel;
using System.Diagnostics;
using System.Security;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace CnbcTv.Updater;

internal sealed record UpdateRequest(int ParentId, long ParentStartTicks, string InstallerPath,
    string ExpectedHash, Version ExpectedVersion, string ReadyEvent)
{
    public static UpdateRequest Parse(string[] arguments)
    {
        var names = new[] { "-ParentId", "-ParentStartTicks", "-InstallerPath", "-ExpectedHash", "-ExpectedVersion", "-ReadyEvent" };
        if (arguments.Length != names.Length * 2)
            throw new ArgumentException("The update helper requires a complete update handoff.");
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < arguments.Length; index += 2)
            if (!names.Contains(arguments[index]) || !values.TryAdd(arguments[index], arguments[index + 1]))
                throw new ArgumentException("Unknown or duplicate update argument.");
        if (!int.TryParse(values["-ParentId"], out var parentId) || parentId <= 0
            || !long.TryParse(values["-ParentStartTicks"], out var ticks) || ticks <= 0
            || !Path.IsPathFullyQualified(values["-InstallerPath"])
            || values["-ExpectedHash"].Length != 64 || !values["-ExpectedHash"].All(Uri.IsHexDigit)
            || !Version.TryParse(values["-ExpectedVersion"], out var version) || version.Revision < 0
            || !values["-ReadyEvent"].StartsWith(@"Local\CnbcTv.Update.", StringComparison.Ordinal))
            throw new ArgumentException("The update handoff contains invalid values.");
        return new(parentId, ticks, values["-InstallerPath"], values["-ExpectedHash"], version, values["-ReadyEvent"]);
    }
}

internal enum UpdateOutcome { Completed, Failed, InstalledNeedsAttention }
internal sealed record UpdateResult(UpdateOutcome Outcome, string Message);

internal interface IUpdateParent : IDisposable
{
    bool WaitForExit(int milliseconds);
}

internal interface IUpdateHost
{
    IDisposable VerifyInstaller(UpdateRequest request);
    IUpdateParent OpenParent(UpdateRequest request);
    void SignalReady(string name);
    int Install(string installer, string log);
    string GetInstalledApp();
    void VerifyInstalledApp(string path, Version version);
    void Restart(string app);
}

internal static class UpdateWorker
{
    internal static bool IsExpectedFailure(Exception exception) =>
        exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException
            or Win32Exception or CryptographicException or SecurityException or TimeoutException or WaitHandleCannotBeOpenedException;

    public static UpdateResult Run(UpdateRequest request, IUpdateHost host, Action<string> log)
    {
        var setupCompleted = false;
        try
        {
            using var installerLock = host.VerifyInstaller(request);
            using var parent = host.OpenParent(request);
            log("Verified update; waiting for CNBC TV to exit.");
            host.SignalReady(request.ReadyEvent);
            if (!parent.WaitForExit(60000))
                throw new TimeoutException("CNBC TV did not close within one minute. No update was installed.");
            log("Starting Setup.");
            var exitCode = host.Install(request.InstallerPath, Path.Combine(Path.GetDirectoryName(request.InstallerPath)!, "setup.log"));
            if (exitCode != 0)
                throw new InvalidOperationException($"Setup failed with exit code {exitCode}. See setup.log. Restart CNBC TV manually.");
            setupCompleted = true;
            log("Setup completed successfully.");

            string app;
            try
            {
                app = host.GetInstalledApp();
                host.VerifyInstalledApp(app, request.ExpectedVersion);
            }
            catch (Exception exception) when (IsExpectedFailure(exception))
            {
                return new(UpdateOutcome.InstalledNeedsAttention,
                    $"Setup completed, but the installed app could not be verified. No restart was attempted. {exception.Message}");
            }
            try
            {
                host.Restart(app);
            }
            catch (Exception exception) when (IsExpectedFailure(exception))
            {
                return new(UpdateOutcome.InstalledNeedsAttention,
                    $"Update installed successfully. CNBC TV could not restart; open it manually. Windows security policy may have blocked the launch. {exception.Message}");
            }
            return new(UpdateOutcome.Completed, "Update installed and CNBC TV restart requested.");
        }
        catch (Exception exception) when (IsExpectedFailure(exception))
        {
            return setupCompleted
                ? new(UpdateOutcome.InstalledNeedsAttention, $"Setup completed, but post-install checks or restart did not finish. {exception.Message}")
                : new(UpdateOutcome.Failed, $"CNBC TV update failed: {exception.Message}");
        }
    }
}

internal sealed class WindowsUpdateHost : IUpdateHost
{
    public IDisposable VerifyInstaller(UpdateRequest request) =>
        VerifiedUpdateFile.Open(request.InstallerPath, request.ExpectedVersion, request.ExpectedHash);

    public IUpdateParent OpenParent(UpdateRequest request)
    {
        var process = Process.GetProcessById(request.ParentId);
        try
        {
            if (process.StartTime.ToUniversalTime().Ticks != request.ParentStartTicks || process.HasExited)
                throw new InvalidOperationException("The original CNBC TV process is no longer running. No update was installed.");
            return new UpdateParent(process);
        }
        catch
        {
            process.Dispose();
            throw;
        }
    }

    public void SignalReady(string name)
    {
        using var ready = EventWaitHandle.OpenExisting(name);
        ready.Set();
    }

    internal static ProcessStartInfo SetupStartInfo(string installer, string log)
    {
        var start = new ProcessStartInfo(installer)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(installer)!
        };
        foreach (var argument in new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/SP-", "/LOG=" + log })
            start.ArgumentList.Add(argument);
        return start;
    }

    public int Install(string installer, string log)
    {
        using var process = Process.Start(SetupStartInfo(installer, log))
            ?? throw new InvalidOperationException("Setup could not be started.");
        process.WaitForExit();
        return process.ExitCode;
    }

    public string GetInstalledApp()
    {
        using var registration = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall\CnbcTv.Desktop_is1");
        if (registration?.GetValue("InstallLocation") is not string directory || !Path.IsPathFullyQualified(directory))
            throw new InvalidDataException("The installed app registration is missing or invalid.");
        return Path.Combine(directory, "CnbcTv.exe");
    }

    public void VerifyInstalledApp(string path, Version version)
    {
        using var app = VerifiedUpdateFile.Open(path, version);
        // The managed entry point is separate from the signed app host.
        using var assembly = VerifiedUpdateFile.Open(Path.ChangeExtension(path, ".dll"), version);
    }

    public void Restart(string app)
    {
        using var process = Process.Start(new ProcessStartInfo(app)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(app)!
        }) ?? throw new InvalidOperationException("Windows did not start CNBC TV.");
        if (process.WaitForExit(3000))
            throw new InvalidOperationException($"CNBC TV exited immediately (exit code {process.ExitCode}).");
    }

    private sealed class UpdateParent(Process process) : IUpdateParent
    {
        public bool WaitForExit(int milliseconds) => process.WaitForExit(milliseconds);
        public void Dispose() => process.Dispose();
    }
}

internal static class VerifiedUpdateFile
{
    public static FileStream Open(string path, Version version, string? hash = null)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (hash is not null && !Convert.ToHexString(SHA256.HashData(file)).Equals(hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The downloaded installer changed before installation.");
            InstallerSignature.Verify(path);
            if (!Version.TryParse(FileVersionInfo.GetVersionInfo(path).FileVersion?.Trim(), out var actual) || actual != version)
                throw new InvalidDataException("The signed file version does not match the requested update.");
            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }
}

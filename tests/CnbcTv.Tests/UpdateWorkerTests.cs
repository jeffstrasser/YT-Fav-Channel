using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using CnbcTv.Updater;
using Xunit;

namespace CnbcTv.Tests;

public class UpdateWorkerTests
{
    private static readonly UpdateRequest Request = new(Environment.ProcessId, 1,
        @"C:\An update with spaces & punctuation\update-setup.exe", new string('a', 64), new(11, 0, 0, 0),
        @"Local\CnbcTv.Update.test");

    [Fact]
    public void HandoffValidatesBeforeReadinessAndWaitsForExitBeforeSetup()
    {
        var host = new Host();
        var result = UpdateWorker.Run(Request, host, _ => { });
        Assert.Equal(UpdateOutcome.Completed, result.Outcome);
        Assert.Equal(new[] { "verify", "parent", "ready", "wait", "setup", "installed", "verify-installed", "restart", "parent-disposed", "unlock" }, host.Calls);
        Assert.Contains("restart requested", result.Message);
    }

    [Theory]
    [InlineData("verify")]
    [InlineData("parent")]
    public void FailedVerificationOrWrongParentDoesNotSignalReadiness(string stage)
    {
        var host = new Host { FailureStage = stage };
        var result = UpdateWorker.Run(Request, host, _ => { });
        Assert.Equal(UpdateOutcome.Failed, result.Outcome);
        Assert.DoesNotContain("ready", host.Calls);
        Assert.DoesNotContain("setup", host.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RejectedPayloadIsReportedWithoutClosingTheApp(bool invalidSignature)
    {
        var host = new Host
        {
            VerificationFailure = invalidSignature
                ? new CryptographicException("Invalid signature.")
                : new InvalidDataException("Invalid hash or version.")
        };
        var result = UpdateWorker.Run(Request, host, _ => { });
        Assert.Equal(UpdateOutcome.Failed, result.Outcome);
        Assert.DoesNotContain("ready", host.Calls);
        Assert.DoesNotContain("setup", host.Calls);
    }

    [Fact]
    public void ParentTimeoutDoesNotRunSetup()
    {
        var host = new Host { ParentExited = false };
        var result = UpdateWorker.Run(Request, host, _ => { });
        Assert.Equal(UpdateOutcome.Failed, result.Outcome);
        Assert.Contains("did not close", result.Message);
        Assert.DoesNotContain("setup", host.Calls);
        Assert.Contains("unlock", host.Calls);
    }

    [Fact]
    public void MissingParentEventDoesNotCrashOrRunSetup()
    {
        var host = new Host { FailureStage = "ready", StageFailure = new WaitHandleCannotBeOpenedException("Parent event disappeared.") };
        var result = UpdateWorker.Run(Request, host, _ => { });
        Assert.Equal(UpdateOutcome.Failed, result.Outcome);
        Assert.Contains("Parent event disappeared", result.Message);
        Assert.DoesNotContain("setup", host.Calls);
        Assert.Contains("unlock", host.Calls);
    }

    [Theory]
    [InlineData(17, null)]
    [InlineData(0, "setup")]
    public void SetupFailureNeverRestartsOrClaimsSuccess(int exitCode, string? failure)
    {
        var host = new Host { SetupExitCode = exitCode, FailureStage = failure };
        var result = UpdateWorker.Run(Request, host, _ => { });
        Assert.Equal(UpdateOutcome.Failed, result.Outcome);
        Assert.DoesNotContain("restart", host.Calls);
        Assert.DoesNotContain("installed", host.Calls);
    }

    [Theory]
    [InlineData("installed")]
    [InlineData("verify-installed")]
    public void UnverifiedInstallationDoesNotRestart(string stage)
    {
        var host = new Host { FailureStage = stage };
        var result = UpdateWorker.Run(Request, host, _ => { });
        Assert.Equal(UpdateOutcome.InstalledNeedsAttention, result.Outcome);
        Assert.Contains("could not be verified", result.Message);
        Assert.DoesNotContain("restart", host.Calls);
    }

    [Fact]
    public void DefenderBlockedRestartIsNotAnInstallationFailure()
    {
        var host = new Host { FailureStage = "restart" };
        var result = UpdateWorker.Run(Request, host, _ => { });
        Assert.Equal(UpdateOutcome.InstalledNeedsAttention, result.Outcome);
        Assert.Contains("Update installed successfully", result.Message);
        Assert.Contains("open it manually", result.Message);
        Assert.DoesNotContain("update failed", result.Message);
    }

    [Fact]
    public void LogFailureAfterSuccessfulSetupDoesNotClaimSetupFailed()
    {
        var result = UpdateWorker.Run(Request, new Host(), message =>
        {
            if (message == "Setup completed successfully.") throw new IOException("Log unavailable.");
        });
        Assert.Equal(UpdateOutcome.InstalledNeedsAttention, result.Outcome);
        Assert.Contains("Setup completed", result.Message);
    }

    [Fact]
    public void SetupArgumentsDoNotUseAShellAndKeepLogPathIntact()
    {
        var log = @"C:\An update with spaces & punctuation\setup.log";
        var start = WindowsUpdateHost.SetupStartInfo(Request.InstallerPath, log);
        Assert.Equal(Request.InstallerPath, start.FileName);
        Assert.False(start.UseShellExecute);
        Assert.Equal(new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/SP-", "/LOG=" + log }, start.ArgumentList);
    }

    [Fact]
    public void NativeParentIdentityAndReadinessEventAreChecked()
    {
        var host = new WindowsUpdateHost();
        using var current = Process.GetCurrentProcess();
        Assert.Throws<InvalidOperationException>(() => host.OpenParent(Request with { ParentStartTicks = 1 }));
        using var parent = host.OpenParent(Request with { ParentStartTicks = current.StartTime.ToUniversalTime().Ticks });
        var readyName = @"Local\CnbcTv.Update." + Guid.NewGuid().ToString("N");
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, readyName);
        host.SignalReady(readyName);
        Assert.True(ready.WaitOne(0));
        Assert.False(parent.WaitForExit(0));
        // The worker must open the parent's event, not create a replacement.
        Assert.Throws<WaitHandleCannotBeOpenedException>(() => host.SignalReady(Request.ReadyEvent + Guid.NewGuid().ToString("N")));
    }

    [Fact]
    public void InvalidOrDuplicateHandoffArgumentsAreRejected()
    {
        var start = UpdateInstaller.CreateStartInfo(Request.InstallerPath,
            new(Request.ExpectedVersion, new("https://github.com/test"), 1, Request.ExpectedHash), Request.ReadyEvent);
        var arguments = start.ArgumentList.ToArray();
        Assert.Equal(Request.InstallerPath, UpdateRequest.Parse(arguments).InstallerPath);
        arguments[2] = arguments[0];
        Assert.Throws<ArgumentException>(() => UpdateRequest.Parse(arguments));
        Assert.Throws<ArgumentException>(() => UpdateRequest.Parse([]));
    }

    [Fact]
    public void RealFileVerificationRejectsUnsignedOrChangedAndChecksSignedPackagesWhenSupplied()
    {
        var installer = Environment.GetEnvironmentVariable("CNBCTV_TEST_INSTALLER");
        var directory = Environment.GetEnvironmentVariable("CNBCTV_TEST_APP_DIRECTORY");
        var versionText = Environment.GetEnvironmentVariable("CNBCTV_TEST_VERSION");
        if (installer is null && directory is null && versionText is null)
        {
            var file = Path.GetTempFileName();
            try { Assert.Throws<CryptographicException>(() => VerifiedUpdateFile.Open(file, Request.ExpectedVersion)); }
            finally { File.Delete(file); }
            return;
        }
        Assert.False(string.IsNullOrEmpty(installer));
        Assert.False(string.IsNullOrEmpty(directory));
        var version = Version.Parse(Assert.IsType<string>(versionText));
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(installer!)));
        using (VerifiedUpdateFile.Open(installer!, version, hash))
            Assert.Throws<IOException>(() => File.Open(installer!, FileMode.Open, FileAccess.Write, FileShare.Read).Dispose());
        Assert.Throws<InvalidDataException>(() => VerifiedUpdateFile.Open(installer!, version, new string('0', 64)));
        Assert.Throws<InvalidDataException>(() => VerifiedUpdateFile.Open(installer!, new(0, 0, 0, 0), hash));
        var host = new WindowsUpdateHost();
        host.VerifyInstalledApp(Path.Combine(directory!, "CnbcTv.exe"), version);
        foreach (var name in new[] { "CnbcTv.Updater.exe", "CnbcTv.Updater.dll" })
        {
            using var helper = VerifiedUpdateFile.Open(Path.Combine(directory!, "UpdateHelper", name), version);
        }
        var tampered = Path.GetTempFileName();
        try
        {
            var bytes = File.ReadAllBytes(Path.Combine(directory!, "UpdateHelper", "CnbcTv.Updater.dll"));
            var pe = BitConverter.ToInt32(bytes, 0x3c);
            var firstSection = pe + 24 + BitConverter.ToUInt16(bytes, pe + 20);
            bytes[BitConverter.ToInt32(bytes, firstSection + 20)] ^= 1;
            File.WriteAllBytes(tampered, bytes);
            Assert.Throws<CryptographicException>(() => VerifiedUpdateFile.Open(tampered, version));
        }
        finally { File.Delete(tampered); }
    }

    private sealed class Host : IUpdateHost
    {
        public List<string> Calls { get; } = [];
        public string? FailureStage { get; init; }
        public Exception StageFailure { get; init; } = new Win32Exception(5, "Access is denied.");
        public Exception? VerificationFailure { get; init; }
        public bool ParentExited { get; init; } = true;
        public int SetupExitCode { get; init; }
        private void Step(string name)
        {
            Calls.Add(name);
            if (name == FailureStage) throw StageFailure;
        }
        public IDisposable VerifyInstaller(UpdateRequest request)
        {
            Step("verify");
            if (VerificationFailure is not null) throw VerificationFailure;
            return new Cleanup(() => Step("unlock"));
        }
        public IUpdateParent OpenParent(UpdateRequest request) { Step("parent"); return new Parent(this); }
        public void SignalReady(string name) => Step("ready");
        public int Install(string installer, string log) { Step("setup"); return SetupExitCode; }
        public string GetInstalledApp() { Step("installed"); return @"C:\CNBC TV\CnbcTv.exe"; }
        public void VerifyInstalledApp(string path, Version version) => Step("verify-installed");
        public void Restart(string app) => Step("restart");
        private sealed class Cleanup(Action dispose) : IDisposable { public void Dispose() => dispose(); }
        private sealed class Parent(Host host) : IUpdateParent
        {
            public bool WaitForExit(int milliseconds) { host.Step("wait"); Assert.Equal(60000, milliseconds); return host.ParentExited; }
            public void Dispose() => host.Step("parent-disposed");
        }
    }
}

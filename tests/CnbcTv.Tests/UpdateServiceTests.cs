using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xunit;

namespace CnbcTv.Tests;

public class UpdateServiceTests
{
    [Theory]
    [InlineData("10", "9", true)]
    [InlineData("5", "5.0.0.0", false)]
    [InlineData("4", "5", false)]
    [InlineData("5.1.2", "5.1.1", true)]
    public void ComparesVersionsNumerically(string latest, string installed, bool expected)
    {
        Assert.True(UpdateService.TryParseVersion(installed, out var current));
        Assert.Equal(expected, UpdateService.ParseRelease(Release(latest), current) is not null);
    }

    [Theory]
    [InlineData("v6")]
    [InlineData("6-beta")]
    [InlineData("6.0.0.0.0")]
    [InlineData("0")]
    [InlineData("9999999999999999")]
    public void RejectsUnsupportedReleaseVersions(string tag) =>
        Assert.Throws<InvalidDataException>(() => UpdateService.ParseRelease(Release(tag), new(5, 0, 0, 0)));

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void NeverOffersDraftsOrPrereleases(bool draft, bool prerelease)
    {
        var json = JsonSerializer.Serialize(new { tag_name = "6", draft, prerelease });
        Assert.Null(UpdateService.ParseRelease(json, new(5, 0, 0, 0)));
    }

    [Theory]
    [InlineData("https://example.com/installer.exe", "sha256:")]
    [InlineData("https://github.com/other/repo/releases/download/6/cnbc-tv-6-setup.exe", "sha256:")]
    [InlineData("http://github.com/jeffstrasser/youtube-CNBC-desktop/releases/download/6/cnbc-tv-6-setup.exe", "sha256:")]
    [InlineData(null, "sha512:")]
    [InlineData(null, "")]
    public void RejectsUnexpectedDownloadOriginsAndDigests(string? url, string digestPrefix) =>
        Assert.Throws<InvalidDataException>(() => UpdateService.ParseRelease(
            Release("6", url: url, digest: digestPrefix + new string('a', 64)), new(5, 0, 0, 0)));

    [Fact]
    public void RequiresExactlyOneUnifiedInstallerAndBoundedSize()
    {
        Assert.Throws<InvalidDataException>(() => UpdateService.ParseRelease(
            Release("6", assetCount: 0), new(5, 0, 0, 0)));
        Assert.Throws<InvalidDataException>(() => UpdateService.ParseRelease(
            Release("6", assetCount: 2), new(5, 0, 0, 0)));
        Assert.Throws<InvalidDataException>(() => UpdateService.ParseRelease(
            Release("6", size: UpdateService.MaximumInstallerSize + 1), new(5, 0, 0, 0)));
    }

    [Fact]
    public void ChecksAtStartupAndAfterTwentyFourHoursIncludingWakeFromSleep()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.True(UpdateSchedule.IsDue(now, null));
        Assert.False(UpdateSchedule.IsDue(now.AddHours(24).AddTicks(-1), now));
        Assert.True(UpdateSchedule.IsDue(now.AddHours(24), now));
        Assert.True(UpdateSchedule.IsDue(now.AddDays(3), now));
    }

    [Fact]
    public async Task ChecksOnlyTheRepositoryLatestEndpointAndSurfacesRateLimits()
    {
        using var client = new HttpClient(new Handler(request =>
        {
            Assert.Equal(UpdateService.LatestRelease, request.RequestUri);
            return new(HttpStatusCode.Forbidden);
        }));
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            new UpdateService(client).CheckAsync(new(5, 0, 0, 0), CancellationToken.None));
    }

    [Fact]
    public async Task InaccessibleReleaseIsHandledWithoutReportingUpToDate()
    {
        using var client = new HttpClient(new Handler(_ => new(HttpStatusCode.NotFound)));
        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            new UpdateService(client).CheckAsync(new(7, 0, 0, 0), CancellationToken.None));
        Assert.True(UpdateService.IsExpectedFailure(exception));
        Assert.Contains("404", exception.Message);
        Assert.Contains("private", exception.Message);
    }

    [Fact]
    public async Task InvalidInstallerMetadataIsAHandledUpdateFailure()
    {
        using var client = new HttpClient(new Handler(_ => new(HttpStatusCode.OK)
        {
            Content = new StringContent(Release("8", assetCount: 0))
        }));
        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            new UpdateService(client).CheckAsync(new(7, 0, 0, 0), CancellationToken.None));
        Assert.True(UpdateService.IsExpectedFailure(exception));
    }

    [Theory]
    [InlineData(false, 0, true)]
    [InlineData(true, 0, false)]
    [InlineData(false, 1, false)]
    [InlineData(false, -1, false)]
    public async Task VerifiesExactDownloadLengthAndDigest(bool badHash, int sizeChange, bool expectedSuccess)
    {
        var bytes = Encoding.UTF8.GetBytes("installer fixture");
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var update = new AppUpdate(new(6, 0, 0, 0), new("https://github.com/test"), bytes.Length + sizeChange,
            badHash ? new string('0', 64) : hash);
        using var client = new HttpClient(new Handler(_ => new(HttpStatusCode.OK)
        {
            Content = new StreamContent(new MemoryStream(bytes))
        }));
        var directory = Path.Combine(Path.GetTempPath(), "CnbcTv-update-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new UpdateService(client);
            if (expectedSuccess)
            {
                var path = await service.DownloadAsync(update, directory, CancellationToken.None);
                Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
            }
            else
            {
                await Assert.ThrowsAsync<InvalidDataException>(() => service.DownloadAsync(update, directory, CancellationToken.None));
                Assert.False(File.Exists(Path.Combine(directory, "update-setup.exe")));
            }
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task DoesNotDeleteAnExistingDownloadOnCreateFailure()
    {
        var directory = Path.Combine(Path.GetTempPath(), "CnbcTv-update-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "update-setup.exe");
        await File.WriteAllTextAsync(path, "existing data");
        try
        {
            using var client = new HttpClient(new Handler(_ => throw new InvalidOperationException("No request expected.")));
            await Assert.ThrowsAsync<IOException>(() => new UpdateService(client).DownloadAsync(
                new(new(6, 0, 0, 0), new("https://github.com/test"), 1, new string('a', 64)), directory, CancellationToken.None));
            Assert.Equal("existing data", await File.ReadAllTextAsync(path));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void HandoffKeepsPathsAsSeparateArgumentsAndWaitsForParent()
    {
        const string path = @"C:\A path with spaces & punctuation\update-setup.exe";
        var update = new AppUpdate(new(6, 0, 0, 0), new("https://github.com/test"), 1, new string('a', 64));
        var start = UpdateInstaller.CreateStartInfo(path, update, @"Local\CnbcTv.Update.test");
        Assert.False(start.UseShellExecute);
        Assert.Equal(Path.GetDirectoryName(path), start.WorkingDirectory);
        Assert.Equal(path, start.ArgumentList[start.ArgumentList.IndexOf("-InstallerPath") + 1]);
        Assert.Equal(Environment.ProcessId.ToString(), start.ArgumentList[start.ArgumentList.IndexOf("-ParentId") + 1]);
        Assert.Equal("6.0.0.0", start.ArgumentList[start.ArgumentList.IndexOf("-ExpectedVersion") + 1]);
        Assert.Equal(Path.Combine(Path.GetDirectoryName(path)!, "UpdateHelper", "CnbcTv.Updater.exe"), start.FileName);
        var request = Updater.UpdateRequest.Parse(start.ArgumentList.ToArray());
        using var parent = System.Diagnostics.Process.GetCurrentProcess();
        Assert.Equal(parent.StartTime.ToUniversalTime().Ticks, request.ParentStartTicks);
    }

    [Fact]
    public void DoesNotAcceptUnsignedExecutablesAsUpdates()
    {
        var file = Path.GetTempFileName();
        try { Assert.Throws<CryptographicException>(() => InstallerSignature.Verify(file)); }
        finally { File.Delete(file); }
    }

    private static string Release(string tag, string? url = null, string? digest = null, long size = 123, int assetCount = 1) =>
        JsonSerializer.Serialize(new
        {
            tag_name = tag,
            draft = false,
            prerelease = false,
            assets = Enumerable.Range(0, assetCount).Select(_ => new
            {
                name = $"cnbc-tv-{tag}-setup.exe",
                browser_download_url = url ?? $"https://github.com/jeffstrasser/youtube-CNBC-desktop/releases/download/{tag}/cnbc-tv-{tag}-setup.exe",
                size,
                digest = digest ?? "sha256:" + new string('a', 64)
            })
        });

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}

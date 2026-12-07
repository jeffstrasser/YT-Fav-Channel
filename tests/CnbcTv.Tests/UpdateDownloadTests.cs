using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using CnbcTv;
using Xunit;

namespace CnbcTv.Tests;

public class UpdateDownloadTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangedOrUnsignedDownloadDoesNotCreateAnInstaller(bool changed)
    {
        var directory = CreateDirectory();
        try
        {
            var source = Path.Combine(directory, "download.exe");
            await File.WriteAllTextAsync(source, "Unsigned fixture");
            var update = Update(source);
            if (changed) update = update with { Sha256 = new string('0', 64) };
            var destination = Path.Combine(directory, "FavoriteChannelTV-setup.exe");
            var failure = await Record.ExceptionAsync(() =>
                UpdateDownload.SaveVerifiedAsync(source, update, destination, CancellationToken.None));
            if (changed) Assert.IsType<InvalidDataException>(failure);
            else Assert.IsType<CryptographicException>(failure);
            Assert.False(File.Exists(destination));
            Assert.Equal(new[] { source }, Directory.GetFiles(directory));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task ExistingDestinationIsPreservedBeforeDownloading()
    {
        var directory = CreateDirectory();
        try
        {
            var destination = Path.Combine(directory, "FavoriteChannelTV-setup.exe");
            await File.WriteAllTextAsync(destination, "Existing data");
            using var client = new HttpClient(new NoDownload());
            await Assert.ThrowsAsync<IOException>(() => UpdateDownload.SaveAsync(new UpdateService(client),
                Update(destination), Path.Combine(directory, "staging"), destination, CancellationToken.None));
            Assert.Equal("Existing data", await File.ReadAllTextAsync(destination));
            Assert.False(Directory.Exists(Path.Combine(directory, "staging")));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task CancelledSaveDoesNotExposeAnInstaller()
    {
        var directory = CreateDirectory();
        try
        {
            var source = Path.Combine(directory, "download.exe");
            await File.WriteAllTextAsync(source, "Fixture");
            var destination = Path.Combine(directory, "FavoriteChannelTV-setup.exe");
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => UpdateDownload.SaveVerifiedAsync(
                source, Update(source), destination, new CancellationToken(true)));
            Assert.Equal(new[] { source }, Directory.GetFiles(directory));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task SignedInstallerSavesWithOriginMarkingAndCannotOverwriteWhenSupplied()
    {
        var installer = Environment.GetEnvironmentVariable("FAVORITE_CHANNEL_TV_TEST_INSTALLER");
        var version = Environment.GetEnvironmentVariable("FAVORITE_CHANNEL_TV_TEST_VERSION");
        if (installer is null && version is null) return;
        Assert.False(string.IsNullOrEmpty(installer));
        Assert.False(string.IsNullOrEmpty(version));
        var directory = CreateDirectory();
        try
        {
            var update = Update(installer!) with { Version = Version.Parse(version!) };
            var destination = Path.Combine(directory, "Favorite Channel TV setup.exe");
            using var client = new HttpClient(new SignedDownload(installer!));
            await UpdateDownload.SaveAsync(new UpdateService(client), update, Path.Combine(directory, "staging"),
                destination, CancellationToken.None);
            Assert.Equal(update.Sha256, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(destination))));
            InstallerSignature.Verify(destination);
            var zone = await File.ReadAllTextAsync(destination + ":Zone.Identifier");
            Assert.Contains("ZoneId=3", zone);
            Assert.Contains("HostUrl=" + update.InstallerUrl.AbsoluteUri, zone);
            await Assert.ThrowsAsync<IOException>(() =>
                UpdateDownload.SaveVerifiedAsync(installer!, update, destination, CancellationToken.None));
            Assert.Equal(new[] { destination }, Directory.GetFiles(directory));
            Assert.Equal(zone, await File.ReadAllTextAsync(destination + ":Zone.Identifier"));

            var wrongVersion = update with { Version = new(0, 0, 0, 0) };
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                UpdateDownload.SaveVerifiedAsync(installer!, wrongVersion,
                    Path.Combine(directory, "wrong-version.exe"), CancellationToken.None));
            Assert.Equal(new[] { destination }, Directory.GetFiles(directory));
        }
        finally { Directory.Delete(directory, true); }
    }

    private static AppUpdate Update(string source) => new(new(11, 0, 0, 0),
        new("https://github.com/jeffstrasser/YT-Fav-Channel/releases/download/11/favorite-channel-tv-11-setup.exe"),
        new FileInfo(source).Length, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source))));

    private static string CreateDirectory() =>
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "favorite-channel-tv-download-test-" + Guid.NewGuid().ToString("N"))).FullName;

    private sealed class NoDownload : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("No download should be requested for an existing destination.");
    }

    private sealed class SignedDownload(string installer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(File.OpenRead(installer)) });
    }
}

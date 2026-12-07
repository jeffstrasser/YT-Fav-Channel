using System.IO;
using System.Text.Json;
using Xunit;

namespace CnbcTv.Tests;

public class ChannelSettingsTests
{
    [Fact]
    public void CnbcChannelPageIsTheDefault()
    {
        var settings = new AppSettings();
        Assert.Equal("https://tv.youtube.com/browse/UCt2MuFmGBgGOB3yPBRekSCg", settings.ChannelPage);
    }

    [Fact]
    public void FavoriteChangesTheStartupChannelAndTitleAndSurvivesRestart()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "channel-settings-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "settings.json");
        try
        {
            var settings = new AppSettings { UserMuted = true, AlwaysOnTop = true };
            settings.SetFavoriteChannel("https://tv.youtube.com/browse/UC123", "ESPN");
            SettingsStore.Save(settings, path);
            var restarted = SettingsStore.Load(path);
            Assert.Equal("https://tv.youtube.com/browse/UC123", restarted.ChannelPage);
            Assert.Equal("Favorite TV - ESPN", restarted.WindowTitle);
            Assert.True(restarted.UserMuted);
            Assert.True(restarted.AlwaysOnTop);

            restarted.SetFavoriteChannel("https://tv.youtube.com/browse/UC456", " Bloomberg ");
            SettingsStore.Save(restarted, path);
            restarted = SettingsStore.Load(path);
            Assert.Equal("https://tv.youtube.com/browse/UC456", restarted.ChannelPage);
            Assert.Equal("Favorite TV - Bloomberg", restarted.WindowTitle);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData("https://example.com/browse/UC123", "ESPN")]
    [InlineData("https://tv.youtube.com/watch/current-show", "ESPN")]
    [InlineData("https://tv.youtube.com/browse/UC123?next=abc", "ESPN")]
    [InlineData("https://tv.youtube.com/browse/UC123/extra", "ESPN")]
    [InlineData("https://tv.youtube.com/browse/UC", "ESPN")]
    [InlineData("https://tv.youtube.com/browse/UC123", " ")]
    [InlineData("https://tv.youtube.com/browse/UC123", "ESPN\nAnother title")]
    public void InvalidFavoriteDoesNotReplaceTheExistingChoice(string page, string name)
    {
        var settings = new AppSettings();
        settings.SetFavoriteChannel(AppSettings.DefaultChannelPage, "CNBC");
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.SetFavoriteChannel(page, name));
        Assert.Equal(AppSettings.DefaultChannelPage, settings.ChannelPage);
        Assert.Equal("Favorite TV - CNBC", settings.WindowTitle);
    }

    [Fact]
    public void LegacyAlternateChannelSettingsAreIgnored()
    {
        const string legacy = """
            {
              "Version": 1,
              "ChannelPage": "https://tv.youtube.com/browse/UCt2MuFmGBgGOB3yPBRekSCg",
              "SelectedChannel": "Fox Business",
              "FoxBusinessChannelPage": "https://tv.youtube.com/browse/UC123",
              "BloombergChannelPage": "https://tv.youtube.com/browse/UC456"
            }
            """;

        var settings = JsonSerializer.Deserialize<AppSettings>(legacy);

        Assert.NotNull(settings);
        Assert.Equal("https://tv.youtube.com/browse/UCt2MuFmGBgGOB3yPBRekSCg", settings.ChannelPage);
        Assert.Equal("Favorite TV", settings.WindowTitle);
    }

    [Fact]
    public void CurrentProgramResolvesToChannelPageRatherThanSavingWatchUrl()
    {
        var source = new Uri("https://tv.youtube.com/watch/current-program?v=123");
        var snapshot = JsonSerializer.Serialize(new
        {
            Source = source.AbsoluteUri,
            Channels = new[] { new FavoriteChannel("https://tv.youtube.com/browse/UC123", "ESPN") }
        });
        var channel = FavoriteChannel.Read(snapshot, source);
        var settings = new AppSettings();
        settings.SetFavoriteChannel(channel.Page, channel.Name);
        Assert.Equal("https://tv.youtube.com/browse/UC123", settings.ChannelPage);
        Assert.Equal("Favorite TV - ESPN", settings.WindowTitle);
    }

    [Fact]
    public void AmbiguousOrChangedPagesCannotSilentlyPickAnotherChannel()
    {
        var source = new Uri("https://tv.youtube.com/watch/current-program");
        var snapshot = JsonSerializer.Serialize(new
        {
            Source = source.AbsoluteUri,
            Channels = new[] { new FavoriteChannel(AppSettings.DefaultChannelPage, "CNBC"),
                new FavoriteChannel("https://tv.youtube.com/browse/UC123", "ESPN") }
        });
        Assert.Throws<InvalidDataException>(() => FavoriteChannel.Read(snapshot, source));
        Assert.Throws<InvalidDataException>(() => FavoriteChannel.Read(snapshot, new Uri("https://tv.youtube.com/watch/another-program")));
        var known = new FavoriteChannel(AppSettings.DefaultChannelPage, "CNBC");
        Assert.Equal(known, FavoriteChannel.Read(snapshot, source, known));

        var noLinks = JsonSerializer.Serialize(new { Source = source.AbsoluteUri, Channels = Array.Empty<FavoriteChannel>() });
        Assert.Equal(known, FavoriteChannel.Read(noLinks, source, known));
        Assert.Throws<InvalidDataException>(() => FavoriteChannel.Read(noLinks, source));
    }

    [Theory]
    [InlineData("https://accounts.google.com/watch/abc", AppSettings.DefaultChannelPage, "CNBC")]
    [InlineData("https://tv.youtube.com/watch/abc", "https://example.com/browse/UC123", "ESPN")]
    [InlineData("https://tv.youtube.com/watch/abc", "https://tv.youtube.com/watch/abc", "ESPN")]
    [InlineData("https://tv.youtube.com/watch/abc", AppSettings.DefaultChannelPage, "")]
    public void UntrustedBrowserChannelDataIsRejected(string source, string page, string name)
    {
        var snapshot = JsonSerializer.Serialize(new { Source = source, Channels = new[] { new FavoriteChannel(page, name) } });
        Assert.Throws<InvalidDataException>(() => FavoriteChannel.Read(snapshot, new Uri(source)));
    }

    [Fact]
    public void InvalidPersistedFavoriteNameIsReported()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "channel-settings-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "settings.json");
        try
        {
            SettingsStore.Save(new AppSettings { FavoriteChannelName = "bad\ntitle" }, path);
            Assert.Throws<InvalidDataException>(() => SettingsStore.Load(path));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData(AppSettings.DefaultChannelPage, "Favorite TV - CNBC", false)]
    [InlineData("https://tv.youtube.com/browse/UC123", "Favorite TV", true)]
    public void LegacyShowNamesAreNotDisplayedAndTheStartupChannelIsPreserved(string page, string title, bool needsRefresh)
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "channel-settings-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "settings.json");
        try
        {
            SettingsStore.Save(new AppSettings
            {
                ChannelPage = page, FavoriteChannelName = "Mad Money",
                UserMuted = true, AlwaysOnTop = true
            }, path);
            var settings = SettingsStore.Load(path);
            Assert.Equal(page, settings.ChannelPage);
            Assert.Equal(title, settings.WindowTitle);
            Assert.Equal(needsRefresh, settings.FavoriteChannelNameNeedsRefresh);
            Assert.True(settings.UserMuted);
            Assert.True(settings.AlwaysOnTop);
            SettingsStore.Save(settings, path);
            Assert.Equal(title, SettingsStore.Load(path).WindowTitle);

            settings.SetFavoriteChannel(page, "Verified channel");
            SettingsStore.Save(settings, path);
            var refreshed = SettingsStore.Load(path);
            Assert.Equal("Favorite TV - Verified channel", refreshed.WindowTitle);
            Assert.False(refreshed.FavoriteChannelNameNeedsRefresh);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }
}

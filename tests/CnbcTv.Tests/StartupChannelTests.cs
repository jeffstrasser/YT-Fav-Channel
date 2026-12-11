using System.IO;
using System.Text.Json;
using Xunit;

namespace CnbcTv.Tests;

public class StartupChannelTests
{
    [Theory]
    [InlineData("https://tv.youtube.com/browse/UC123", "ESPN", 1)]
    [InlineData(AppSettings.DefaultChannelPage, "Mad Money", 0)]
    [InlineData("https://tv.youtube.com/watch/old-program", "Old show", 1)]
    [InlineData("invalid old channel", "bad\nname", -1)]
    [InlineData(null, null, 0)]
    public void OldFavoriteSettingsCannotOverrideCnbcOrDiscardOtherPreferences(string? page, string? name, int nameVersion)
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "startup-settings-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "settings.json");
        var bounds = new PixelBounds(20, 30, 960, 540, 144);
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(path, JsonSerializer.Serialize(new
            {
                Version = 1, ChannelPage = page, FavoriteChannelName = name,
                FavoriteChannelNameVersion = nameVersion, UserMuted = true, AlwaysOnTop = true, Bounds = bounds
            }));
            var settings = SettingsStore.Load(path);
            Assert.Equal(AppSettings.DefaultChannelPage, settings.ChannelPage);
            Assert.Equal("CNBC", settings.FavoriteChannelName);
            Assert.Equal("Favorite TV - CNBC", settings.WindowTitle);
            Assert.True(settings.UserMuted);
            Assert.True(settings.AlwaysOnTop);
            Assert.Equal(bounds, settings.Bounds);

            SettingsStore.Save(settings, path);
            using var saved = JsonDocument.Parse(File.ReadAllText(path));
            Assert.Equal(AppSettings.DefaultChannelPage, saved.RootElement.GetProperty("ChannelPage").GetString());
            Assert.Equal("CNBC", saved.RootElement.GetProperty("FavoriteChannelName").GetString());
            var restarted = SettingsStore.Load(path);
            Assert.Equal(settings.WindowTitle, restarted.WindowTitle);
            Assert.Equal(settings.ChannelPage, restarted.ChannelPage);
            Assert.Equal(bounds, restarted.Bounds);
            Assert.True(restarted.UserMuted);
            Assert.True(restarted.AlwaysOnTop);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void FirstStartupUsesCnbcWithoutAStoredFavorite()
    {
        var settings = SettingsStore.Load(Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"), "settings.json"));
        Assert.Equal("https://tv.youtube.com/browse/UCt2MuFmGBgGOB3yPBRekSCg", settings.ChannelPage);
        Assert.Equal("Favorite TV - CNBC", settings.WindowTitle);
    }
}

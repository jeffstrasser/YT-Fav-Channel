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
    public void OnlyTheCnbcChannelPageCanBeUpdated()
    {
        var settings = new AppSettings();
        settings.SetCnbcChannelPage("https://tv.youtube.com/browse/UC123");
        Assert.Equal("https://tv.youtube.com/browse/UC123", settings.ChannelPage);
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.SetCnbcChannelPage("https://example.com"));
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
    }
}

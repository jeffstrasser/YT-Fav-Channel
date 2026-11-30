using Xunit;

namespace CnbcTv.Tests;

public class ChannelSettingsTests
{
    [Fact]
    public void ExistingCnbcSettingRemainsTheDefaultChannel()
    {
        var settings = new AppSettings();
        Assert.Equal("CNBC", settings.SelectedChannel);
        Assert.Equal("https://tv.youtube.com/browse/UCt2MuFmGBgGOB3yPBRekSCg",
            settings.GetChannelPage(settings.SelectedChannel));
    }

    [Theory]
    [InlineData("Fox Business")]
    [InlineData("Bloomberg")]
    public void AdditionalChannelsRequireTheirOwnValidatedChannelPage(string channel)
    {
        var settings = new AppSettings();
        Assert.Null(settings.GetChannelPage(channel));
        settings.SetChannelPage(channel, "https://tv.youtube.com/browse/UC123");
        Assert.Equal("https://tv.youtube.com/browse/UC123", settings.GetChannelPage(channel));
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.SetChannelPage(channel, "https://example.com"));
    }

    [Theory]
    [InlineData("CNBC", true)]
    [InlineData("Fox Business", true)]
    [InlineData("Bloomberg", true)]
    [InlineData("Unknown", false)]
    [InlineData(null, false)]
    public void OnlyAvailableChannelsAreAccepted(string? channel, bool expected) =>
        Assert.Equal(expected, SettingsStore.IsSupportedChannel(channel));
}

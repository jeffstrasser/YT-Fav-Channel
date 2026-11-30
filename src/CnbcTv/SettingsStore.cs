using System.IO;
using System.Text.Json;

namespace CnbcTv;

internal sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public bool UserMuted { get; set; }
    public bool AlwaysOnTop { get; set; }
    public string ChannelPage { get; set; } = "https://tv.youtube.com/browse/UCt2MuFmGBgGOB3yPBRekSCg";
    public string? FoxBusinessChannelPage { get; set; }
    public string? BloombergChannelPage { get; set; }
    public string SelectedChannel { get; set; } = "CNBC";
    public PixelBounds? Bounds { get; set; }

    public string? GetChannelPage(string channel) => channel switch
    {
        "CNBC" => ChannelPage,
        "Fox Business" => FoxBusinessChannelPage,
        "Bloomberg" => BloombergChannelPage,
        _ => throw new ArgumentOutOfRangeException(nameof(channel))
    };

    public void SetChannelPage(string channel, string page)
    {
        if (!SettingsStore.IsChannelPage(page))
            throw new ArgumentOutOfRangeException(nameof(page), "A validated YouTube TV channel page is required.");
        switch (channel)
        {
            case "CNBC": ChannelPage = page; break;
            case "Fox Business": FoxBusinessChannelPage = page; break;
            case "Bloomberg": BloombergChannelPage = page; break;
            default: throw new ArgumentOutOfRangeException(nameof(channel));
        }
    }
}

internal static class SettingsStore
{
    public static readonly string DirectoryPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CnbcTv");
    private static readonly string FilePath = Path.Combine(DirectoryPath, "settings.json");

    public static AppSettings Load()
    {
        if (!File.Exists(FilePath))
        {
            return new();
        }

        var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath))
            ?? throw new InvalidDataException("Settings contain no data.");
        if (settings.Version != 1 || !IsChannelPage(settings.ChannelPage)
            || !IsSupportedChannel(settings.SelectedChannel)
            || !IsOptionalChannelPage(settings.FoxBusinessChannelPage)
            || !IsOptionalChannelPage(settings.BloombergChannelPage)
            || settings.Bounds is { } bounds && !bounds.IsValid)
        {
            throw new InvalidDataException("Saved settings have an unsupported version, channel page or window bounds.");
        }

        return settings;
    }

    public static bool IsChannelPage(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host == "tv.youtube.com"
        && uri.Port == 443 && uri.UserInfo.Length == 0
        && uri.Query.Length == 0 && uri.Fragment.Length == 0
        && uri.AbsolutePath.StartsWith("/browse/UC", StringComparison.Ordinal)
        && uri.AbsolutePath.Length <= 100;

    public static bool IsSupportedChannel(string? channel) =>
        channel is "CNBC" or "Fox Business" or "Bloomberg";

    private static bool IsOptionalChannelPage(string? value) =>
        string.IsNullOrEmpty(value) || IsChannelPage(value);

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(DirectoryPath);
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings));
        File.Move(temporary, FilePath, overwrite: true);
    }
}

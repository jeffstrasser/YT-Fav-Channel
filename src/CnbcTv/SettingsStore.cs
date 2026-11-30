using System.IO;
using System.Text.Json;

namespace CnbcTv;

internal sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public bool UserMuted { get; set; }
    public bool AlwaysOnTop { get; set; }
    public string ChannelPage { get; set; } = "https://tv.youtube.com/browse/UCt2MuFmGBgGOB3yPBRekSCg";
    public PixelBounds? Bounds { get; set; }

    public void SetCnbcChannelPage(string page)
    {
        if (!SettingsStore.IsChannelPage(page))
            throw new ArgumentOutOfRangeException(nameof(page), "A validated YouTube TV channel page is required.");
        ChannelPage = page;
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

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(DirectoryPath);
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings));
        File.Move(temporary, FilePath, overwrite: true);
    }
}

using System.IO;
using System.Text.Json;

namespace CnbcTv;

internal sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public bool UserMuted { get; set; }
    public bool AlwaysOnTop { get; set; }
    public const string DefaultChannelPage = "https://tv.youtube.com/browse/UCt2MuFmGBgGOB3yPBRekSCg";
    public string ChannelPage { get; set; } = DefaultChannelPage;
    public string? FavoriteChannelName { get; set; }
    public int FavoriteChannelNameVersion { get; set; }
    public PixelBounds? Bounds { get; set; }

    internal string? ConfirmedChannelName => FavoriteChannelNameVersion == 1 ? FavoriteChannelName : null;
    internal bool FavoriteChannelNameNeedsRefresh => FavoriteChannelName is not null && FavoriteChannelNameVersion == 0;
    internal string WindowTitle => ConfirmedChannelName is { } name ? $"Favorite TV - {name}" : "Favorite TV";

    public void SetFavoriteChannel(string page, string name)
    {
        if (!SettingsStore.IsChannelPage(page))
            throw new ArgumentOutOfRangeException(nameof(page), "A validated YouTube TV channel page is required.");
        if (!FavoriteChannel.IsValidName(name))
            throw new ArgumentOutOfRangeException(nameof(name), "A channel name of at most 120 characters without control characters is required.");
        ChannelPage = page;
        FavoriteChannelName = name.Trim();
        FavoriteChannelNameVersion = 1;
    }
}

internal static class SettingsStore
{
    public static readonly string DirectoryPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CnbcTv");
    private static readonly string FilePath = Path.Combine(DirectoryPath, "settings.json");

    public static AppSettings Load() => Load(FilePath);

    internal static AppSettings Load(string path)
    {
        if (!File.Exists(path))
        {
            return new();
        }

        var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Settings contain no data.");
        if (settings.Version != 1 || !IsChannelPage(settings.ChannelPage)
            || settings.FavoriteChannelName is not null && !FavoriteChannel.IsValidName(settings.FavoriteChannelName)
            || settings.FavoriteChannelNameVersion is < 0 or > 1
            || settings.Bounds is { } bounds && !bounds.IsValid)
        {
            throw new InvalidDataException("Saved settings have an unsupported version, channel page, favorite name or window bounds.");
        }

        if (settings.FavoriteChannelNameNeedsRefresh && FavoriteChannel.KnownName(settings.ChannelPage) is { } knownName)
            settings.SetFavoriteChannel(settings.ChannelPage, knownName);
        return settings;
    }

    public static bool IsChannelPage(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host == "tv.youtube.com"
        && uri.Port == 443 && uri.UserInfo.Length == 0
        && uri.Query.Length == 0 && uri.Fragment.Length == 0
        && uri.AbsolutePath.StartsWith("/browse/UC", StringComparison.Ordinal)
        && uri.AbsolutePath.Length is > 10 and <= 100
        && uri.AbsolutePath[10..].All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    public static void Save(AppSettings settings) => Save(settings, FilePath);

    internal static void Save(AppSettings settings, string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))
            ?? throw new ArgumentException("A settings file path is required.", nameof(path));
        Directory.CreateDirectory(directory);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings));
        File.Move(temporary, path, overwrite: true);
    }
}

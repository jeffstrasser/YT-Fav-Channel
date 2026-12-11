using System.IO;
using System.Text.Json;

namespace CnbcTv;

internal sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public bool UserMuted { get; set; }
    public bool AlwaysOnTop { get; set; }
    public const string DefaultChannelPage = "https://tv.youtube.com/browse/UCt2MuFmGBgGOB3yPBRekSCg";
    public string ChannelPage => DefaultChannelPage;
    public string FavoriteChannelName => "CNBC";
    public PixelBounds? Bounds { get; set; }

    internal string WindowTitle => $"Favorite TV - {FavoriteChannelName}";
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
        if (settings.Version != 1 || settings.Bounds is { } bounds && !bounds.IsValid)
        {
            throw new InvalidDataException("Saved settings have an unsupported version or window bounds.");
        }

        return settings;
    }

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

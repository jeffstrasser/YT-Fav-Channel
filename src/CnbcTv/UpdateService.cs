using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CnbcTv;

internal sealed record AppUpdate(Version Version, Uri InstallerUrl, long Size, string Sha256);

internal sealed class UpdateService(HttpClient client)
{
    internal const long MaximumInstallerSize = 512L * 1024 * 1024;
    internal static readonly Uri LatestRelease = new("https://api.github.com/repos/jeffstrasser/youtube-CNBC-desktop/releases/latest");
    private const string DownloadPrefix = "https://github.com/jeffstrasser/youtube-CNBC-desktop/releases/download/";

    public static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15), MaxResponseContentBufferSize = 1024 * 1024 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CnbcTv-UpdateChecker/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public async Task<AppUpdate?> CheckAsync(Version current, CancellationToken cancellationToken)
    {
        using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        requestTimeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await client.GetAsync(LatestRelease, requestTimeout.Token);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidDataException("No published stable GitHub release could be found.");
        response.EnsureSuccessStatusCode();
        return ParseRelease(await response.Content.ReadAsStringAsync(requestTimeout.Token), current);
    }

    internal static AppUpdate? ParseRelease(string json, Version current)
    {
        var release = JsonSerializer.Deserialize<Release>(json)
            ?? throw new InvalidDataException("GitHub returned an empty release.");
        if (release.Draft || release.Prerelease) return null;
        if (!TryParseVersion(release.Tag, out var version))
            throw new InvalidDataException("The latest release has an unsupported version tag.");
        if (version <= current) return null;

        var expectedName = $"cnbc-tv-{release.Tag}-setup.exe";
        if (release.Assets?.Any(asset => asset is null) == true)
            throw new InvalidDataException("GitHub returned an invalid release asset.");
        var assets = release.Assets?.Where(asset => asset.Name == expectedName).ToArray();
        if (assets is not { Length: 1 })
            throw new InvalidDataException("The latest release does not have exactly one unified installer.");
        var installer = assets[0];
        var expectedUrl = DownloadPrefix + Uri.EscapeDataString(release.Tag!) + "/" + expectedName;
        if (!Uri.TryCreate(installer.Url, UriKind.Absolute, out var url) || url.AbsoluteUri != expectedUrl
            || installer.Size is <= 0 or > MaximumInstallerSize
            || installer.Digest is not { Length: 71 } digest || !digest.StartsWith("sha256:", StringComparison.Ordinal)
            || !digest[7..].All(Uri.IsHexDigit))
            throw new InvalidDataException("The latest installer URL, size or SHA-256 digest is invalid.");
        return new(version, url, installer.Size, digest[7..]);
    }

    internal static bool TryParseVersion(string? tag, out Version version)
    {
        version = new(0, 0, 0, 0);
        if (string.IsNullOrEmpty(tag)) return false;
        var parts = tag.Split('.');
        if (parts.Length is < 1 or > 4) return false;
        var values = new int[4];
        for (var index = 0; index < parts.Length; index++)
        {
            if (parts[index].Length == 0 || parts[index].Any(character => character is < '0' or > '9')
                || !int.TryParse(parts[index], out values[index]) || values[index] > 65534)
                return false;
        }
        if (values[0] == 0) return false;
        version = new(values[0], values[1], values[2], values[3]);
        return true;
    }

    public async Task<string> DownloadAsync(AppUpdate update, string directory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);
        var destination = Path.Combine(directory, "update-setup.exe");
        var created = false;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        cancellationToken = timeout.Token;
        try
        {
            await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            created = true;
            using var response = await client.GetAsync(update.InstallerUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is { } length && length != update.Size)
                throw new InvalidDataException("The installer download size differs from GitHub's release metadata.");
            await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                long total = 0;
                int count;
                while ((count = await input.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    total += count;
                    if (total > update.Size || total > MaximumInstallerSize)
                        throw new InvalidDataException("The installer download exceeded its expected size.");
                    hash.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                }
                if (total != update.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The installer download failed its SHA-256 integrity check.");
            }
            return destination;
        }
        catch
        {
            if (created && File.Exists(destination)) File.Delete(destination);
            throw;
        }
    }

    internal static bool IsPackaged()
    {
        var length = 0;
        var result = GetCurrentPackageFullName(ref length, IntPtr.Zero);
        return result switch
        {
            15700 => false,
            122 => true,
            _ => throw new System.ComponentModel.Win32Exception(result, "Could not determine whether Store updates are required.")
        };
    }

    [DllImport("kernel32.dll")]
    private static extern int GetCurrentPackageFullName(ref int length, IntPtr name);

    private sealed class Release
    {
        [JsonPropertyName("tag_name")] public string? Tag { get; set; }
        [JsonPropertyName("draft")] public bool Draft { get; set; }
        [JsonPropertyName("prerelease")] public bool Prerelease { get; set; }
        [JsonPropertyName("assets")] public Asset[]? Assets { get; set; }
    }

    private sealed class Asset
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("browser_download_url")] public string? Url { get; set; }
        [JsonPropertyName("size")] public long Size { get; set; }
        [JsonPropertyName("digest")] public string? Digest { get; set; }
    }
}

internal static class UpdateSchedule
{
    public static bool IsDue(DateTimeOffset now, DateTimeOffset? previous) =>
        previous is null || now - previous.Value >= TimeSpan.FromDays(1);
}

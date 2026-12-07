using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace CnbcTv;

internal static class UpdateDownload
{
    public static async Task SaveAsync(UpdateService service, AppUpdate update, string stagingDirectory,
        string destination, CancellationToken cancellationToken)
    {
        if (File.Exists(destination))
            throw new IOException("That file already exists. Choose a different installer filename.");
        var installer = await service.DownloadAsync(update, stagingDirectory, cancellationToken);
        await SaveVerifiedAsync(installer, update, destination, cancellationToken);
    }

    internal static async Task SaveVerifiedAsync(string installer, AppUpdate update, string destination,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(destination))!;
        var temporary = Path.Combine(directory, ".favorite-channel-tv-" + Guid.NewGuid().ToString("N") + ".tmp");
        var created = false;
        try
        {
            await using var input = new FileStream(installer, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
            await Task.Run(() =>
            {
                if (input.Length != update.Size || !Convert.ToHexString(SHA256.HashData(input))
                    .Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The downloaded installer changed before saving.");
                InstallerSignature.Verify(installer);
                if (!UpdateService.TryParseVersion(FileVersionInfo.GetVersionInfo(installer).FileVersion?.Trim(), out var version)
                    || version != update.Version)
                    throw new InvalidDataException("The signed installer version does not match the selected release.");
            }, cancellationToken);
            input.Position = 0;
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                created = true;
                await input.CopyToAsync(output, cancellationToken);
                await output.FlushAsync(cancellationToken);
            }
            // Preserve Internet provenance so Windows can apply its normal launch checks.
            await File.WriteAllTextAsync(temporary + ":Zone.Identifier",
                $"[ZoneTransfer]\r\nZoneId=3\r\nHostUrl={update.InstallerUrl.AbsoluteUri}\r\n",
                new UTF8Encoding(false), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, destination, false);
            created = false;
        }
        finally
        {
            if (created) File.Delete(temporary);
        }
    }
}

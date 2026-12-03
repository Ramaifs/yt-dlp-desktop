using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace YtDlpDesktop;

public static class ToolUpdater
{
    public static void Recover(string toolsDirectory)
    {
        var current = Path.Combine(toolsDirectory, "yt-dlp");
        var backup = current + ".previous";
        if (!Directory.Exists(current) && Directory.Exists(backup))
        {
            using var updateLock = AcquireLock(toolsDirectory);
            if (!Directory.Exists(current) && Directory.Exists(backup)) Directory.Move(backup, current);
        }
    }

    private static FileStream AcquireLock(string toolsDirectory) => new(Path.Combine(toolsDirectory, ".yt-dlp-update.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

    public static async Task Update(string toolsDirectory, CancellationToken cancellation)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("yt-dlp-desktop/1.5.0");
        using var release = await http.GetAsync("https://github.com/yt-dlp/yt-dlp/releases/latest", HttpCompletionOption.ResponseHeadersRead, cancellation);
        release.EnsureSuccessStatusCode();
        var version = release.RequestMessage!.RequestUri!.Segments.Last().Trim('/');
        var prefix = "https://github.com/yt-dlp/yt-dlp/releases/download/" + Uri.EscapeDataString(version) + "/";
        var sums = await http.GetStringAsync(prefix + "SHA2-256SUMS", cancellation);
        var checksumLine = sums.Split('\n').FirstOrDefault(line => line.TrimEnd().EndsWith(" yt-dlp_win.zip", StringComparison.Ordinal) || line.TrimEnd().EndsWith("*yt-dlp_win.zip", StringComparison.Ordinal))
            ?? throw new InvalidDataException("В выпуске отсутствует SHA-256 для yt-dlp_win.zip.");
        var checksum = checksumLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        Directory.CreateDirectory(toolsDirectory);
        var archive = Path.Combine(toolsDirectory, "yt-dlp-update-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            using (var response = await http.GetAsync(prefix + "yt-dlp_win.zip", HttpCompletionOption.ResponseHeadersRead, cancellation))
            {
                response.EnsureSuccessStatusCode();
                await using var output = File.Create(archive);
                await response.Content.CopyToAsync(output, cancellation);
            }
            await InstallArchive(toolsDirectory, archive, checksum, cancellation);
        }
        finally { if (File.Exists(archive)) File.Delete(archive); }
    }

    public static async Task InstallArchive(string toolsDirectory, string archive, string expectedHash, CancellationToken cancellation)
    {
        await using (var stream = File.OpenRead(archive))
        {
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellation));
            if (!hash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("SHA-256 обновления не совпадает.");
        }
        Directory.CreateDirectory(toolsDirectory);
        using var updateLock = AcquireLock(toolsDirectory);
        var current = Path.Combine(toolsDirectory, "yt-dlp");
        var backup = current + ".previous";
        if (!Directory.Exists(current) && Directory.Exists(backup)) Directory.Move(backup, current);
        var stage = current + ".stage-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(stage);
        var moved = false;
        try
        {
            ZipFile.ExtractToDirectory(archive, stage);
            var check = await Runner.Run(Path.Combine(stage, "yt-dlp.exe"), ["--version"], stage, null, cancellation);
            if (check.ExitCode != 0) throw new InvalidDataException("Новая версия yt-dlp не запускается. " + check.Error);
            cancellation.ThrowIfCancellationRequested();
            if (Directory.Exists(backup)) Directory.Delete(backup, true);
            if (Directory.Exists(current)) { Directory.Move(current, backup); moved = true; }
            Directory.Move(stage, current);
            if (moved) Directory.Delete(backup, true);
        }
        catch
        {
            if (moved && !Directory.Exists(current) && Directory.Exists(backup)) Directory.Move(backup, current);
            throw;
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
    }
}

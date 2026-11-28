using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace YtDlpDesktop;

public static class ThumbnailLoader
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    public static IEnumerable<string> Candidates(JsonElement info)
    {
        if (info.TryGetProperty("thumbnail", out var primary) && primary.ValueKind == JsonValueKind.String)
            yield return primary.GetString()!;
        if (info.TryGetProperty("thumbnails", out var thumbnails) && thumbnails.ValueKind == JsonValueKind.Array)
            foreach (var thumbnail in thumbnails.EnumerateArray().Reverse())
                if (thumbnail.TryGetProperty("url", out var url) && url.ValueKind == JsonValueKind.String)
                    yield return url.GetString()!;
    }

    public static async Task<BitmapSource?> Load(IEnumerable<string> candidates, CancellationToken cancellation)
    {
        foreach (var address in candidates.Distinct())
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) continue;
            try
            {
                using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellation);
                response.EnsureSuccessStatusCode();
                const int limit = 10 * 1024 * 1024;
                if (response.Content.Headers.ContentLength > limit) continue;
                await using var input = await response.Content.ReadAsStreamAsync(cancellation);
                using var buffer = new MemoryStream();
                var chunk = new byte[81920];
                int count;
                while ((count = await input.ReadAsync(chunk, cancellation)) > 0)
                {
                    if (buffer.Length + count > limit) throw new InvalidDataException("Обложка превышает 10 МБ.");
                    buffer.Write(chunk, 0, count);
                }
                buffer.Position = 0;
                var image = new BitmapImage();
                image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 720; image.StreamSource = buffer; image.EndInit(); image.Freeze();
                cancellation.ThrowIfCancellationRequested();
                return image;
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { throw; }
            catch (Exception error) when (error is HttpRequestException or IOException or NotSupportedException or ArgumentException or OperationCanceledException or System.Runtime.InteropServices.COMException) { }
        }
        return null;
    }
}

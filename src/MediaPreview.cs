using System.Globalization;
using System.Text.Json;

namespace YtDlpDesktop;

public sealed record FormatChoice(string Id, string Label, bool HasAudio = false, bool IsVideo = true)
{
    public double? SizeBytes { get; init; }
    public bool Approximate { get; init; }
    public string Extension { get; init; } = "";
    public string VideoCodec { get; init; } = "";
    public string AudioCodec { get; init; } = "";
    public int Height { get; init; }
    public double Fps { get; init; }
    public string Summary { get; init; } = "";
    public override string ToString() => Label;
    public FormatChoice Display(bool advanced, bool automatic = false) => this with {
        Id = automatic ? "" : Id,
        Label = (automatic ? "Автоматически · " : "") + Summary + (advanced ? $" · {VideoCodec}/{AudioCodec} · ID {Id}" : "")
    };
}

public static class MediaPreview
{
    public static string Text(JsonElement value, string name) => value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var item) && item.ValueKind != JsonValueKind.Null ? item.ToString() : "";
    public static double? Number(JsonElement value, string name) => value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var item) && item.TryGetDoubleSafe(out var number) && double.IsFinite(number) && number >= 0 ? number : null;
    private static bool TryGetDoubleSafe(this JsonElement value, out double number)
    {
        number = 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out number);
    }
    public static string Size(double? bytes, bool approximate = false) => bytes is > 0
        ? (approximate ? "≈ " : "") + (bytes >= 1_000_000_000 ? (bytes.Value / 1_000_000_000).ToString("0.00", CultureInfo.InvariantCulture) + " GB" : (bytes.Value / 1_000_000).ToString("0.00", CultureInfo.InvariantCulture) + " MB")
        : "размер неизвестен";

    public static List<FormatChoice> Formats(JsonElement formats, double? duration)
    {
        var choices = new List<FormatChoice>();
        foreach (var format in formats.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object))
        {
            var id = Text(format, "format_id"); var vcodec = Text(format, "vcodec"); var acodec = Text(format, "acodec");
            var extension = Text(format, "ext");
            var video = vcodec != "none";
            var audio = acodec is not ("none" or "");
            if (id.Length == 0 || (!video && !audio) || extension is "mhtml" or "jpg" or "png") continue;
            var exact = Number(format, "filesize");
            var size = exact ?? Number(format, "filesize_approx");
            var bitrate = Number(format, "tbr") ?? Number(format, video ? "vbr" : "abr");
            if (!(size > 0) && bitrate > 0 && duration > 0) size = bitrate * 1000 / 8 * duration;
            var width = Number(format, "width"); var height = Number(format, "height"); var fps = Number(format, "fps");
            var resolution = width > 0 && height > 0 ? $"{width:0}x{height:0}" : Text(format, "resolution");
            if (resolution.Length == 0) resolution = video ? "разрешение неизвестно" : "аудио";
            var rate = video ? fps > 0 ? $" {fps:0.##}fps" : "" : bitrate > 0 ? $" {bitrate:0} kbps" : "";
            var language = Text(format, "language");
            var summary = $"{extension} {resolution}{rate}, {Size(size, exact == null)}" + (language.Length > 0 ? $" · {language}" : "");
            choices.Add(new(id, summary, audio, video) { SizeBytes = size, Approximate = exact == null,
                Extension = extension, VideoCodec = vcodec, AudioCodec = acodec, Height = (int)(height ?? 0), Fps = fps ?? 0, Summary = summary });
        }
        return choices;
    }

    public static FormatChoice? AutomaticVideo(IEnumerable<FormatChoice> videos, int preset) =>
        (preset is 0 or 5 ? videos.LastOrDefault(item => item.VideoCodec.StartsWith("avc1")) : null) ?? videos.LastOrDefault();
    public static FormatChoice? AutomaticAudio(IEnumerable<FormatChoice> audios, int preset) =>
        (preset is 0 or 5 ? audios.LastOrDefault(item => item.AudioCodec.StartsWith("mp4a")) : null) ?? audios.LastOrDefault();

    public static (double? Bytes, bool Approximate) CombinedSize(FormatChoice? video, FormatChoice? audio, DownloadMode mode)
    {
        if (mode == DownloadMode.AudioOnly) return (audio?.SizeBytes, audio?.Approximate ?? true);
        if (mode == DownloadMode.VideoOnly) return (video?.SizeBytes, true);
        if (video == null) return (null, true);
        if (mode == DownloadMode.Combined && video.HasAudio && (audio == null || audio.Id.Length == 0)) return (video.SizeBytes, video.Approximate);
        if (video.SizeBytes is not > 0 || audio?.SizeBytes is not > 0) return (null, true);
        return (video.SizeBytes + audio.SizeBytes, true);
    }
}

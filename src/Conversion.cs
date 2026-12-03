using System.IO;

namespace YtDlpDesktop;

public sealed record EncoderChoice(string Id, string Label)
{
    public override string ToString() => Label;
}

public sealed record Conversion(string Format = "", string Encoder = "", bool AudioOnly = false, bool Silent = false, bool Metadata = true, bool Cover = false)
{
    public static EncoderChoice[] EncoderChoices(string format) => Encoders(format).Select(id => new EncoderChoice(id, id switch {
        "libx264" => "H.264 / AVC (CPU, x264)", "libx265" => "H.265 / HEVC (CPU, x265)",
        "libsvtav1" => "AV1 (CPU, SVT-AV1)", "libvpx-vp9" => "VP9 (CPU, libvpx)", "mpeg4" => "MPEG-4 Part 2 (AVI)",
        _ => id.Replace("h264_", "H.264 / ").Replace("hevc_", "H.265 / ").Replace("av1_", "AV1 / ").Replace("nvenc", "NVIDIA NVENC").Replace("qsv", "Intel QSV").Replace("amf", "AMD AMF")
    })).ToArray();
    public static readonly string[] VideoFormats = ["Исходный", "mp4", "mkv", "webm", "avi", "mov"];
    public static readonly string[] AudioFormats = ["Исходный", "mp3", "wav", "aac", "m4a", "flac", "opus", "ogg", "webm"];
    public static string[] Encoders(string format) => format switch {
        "webm" => ["Автоматически", "libvpx-vp9", "libsvtav1"],
        "avi" => ["Автоматически", "mpeg4"],
        _ => ["Автоматически", "libx264", "libx265", "libsvtav1", "h264_nvenc", "hevc_nvenc", "av1_nvenc", "h264_qsv", "hevc_qsv", "av1_qsv", "h264_amf", "hevc_amf", "av1_amf"]
    };
    public bool Required => Format.Length > 0 || Encoder.Length > 0 || Silent;
    public string Extension(string source) => Format.Length > 0 ? Format : Encoder.Length > 0 ? "mkv" : Path.GetExtension(source).TrimStart('.');
    public List<string> Arguments(string source, string destination)
    {
        if (Format.Length > 0 && !(AudioOnly ? AudioFormats : VideoFormats).Contains(Format))
            throw new ArgumentException("Формат не подходит для выбранного режима.");
        if (!AudioOnly && Encoder.Length > 0 && !Encoders(Format).Contains(Encoder))
            throw new ArgumentException("Кодировщик несовместим с контейнером.");
        var args = new List<string> { "-nostdin", "-y", "-i", source, "-map_metadata", Metadata ? "0" : "-1" };
        if (AudioOnly)
        {
            var audioEncoder = Format switch {
                "mp3" => "libmp3lame", "wav" => "pcm_s16le", "aac" or "m4a" => "aac",
                "flac" => "flac", "webm" or "opus" => "libopus", "ogg" => "libvorbis", _ => "copy" };
            // yt-dlp may already have converted an MP3 fragment or embedded its cover.
            if (Format.Length > 0 && Path.GetExtension(source).Equals("." + Format, StringComparison.OrdinalIgnoreCase)) audioEncoder = "copy";
            args.AddRange(["-map", "0:a:0", "-c:a", audioEncoder]);
            if (Cover) args.AddRange(["-map", "0:v?", "-c:v", "copy", "-disposition:v", "attached_pic"]);
            else args.Add("-vn");
            if (Format == "mp3") args.AddRange(["-q:a", "0"]);
        }
        else
        {
            var encoder = Encoder.Length > 0 ? Encoder : Format switch { "webm" => "libvpx-vp9", "avi" => "mpeg4", "" => "copy", _ => "libx264" };
            args.AddRange(["-map", "0:v:0", "-c:v", encoder]);
            if (encoder is "libx264" or "libx265") args.AddRange(["-crf", "20", "-preset", "medium", "-pix_fmt", "yuv420p"]);
            if (encoder == "libsvtav1") args.AddRange(["-crf", "28", "-preset", "8"]);
            if (Silent) args.Add("-an");
            else args.AddRange(["-map", "0:a:0?", "-c:a", Format switch { "webm" => "libopus", "avi" => "libmp3lame", "" => "copy", _ => "aac" }]);
        }
        args.Add(destination);
        return args;
    }
}

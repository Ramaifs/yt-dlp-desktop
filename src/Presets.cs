namespace YtDlpDesktop;

public enum DownloadMode { Combined, VideoOnly, AudioOnly, Separate }
public sealed record MediaOptions(string VideoDirectory, string AudioDirectory, string VideoFormat = "", string AudioFormat = "", DownloadMode Mode = DownloadMode.Combined, bool VideoHasAudio = false);
public sealed record MediaCommand(List<string> Arguments, bool RemoveAudio, string Label);
public sealed record PresetChoice(int Code, string Label)
{
    public override string ToString() => Label;
}

public static class Presets
{
    public static readonly string[] Names = ["MP4 (H.264 / AAC)", "Исходное видео", "Исходное аудио", "MP3 с метаданными и обложкой", "MP3 без метаданных", "Фрагмент видео", "Список форматов", "Диагностика", "Фрагмент MP3"];
    public static IEnumerable<PresetChoice> Choices(bool advanced) => new[] { 1, 2, 5, 8, 6, 7 }
        .Where(code => advanced || code < 6 || code == 8).Select(code => new PresetChoice(code, Names[code]));

    public static IReadOnlyList<MediaCommand> Commands(int preset, string url, string section, string indices, MediaOptions options)
    {
        var fragment = preset == 5;
        if (preset == 5) preset = 1;
        if (preset == 8)
        {
            var audio = Build(4, url, options.AudioFormat, section, indices, options.AudioDirectory, clip: true);
            return [new(audio, false, "Аудио · фрагмент MP3")];
        }
        if (preset >= 6) return [new(Build(preset, url, "", section, indices), false, Names[preset])];
        if (options.Mode == DownloadMode.Separate)
        {
            var video = Build(preset is 2 or 3 or 4 ? 0 : preset, url, options.VideoFormat, section, indices, options.VideoDirectory, true, clip: fragment);
            var audio = Build(preset is 2 or 3 or 4 ? preset : 2, url, options.AudioFormat, section, indices, options.AudioDirectory, clip: fragment);
            video[video.IndexOf("-o") + 1] = "%(title)s [video].%(ext)s";
            audio[audio.IndexOf("-o") + 1] = "%(title)s [audio].%(ext)s";
            return [new(video, true, "Видео без звука"), new(audio, false, "Аудио отдельно")];
        }
        if (options.Mode == DownloadMode.VideoOnly && preset is 2 or 3 or 4) preset = 0;
        if (options.Mode == DownloadMode.AudioOnly || preset is 2 or 3 or 4)
            return [new(Build(preset is 2 or 3 or 4 ? preset : 2, url, options.AudioFormat, section, indices, options.AudioDirectory, clip: fragment), false, "Аудио")];
        var format = options.VideoFormat;
        if (options.Mode == DownloadMode.Combined)
        {
            if (options.VideoFormat.Length > 0 && (!options.VideoHasAudio || options.AudioFormat.Length > 0))
                format = options.VideoFormat + "+" + (options.AudioFormat.Length > 0 ? options.AudioFormat : "ba") + "/" + options.VideoFormat;
            else if (options.VideoFormat.Length == 0 && options.AudioFormat.Length > 0)
                format = "bv*+" + options.AudioFormat + "/b";
        }
        return [new(Build(preset, url, format, section, indices, options.VideoDirectory, options.Mode == DownloadMode.VideoOnly, clip: fragment), options.Mode == DownloadMode.VideoOnly, "Видео")];
    }

    public static List<string> Build(int preset, string url, string format, string section, string indices, string directory = "", bool videoOnly = false, bool clip = false)
    {
        var args = new List<string> { "--ignore-config", "--encoding", "utf-8" };
        if (preset >= 6)
            args.AddRange(preset == 6 ? ["--list-formats"] : new[] { "--verbose", "--simulate" });
        else
        {
            args.AddRange(["--newline", "--progress", "--no-simulate", "--print", "after_move:GUI_FILE:%(filepath)j",
                "--progress-template", "download:GUI_PROGRESS:%(progress._percent_str)s %(progress._speed_str)s ETA %(progress._eta_str)s",
                "--ignore-errors", "-o", "%(title)s.%(ext)s", "-P", directory.Length > 0 ? directory : preset is 2 or 3 or 4 ? "./UserOutput/Music" : "./UserOutput/Video"]);
            if (preset is 0 or 5)
                args.AddRange(["-f", "bv*[vcodec^=avc1]+ba[acodec^=mp4a]/b[vcodec^=avc1]/bv*+ba/b", "--remux-video", "mp4"]);
            if (videoOnly) args.AddRange(["-f", "bv/b"]);
            if (preset == 2) args.AddRange(["-f", "bestaudio/b", "-x", "--audio-format", "best"]);
            if (preset is 3 or 4)
            {
                args.AddRange(["-f", "bestaudio/b", "-x", "--audio-format", "mp3", "--audio-quality", "0"]);
                if (preset == 3) args.AddRange(["--add-metadata", "--embed-thumbnail", "--convert-thumbnails", "jpg"]);
            }
            if (format.Length > 0) args.AddRange(["-f", format]);
            if (preset == 5 || clip)
            {
                var times = section.Split('-');
                if (times.Length != 2 || !TimeSpan.TryParse(times[0], out var begin) || !TimeSpan.TryParse(times[1], out var end) || begin < TimeSpan.Zero || end <= begin)
                    throw new ArgumentException("Укажите фрагмент в виде 00:00:15-00:00:25 с концом после начала.");
                args.AddRange(["--download-sections", "*" + section]);
            }
        }
        if (indices.Length > 0) args.AddRange(["--yes-playlist", "--playlist-items", indices]);
        else args.Add("--no-playlist");
        args.AddRange(["--", url]);
        return args;
    }
}

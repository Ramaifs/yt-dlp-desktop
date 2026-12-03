using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Collections.ObjectModel;
using System.Reflection;
using YtDlpDesktop;

internal static class Program
{
    private static int assertions;
    private static string root = "";
    private static string tools = "";
    private static readonly List<string> evidence = new();
    private static void Check(bool value, string label)
    {
        if (!value) throw new Exception(label);
        assertions++; evidence.Add("PASS " + label); Console.WriteLine(evidence[^1]);
    }
    [STAThread]
    private static void Main(string[] args)
    {
        root = Path.GetFullPath(args[0]); tools = Path.Combine(root, "builds/yt-dlp-desktop-win-x64/tools");
        var temp = Path.Combine(root, "builds/check-temp"); Directory.CreateDirectory(temp);
        Environment.SetEnvironmentVariable("TEMP", temp); Environment.SetEnvironmentVariable("TMP", temp);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) => {
            try { if (args.Contains("--youtube-only")) await CheckYouTube(); else if (args.Contains("--preview-only")) await CheckPreviewOnly(); else if (args.Contains("--ui-only")) await CheckWindow(); else await Run(); Console.WriteLine($"{assertions} checks passed"); }
            catch (Exception error) { evidence.Add(error.ToString()); Console.WriteLine(error); Environment.ExitCode = 1; }
            finally { File.WriteAllLines(Path.Combine(root, args.Contains("--youtube-only") ? "builds/youtube-1.3-app-results.txt" : "builds/check-results.txt"), evidence); app.Shutdown(); }
        };
        app.Run();
    }
    private static async Task<ProcessResult> Tool(string name, IEnumerable<string> args, string dir)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        return await Runner.Run(Path.Combine(tools, name == "yt-dlp" ? "yt-dlp/yt-dlp.exe" : name + ".exe"), args, dir, null, timeout.Token);
    }
    private static async Task Run()
    {
        var values = new[] { "", "кириллица и пробелы", "C:\\path with spaces\\", "a\\\"b", "%(title)s.%(ext)s", "&" };
        Check(CommandLine.Parse(CommandLine.Display(values)).SequenceEqual(values), "Windows quoting round trip");
        Check(CommandLine.Parse("\"C:\\old folder\\yt-dlp.exe\" -P \"./Музыка\" URL").SequenceEqual(new[] { "-P", "./Музыка", "URL" }), "Legacy executable and relative Cyrillic path");
        var cookie = "# Netscape HTTP Cookie File\r\n#HttpOnly_.youtube.com\tTRUE\t/\tTRUE\t0\tsid\tfixture\r\n";
        Check(Cookies.Normalize(cookie).EndsWith("fixture\n"), "Netscape normalization including HttpOnly");
        var rejected = false;
        try { Cookies.Normalize("# Netscape HTTP Cookie File\ninvalid"); } catch (InvalidDataException) { rejected = true; }
        Check(rejected, "Malformed cookie rejected");
        var work = Path.Combine(root, "builds/проверка " + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(work);
        var updateTools = Path.Combine(work, "update-tools"); Directory.CreateDirectory(updateTools);
        var updateZip = Path.Combine(root, "builds/downloads/yt-dlp_win.zip");
        var updateHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(updateZip)));
        await ToolUpdater.InstallArchive(updateTools, updateZip, updateHash, CancellationToken.None);
        Check(File.Exists(Path.Combine(updateTools, "yt-dlp/yt-dlp.exe")), "Verified updater installs folder distribution");
        await ToolUpdater.InstallArchive(updateTools, updateZip, updateHash, CancellationToken.None);
        Check(!Directory.Exists(Path.Combine(updateTools, "yt-dlp.previous")), "Updater replaces existing distribution and removes backup");
        var hashRejected = false;
        try { await ToolUpdater.InstallArchive(updateTools, updateZip, "bad-hash", CancellationToken.None); }
        catch (InvalidDataException) { hashRejected = true; }
        Check(hashRejected && File.Exists(Path.Combine(updateTools, "yt-dlp/yt-dlp.exe")), "Updater rejects bad hash while preserving installed tool");
        var cookiePath = Path.Combine(work, "cookies.txt"); File.WriteAllText(cookiePath, cookie);
        string copy;
        using (var lease = new CookieLease(new(File: cookiePath)))
        {
            copy = lease.Arguments[1]; Check(copy != cookiePath && File.Exists(copy), "Cookie operation has private copy");
            File.WriteAllText(copy, "rewritten");
        }
        Check(!File.Exists(copy) && File.ReadAllText(cookiePath) == cookie, "Cookie copy removed and original preserved");
        Check(Diagnostics.Hint("Sign in to confirm you're not a bot").Contains("проверки"), "Login hint");
        Check(Diagnostics.Hint("DPAPI cookie database").Contains("профиль"), "Browser profile hint");
        Check(Diagnostics.Hint("EJS challenge").Contains("Deno"), "EJS hint");
        Check(Diagnostics.Hint("connection timed out").Contains("сети"), "Network hint");

        var media = Path.Combine(work, "fixture.mp4");
        var generation = await Tool("ffmpeg", ["-y", "-f", "lavfi", "-i", "color=c=blue:s=320x180:r=24", "-f", "lavfi", "-i", "sine=frequency=440", "-t", "4", "-c:v", "libx264", "-c:a", "aac", "-movflags", "+faststart", media], work);
        Check(generation.ExitCode == 0, "Generate four-second H264/AAC fixture");
        Check((await Tool("ffmpeg", ["-y", "-i", media, "-frames:v", "1", Path.Combine(work, "cover.jpg")], work)).ExitCode == 0, "Generate cover fixture");
        Check((await Tool("ffmpeg", ["-y", "-i", media, "-vn", "-c:a", "copy", Path.Combine(work, "fixture.m4a")], work)).ExitCode == 0, "Generate audio-only fixture");
        File.WriteAllText(Path.Combine(work, "index.html"), "<html><head><title>Тестовое видео</title><meta property=\"og:image\" content=\"/cover.jpg\"></head><body><video controls src=\"/fixture.mp4\"></video></body></html>");
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
        var start = new ProcessStartInfo("python") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = work };
        foreach (var arg in new[] { "-m", "http.server", port.ToString(), "--bind", "127.0.0.1" }) start.ArgumentList.Add(arg);
        using var server = Process.Start(start)!;
        try
        {
            await Task.Delay(700);
            var url = $"http://127.0.0.1:{port}/index.html";
            var audioUrl = $"http://127.0.0.1:{port}/audio.html";
            File.WriteAllText(Path.Combine(work, "audio.html"), $"<html><head><title>Тестовая музыка</title><meta property=\"og:image\" content=\"http://127.0.0.1:{port}/cover.jpg\"></head><body><audio controls src=\"/fixture.m4a\"></audio></body></html>");
            var common = new[] { "--ffmpeg-location", Path.Combine(tools, "ffmpeg.exe"), "--js-runtimes", "deno:" + Path.Combine(tools, "deno.exe") };
            var preview = await Tool("yt-dlp", common.Concat(["--ignore-config", "--dump-single-json", "--skip-download", "--flat-playlist", "--", url]), work);
            Check(preview.ExitCode == 0, "Real yt-dlp JSON preview against local HTTP fixture");
            using var json = JsonDocument.Parse(preview.Output);
            Check(json.RootElement.GetProperty("formats").GetArrayLength() > 0, "Preview provides formats");
            var exactFormat = json.RootElement.GetProperty("formats")[0].GetProperty("format_id").GetString()!;
            File.WriteAllText(Path.Combine(work, "playlist.html"), "<html><head><title>Playlist fixture</title></head><body>" + string.Concat(Enumerable.Range(1, 120).Select(i => $"<video src=\"/fixture.mp4?item={i}\"></video>")) + "</body></html>");
            var playlistUrl = $"http://127.0.0.1:{port}/playlist.html";
            foreach (var page in new[] { "1:50", "51:100" })
            {
                var pageResult = await Tool("yt-dlp", common.Concat(["--ignore-config", "--dump-single-json", "--skip-download", "--flat-playlist", "--playlist-items", page, "--", playlistUrl]), work);
                using var pageJson = JsonDocument.Parse(pageResult.Output);
                Check(pageJson.RootElement.GetProperty("entries").GetArrayLength() == 50, "Playlist page " + page + " contains fifty entries");
            }
            Check(Presets.Build(1, playlistUrl, "", "", "3,51").Contains("3,51"), "Selected playlist positions retained in command");
            var image = await ThumbnailLoader.Load([$"http://127.0.0.1:{port}/missing.jpg", $"http://127.0.0.1:{port}/cover.jpg"], CancellationToken.None);
            Check(image != null && image.IsFrozen && image.PixelWidth > 0, "Thumbnail bytes decoded with fallback and retained after HTTP stream closes");
            await CheckPreview(url, playlistUrl);
            foreach (var preset in new[] { 0, 3, 5 })
            {
                var directory = Path.Combine(work, "preset" + preset); Directory.CreateDirectory(directory);
                var result = await Tool("yt-dlp", common.Concat(Presets.Build(preset, preset == 3 ? audioUrl : url, preset == 0 ? exactFormat : "", "00:00:01-00:00:03", "")), directory);
                File.WriteAllText(Path.Combine(directory, "process.log"), result.Output + result.Error);
                Check(result.ExitCode == 0 && result.Output.Contains("GUI_FILE:"), "Preset " + Presets.Names[preset] + " reports final path");
                var output = Directory.GetFiles(directory, "*.*", SearchOption.AllDirectories).First(f => f.EndsWith(preset == 3 ? ".mp3" : ".mp4"));
                var probe = await Tool("ffprobe", ["-v", "error", "-show_streams", "-of", "json", output], directory);
                Check(probe.ExitCode == 0, "ffprobe accepts preset " + preset + " output");
                if (preset == 3) Check(probe.Output.Contains("\"attached_pic\": 1"), "MP3 embeds fixture cover");
            }
            var queue = new DownloadQueue(Application.Current.Dispatcher);
            var job = new DownloadJob { Name = "Fixture", Executable = Path.Combine(tools, "yt-dlp/yt-dlp.exe"), Arguments = common.Concat(Presets.Build(1, url, "", "", "")).ToArray(), WorkingDirectory = work, Cookies = new(File: cookiePath) };
            queue.Add(job);
            queue.Add(new DownloadJob { Name = "Next", Executable = Path.Combine(tools, "deno.exe"), Arguments = ["eval", "console.log('second job')"], WorkingDirectory = work, Cookies = new() });
            while (queue.Busy) await Task.Delay(50);
            Check(job.Status == "Готово" && job.Files.Count > 0 && queue.Jobs[1].Status == "Готово", "Sequential queue completes and records actual output");
            queue.Add(new DownloadJob { Name = "Cancel FFmpeg", Executable = Path.Combine(tools, "ffmpeg.exe"), Arguments = ["-re", "-f", "lavfi", "-i", "sine=frequency=440", "-t", "120", "-f", "null", "-"], WorkingDirectory = work, Cookies = new() });
            await Task.Delay(500); queue.Cancel(queue.Jobs[^1]);
            while (queue.Busy) await Task.Delay(50);
            Check(queue.Jobs[^1].Status == "Отменено", "Cancel active FFmpeg process");
            queue.Retry(queue.Jobs[1]); while (queue.Busy) await Task.Delay(50);
            Check(queue.Jobs[^1].Status == "Готово", "Retry terminal queue job");
            var partialScript = "console.log('GUI_FILE:' + JSON.stringify(" + JsonSerializer.Serialize(media) + ")); console.error('ERROR: fixture item unavailable'); Deno.exit(1);";
            queue.Add(new DownloadJob { Name = "Partial", Executable = Path.Combine(tools, "deno.exe"), Arguments = ["eval", partialScript], WorkingDirectory = work, Cookies = new() });
            while (queue.Busy) await Task.Delay(50);
            Check(queue.Jobs[^1].Status == "Частично готово" && queue.Jobs[^1].Files.Count == 1, "Partial failure retains successful output");
            var outputs = new MediaOptions(Path.Combine(work, "Видео отдельно"), Path.Combine(work, "Аудио отдельно"), Mode: DownloadMode.Separate);
            var separate = Presets.Commands(0, url, "", "", outputs);
            var splitJobs = separate.Select(command => new DownloadJob { Name = command.Label, Executable = Path.Combine(tools, "yt-dlp/yt-dlp.exe"), Arguments = common.Concat(command.Arguments).ToArray(), WorkingDirectory = work, Cookies = new(), RemoveAudio = command.RemoveAudio, FfmpegExecutable = Path.Combine(tools, "ffmpeg.exe") }).ToArray();
            foreach (var split in splitJobs) queue.Add(split);
            while (queue.Busy) await Task.Delay(50);
            Check(splitJobs.All(split => split.Status == "Готово" && split.Files.Count == 1), "Separate mode produces two successful jobs from muxed source");
            var videoProbe = await Tool("ffprobe", ["-v", "error", "-show_streams", "-of", "json", splitJobs[0].Files.Single()], work);
            var audioProbe = await Tool("ffprobe", ["-v", "error", "-show_streams", "-of", "json", splitJobs[1].Files.Single()], work);
            using var silentInfo = JsonDocument.Parse(videoProbe.Output);
            using var audioInfo = JsonDocument.Parse(audioProbe.Output);
            Check(silentInfo.RootElement.GetProperty("streams").EnumerateArray().All(stream => stream.GetProperty("codec_type").GetString() == "video"), "Saved video contains no audio stream");
            Check(audioInfo.RootElement.GetProperty("streams").EnumerateArray().All(stream => stream.GetProperty("codec_type").GetString() == "audio"), "Saved audio contains no video stream");
            Check(Path.GetDirectoryName(splitJobs[0].Files.Single()) == Path.GetFullPath(outputs.VideoDirectory) && Path.GetDirectoryName(splitJobs[1].Files.Single()) == Path.GetFullPath(outputs.AudioDirectory), "Each media file is saved to its own selected directory");
            queue.Retry(splitJobs[0]); while (queue.Busy) await Task.Delay(50);
            Check(queue.Jobs[^1].RemoveAudio && queue.Jobs[^1].Status == "Готово", "Retry retains silent-video processing");
            var sameFolder = Presets.Commands(0, url, "", "", new(work, work, Mode: DownloadMode.Separate));
            Check(sameFolder[0].Arguments[sameFolder[0].Arguments.IndexOf("-o") + 1] != sameFolder[1].Arguments[sameFolder[1].Arguments.IndexOf("-o") + 1], "Separate output names remain distinct when both folders match");
            Check(Presets.Commands(5, url, "00:00:01-00:00:03", "", outputs).All(command => command.Arguments.Contains("--download-sections")), "Fragment boundaries apply to both separate jobs");
        }
        finally { if (!server.HasExited) { server.Kill(true); await server.WaitForExitAsync(); } }
        await CheckWindow();
    }

    private static IEnumerable<T> Controls<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is T match) yield return match;
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
            foreach (var control in Controls<T>(child)) yield return control;
    }

    private static void Render(Window window, string filename)
    {
        window.UpdateLayout();
        var visual = (FrameworkElement)window.Content;
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)visual.ActualWidth, (int)visual.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var image = File.Create(Path.Combine(root, "builds", filename)); encoder.Save(image);
    }

    private static async Task CheckWindow()
    {
        Check(JsonSerializer.Deserialize<Settings>("{}")!.FollowSystemTheme, "Older settings and first launch follow Windows theme");
        Check(!JsonSerializer.Deserialize<Settings>("{}")!.AdvancedSettings && JsonSerializer.Deserialize<Settings>("{}")!.PlaylistPageSize == 50, "Legacy settings default to basic mode and fifty-track pages");
        var legacy = JsonSerializer.Deserialize<Settings>("{\"WorkingDirectory\":\"D:\\\\legacy\"}")!;
        Check(legacy.VideoPath.EndsWith("Video") && legacy.AudioPath.EndsWith("Music"), "Separate directory defaults preserve legacy working folder");
        var window = new MainWindow();
        window.Show();
        await Task.Delay(400);
        Check(window.IsLoaded && window.Content is System.Windows.Controls.TabControl tabs && tabs.Items.Count == 4, "WPF main window starts with four application tabs");
        var navigation = (System.Windows.Controls.TabControl)window.Content;
        Check(navigation.Items.Cast<TabItem>().Select(tab => tab.Header).SequenceEqual(new[] { "Загрузка", "Очередь", "Команды", "Настройки" }), "Queue follows downloads and Cookies is inside settings");
        var themes = Controls<System.Windows.Controls.ComboBox>(navigation).First(control => control.Items.Cast<object>().SequenceEqual(new[] { "Как в Windows", "Светлая", "Тёмная" }));
        themes.SelectedIndex = 1;
        Render(window, "window-light.png");
        themes.SelectedIndex = 2;
        Check(Settings.Load().Theme == "Dark", "Theme choice saved through UI selector");
        Check(((System.Windows.Media.SolidColorBrush)window.Background).Color.ToString() == "#FF101413", "Dark theme updates live window background");
        Render(window, "window-dark.png");
        navigation.SelectedIndex = 3;
        await Task.Delay(50); Render(window, "components-dark.png");
        navigation.SelectedIndex = 1;
        await Task.Delay(50); Render(window, "queue-dark.png");
        window.Close(); await Task.Delay(200);
        window = new MainWindow(); window.Show(); await Task.Delay(200);
        Check(((System.Windows.Media.SolidColorBrush)window.Background).Color.ToString() == "#FF101413", "Dark theme restored after window restart");
        navigation = (System.Windows.Controls.TabControl)window.Content;
        themes = Controls<System.Windows.Controls.ComboBox>(navigation).First(control => control.Items.Cast<object>().SequenceEqual(new[] { "Как в Windows", "Светлая", "Тёмная" }));
        themes.SelectedIndex = 0;
        Check(Settings.Load().FollowSystemTheme && ((System.Windows.Media.SolidColorBrush)window.Background).Color.ToString() == (ThemePalette.SystemIsDark() ? "#FF101413" : "#FFF6F8F7"), "System theme preference is saved and matches Windows");
        ThemePalette.Apply(window.Resources, ThemePalette.SystemIsDark() ? "Light" : "Dark");
        typeof(MainWindow).GetMethod("SystemPreferencesChanged", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [window, new Microsoft.Win32.UserPreferenceChangedEventArgs(Microsoft.Win32.UserPreferenceCategory.General)]);
        await Task.Delay(50);
        Check(((System.Windows.Media.SolidColorBrush)window.Background).Color.ToString() == (ThemePalette.SystemIsDark() ? "#FF101413" : "#FFF6F8F7"), "System preference event reapplies Windows theme without restart");
        themes.SelectedIndex = 1;
        Check(Settings.Load().Theme == "Light", "Light theme can be restored and saved");
        var mode = Field<ComboBox>(window, "downloadMode"); var presetChoice = Field<ComboBox>(window, "preset");
        var advanced = Field<CheckBox>(window, "advanced"); advanced.IsChecked = false;
        Check(presetChoice.Items.Cast<PresetChoice>().Select(item => item.Code).SequenceEqual(new[] { 0, 3, 4, 1, 2, 5 }), "Basic Format order puts MP3 above original formats and hides diagnostics");
        var technical = Controls<Button>(navigation).Where(button => button.Content is "Команда в редактор" or "Копировать команду").ToArray();
        Check(technical.Length == 2 && technical.All(button => button.Visibility == Visibility.Collapsed), "Command export buttons are hidden by default");
        using (var media = JsonDocument.Parse("""
            {"title":"Выделяемое название", "description":"Описание видео для копирования", "duration":120, "filesize":170430000,
             "formats":[
              {"format_id":"a128","ext":"m4a","resolution":"audio only","vcodec":"none","acodec":"mp4a","abr":128,"filesize":1000000},
              {"format_id":"v1080","ext":"webm","width":1920,"height":1080,"fps":60,"vcodec":"vp9","acodec":"none","filesize":169430000},
              {"format_id":"v1440","ext":"mp4","width":2560,"height":1440,"fps":60,"vcodec":"avc1","acodec":"none","tbr":1000},
              {"format_id":"storyboard","ext":"mhtml","vcodec":"none","acodec":"none"}]}
            """))
        {
            await (Task)typeof(MainWindow).GetMethod("ShowMedia", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [media.RootElement, "https://example.org/video", CancellationToken.None])!;
        }
        var video = Field<ComboBox>(window, "videoFormat"); var audio = Field<ComboBox>(window, "audioFormat");
        Check(video.Items.Count == 3 && audio.Items.Count == 2 && presetChoice.Items.Count == 6, "Source streams live in separate selectors and exclude storyboards");
        Check(video.Items.Cast<FormatChoice>().Any(item => item.Label.Contains("webm 1920x1080 60fps, 169.43 MB")) && video.SelectedItem!.ToString()!.Contains("2560x1440 60fps"), "Basic stream labels and automatic selection show extension resolution FPS and size");
        Check(video.Items.Cast<FormatChoice>().All(item => !item.Label.Contains("ID ")), "Basic stream labels hide technical IDs");
        Check(Field<TextBox>(window, "title").IsReadOnly && Field<TextBox>(window, "description").Text.Contains("копирования") && Field<TextBlock>(window, "sourceSize").Text.Contains("170.43 MB"), "Preview includes selectable title description and source size");
        Render(window, "preview-1.3-basic.png");
        var downloadScroll = Controls<ScrollViewer>((DependencyObject)((TabItem)navigation.Items[0]).Content).First();
        downloadScroll.ScrollToVerticalOffset(550); await Task.Delay(30);
        Render(window, "streams-1.3-basic.png");
        downloadScroll.ScrollToHome();
        PickPreset(presetChoice, 1);
        video.SelectedItem = video.Items.Cast<FormatChoice>().First(item => item.Id == "v1080");
        var selectedCommands = (IReadOnlyList<MediaCommand>)typeof(MainWindow).GetMethod("FormCommands", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, ["https://example.org/video"])!;
        Check(selectedCommands[0].Arguments.Contains("v1080+ba/v1080") && !selectedCommands[0].Arguments.Contains("--remux-video") && selectedCommands[0].Arguments.Contains("--no-playlist"), "Exact source video from stream selector is used in single-video command");
        Check(Field<TextBlock>(window, "outputSize").Text.Contains("170.43 MB"), "Output estimate combines selected video and audio sizes");
        var selectedTracks = Field<ObservableCollection<PlaylistEntry>>(window, "entries");
        foreach (var index in Enumerable.Range(1, 3)) selectedTracks.Add(new PlaylistEntry { Index = index, Title = "Track " + index, Url = "https://example.org/video/" + index });
        typeof(MainWindow).GetField("playlistMode", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(window, true);
        typeof(MainWindow).GetField("focusedIndex", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(window, 1);
        var batch = (IReadOnlyList<MediaCommand>)typeof(MainWindow).GetMethod("FormCommands", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, ["https://example.org/playlist"])!;
        Check(batch.Count == 3 && batch[0].Arguments.Contains("v1080+ba/v1080") && !batch[1].Arguments.Contains("v1080+ba/v1080") && batch.All(command => command.Arguments.Contains("--no-playlist")), "Batch keeps exact stream ID on its own track and downloads each selected URL once");
        selectedTracks.Clear();
        typeof(MainWindow).GetField("playlistMode", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(window, false);
        typeof(MainWindow).GetField("focusedIndex", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(window, 0);
        advanced.IsChecked = true;
        Check(presetChoice.Items.Cast<PresetChoice>().Select(item => item.Code).SequenceEqual(new[] { 0, 3, 4, 1, 2, 5, 6, 7 }) && technical.All(button => button.Visibility == Visibility.Visible), "Advanced toggle reveals both diagnostic presets and command buttons");
        Check(video.Items.Cast<FormatChoice>().Any(item => item.Id == "v1080" && item.Label.Contains("ID v1080")) && ((FormatChoice)video.SelectedItem).Id == "v1080", "Advanced labels add codecs and IDs without losing selected stream");
        Render(window, "preview-1.3-advanced.png");
        downloadScroll.ScrollToVerticalOffset(550); await Task.Delay(30);
        Render(window, "streams-1.3-advanced.png");
        downloadScroll.ScrollToHome();
        PickPreset(presetChoice, 7); advanced.IsChecked = false;
        Check(((PresetChoice)presetChoice.SelectedItem).Code == 0 && technical.All(button => button.Visibility == Visibility.Collapsed), "Disabling advanced mode safely replaces hidden diagnostic preset");
        PickPreset(presetChoice, 3);
        Check(Field<TextBlock>(window, "outputSize").Text.Contains("неизвестен до преобразования"), "MP3 estimate does not claim exact VBR output size");
        mode.SelectedIndex = 1;
        Check(((PresetChoice)presetChoice.SelectedItem).Code == 0 && mode.SelectedIndex == 1, "Video-only mode replaces incompatible audio preset");
        typeof(MainWindow).GetMethod("ResetFormats", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
        Check(video.Items.Count == 1 && audio.Items.Count == 1 && presetChoice.Items.Count == 6, "Changing URL clears source streams while keeping basic presets");
        var logJob = new DownloadJob { Name = "Log test", Executable = "unused", Arguments = [], WorkingDirectory = root, Cookies = new() };
        for (var i = 0; i < 100; i++) logJob.AddLog(i + new string('x', 200));
        Check(string.Join(Environment.NewLine, logJob.Log).Length <= 5000 && logJob.Log[^1].StartsWith("99") && !logJob.Log[0].StartsWith("0x"), "Queue log keeps recent text within 5000 characters");
        logJob.AddLog(new string('z', 12000));
        Check(string.Join(Environment.NewLine, logJob.Log).Length <= 5000 && logJob.Log[^1].Length == 5000, "Single oversized log line is bounded too");
        var boundedQueue = Field<DownloadQueue>(window, "queue"); boundedQueue.Jobs.Add(logJob);
        Field<DataGrid>(window, "jobs").SelectedItem = logJob;
        navigation.SelectedIndex = 1;
        for (var i = 0; i < 50; i++) logJob.AddLog($"line {i}\n");
        typeof(MainWindow).GetMethod("RefreshLog", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
        await window.Dispatcher.InvokeAsync(() => window.UpdateLayout(), System.Windows.Threading.DispatcherPriority.ContextIdle);
        var logView = Field<TextBox>(window, "log");
        Check(logView.Text.Length <= 5000 && logView.VerticalOffset + logView.ViewportHeight >= logView.ExtentHeight - 1, "Queue console displays bounded text and automatically scrolls to bottom");
        var errorJob = new DownloadJob { Name = "Early error", Executable = "python", Arguments = ["-c", "print('ERROR: early failure'); print('x'*6000); print('recent output')"], WorkingDirectory = root, Cookies = new() };
        boundedQueue.Add(errorJob); while (boundedQueue.Busy) await Task.Delay(20);
        Check(errorJob.Status == "Ошибка" && !errorJob.Log.Any(line => line.Contains("early failure")), "Error status survives removal of the original error line from bounded log");
        navigation.SelectedIndex = 0;
        mode.SelectedIndex = 3;
        Field<TextBox>(window, "videoDirectory").Text = Path.Combine(root, "builds", "chosen-video");
        Field<TextBox>(window, "audioDirectory").Text = Path.Combine(root, "builds", "chosen-audio");
        var commands = (IReadOnlyList<MediaCommand>)typeof(MainWindow).GetMethod("FormCommands", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, ["https://example.org/video"] )!;
        Check(commands.Count == 2 && commands[0].RemoveAudio && commands[0].Arguments.Contains(Path.Combine(root, "builds", "chosen-video")) && commands[1].Arguments.Contains(Path.Combine(root, "builds", "chosen-audio")), "Main form generates separate commands for independently chosen folders");
        window.Width = 940; window.Height = 650; window.UpdateLayout();
        Render(window, "window-compact.png");
        var enqueue = Controls<System.Windows.Controls.Button>(navigation).First(button => (button.Content as string) == "Добавить в очередь");
        var position = enqueue.TransformToAncestor(window).Transform(new Point(0, 0));
        Check(position.Y > 0 && position.Y + enqueue.ActualHeight < window.ActualHeight, "Download action stays visible at minimum window size");
        Check(Controls<Expander>(navigation).Count() >= 7, "Category and media-format instructions are available in application");
        await CheckPlaylist(window);
        window.Close();
        await Task.Delay(200);
        Check(Settings.Load().VideoDirectory.EndsWith("chosen-video") && Settings.Load().AudioDirectory.EndsWith("chosen-audio"), "Independent media directories persist on close");
    }

    private static void PickPreset(ComboBox choice, int code) => choice.SelectedItem = choice.Items.Cast<PresetChoice>().First(item => item.Code == code);

    private static T Field<T>(MainWindow window, string name) => (T)typeof(MainWindow).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;

    private static async Task CheckYouTube()
    {
        var window = new MainWindow(); window.Show();
        var settings = Field<Settings>(window, "settings"); settings.PlaylistPageSize = 3;
        foreach (var name in new[] { "yt-dlp", "ffmpeg", "ffprobe", "deno" }) settings.Tools[name] = Path.Combine(tools, name == "yt-dlp" ? "yt-dlp/yt-dlp.exe" : name + ".exe");
        Field<TextBox>(window, "url").Text = "https://www.youtube.com/watch?v=MWGnHCaqxdU&list=RDMWGnHCaqxdU&start_radio=1";
        await (Task)typeof(MainWindow).GetMethod("Preview", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [false, false])!;
        evidence.Add("STATUS " + Field<TextBlock>(window, "previewStatus").Text);
        var formats = Field<ComboBox>(window, "videoFormat").Items.Cast<FormatChoice>().ToArray();
        foreach (var format in formats) evidence.Add("FORMAT " + format.Label);
        var count = formats.Count(format => format.Height > 0);
        window.Close(); await Task.Delay(200);
        Check(count > 0, "Requested YouTube radio URL resolves video streams with actual resolutions");
    }
    private static async Task CheckPreviewOnly()
    {
        var work = Directory.GetDirectories(Path.Combine(root, "builds"), "проверка *").Where(path => File.Exists(Path.Combine(path, "playlist.html"))).OrderByDescending(Directory.GetLastWriteTimeUtc).First();
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
        var start = new ProcessStartInfo("python") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = work };
        foreach (var arg in new[] { "-m", "http.server", port.ToString(), "--bind", "127.0.0.1" }) start.ArgumentList.Add(arg);
        using var server = Process.Start(start)!;
        try { await Task.Delay(700); await CheckPreview($"http://127.0.0.1:{port}/index.html", $"http://127.0.0.1:{port}/playlist.html"); }
        finally { if (!server.HasExited) { server.Kill(true); await server.WaitForExitAsync(); } }
    }

    private static async Task CheckPreview(string videoUrl, string playlistUrl)
    {
        var window = new MainWindow(); window.Show();
        var settings = Field<Settings>(window, "settings"); settings.PlaylistPageSize = 50;
        foreach (var name in new[] { "yt-dlp", "ffmpeg", "ffprobe", "deno" }) settings.Tools[name] = Path.Combine(tools, name == "yt-dlp" ? "yt-dlp/yt-dlp.exe" : name + ".exe");
        var input = Field<TextBox>(window, "url"); input.Text = videoUrl;
        await (Task)typeof(MainWindow).GetMethod("Preview", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [false, false])!;
        Check(Field<Image>(window, "thumbnail").Source != null && Field<Image>(window, "thumbnail").Visibility == Visibility.Visible, "Main preview actually displays local video cover");
        Check(Field<ComboBox>(window, "videoFormat").Items.Count > 1, "Real HTTP preview populates video stream selector");
        input.Text = playlistUrl;
        await (Task)typeof(MainWindow).GetMethod("Preview", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [false, false])!;
        var entries = Field<ObservableCollection<PlaylistEntry>>(window, "entries");
        Check(entries.Count == 50 && Field<Button>(window, "choosePlaylist").Visibility == Visibility.Visible, "Playlist preview opens selection from dedicated button");
        Check(Field<ComboBox>(window, "videoFormat").Items.Count > 1, "Playlist preview resolves focused track formats with resolutions");
        await (Task)typeof(MainWindow).GetMethod("NavigateTrack", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [1])!;
        Check(Field<int>(window, "focusedIndex") == 2 && Field<TextBlock>(window, "currentTrack").Text.Contains("2/50"), "Bottom playlist navigation resolves next selected track and displays position");
        entries[1].Selected = false;
        await (Task)typeof(MainWindow).GetMethod("NavigateTrack", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [-1])!;
        Check(Field<int>(window, "focusedIndex") == 1, "Playlist navigation returns to selected track");
        settings.PlaylistPageSize = 17;
        await (Task<bool>)typeof(MainWindow).GetMethod("LoadPlaylistPage", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [CancellationToken.None])!;
        Check(entries.Count == 67, "User page size loads exactly seventeen additional tracks");
        entries[1].Selected = true;
        foreach (var entry in entries) entry.Selected = true;
        bool more;
        do { more = await (Task<bool>)typeof(MainWindow).GetMethod("LoadPlaylistPage", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [CancellationToken.None])!; } while (more);
        Check(entries.Count == 120 && entries.Last().Index == 120, "Actual playlist loader supports selecting all 120 entries across pages");
        Check(PlaylistSelection.Indices(entries) == "1-120", "Large playlist selections use compact ranges for Windows command line");
        Render(window, "preview-playlist.png"); window.Close(); await Task.Delay(150);
    }

    private static async Task CheckPlaylist(MainWindow owner)
    {
        ThemePalette.Apply(owner.Resources, "Dark");
        var entries = new ObservableCollection<PlaylistEntry>(Enumerable.Range(1, 50).Select(index => new PlaylistEntry { Index = index, Title = "Трек " + index }));
        var dialog = new PlaylistWindow(owner, entries, true, async cancellation => {
            await Task.Delay(10, cancellation);
            var start = entries.Count + 1;
            foreach (var index in Enumerable.Range(start, Math.Min(50, 121 - start))) entries.Add(new PlaylistEntry { Index = index, Title = "Трек " + index });
            return entries.Count < 120;
        }, 17);
        dialog.Show(); await Task.Delay(50);
        Check(Controls<Button>(dialog).Any(button => button.Content is "Ещё 17 треков"), "Playlist load-more button displays user page size");
        Controls<Button>(dialog).First(button => button.Content is "Далее по плейлисту").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(Controls<TextBlock>(dialog).Any(label => label.Text == "2/50"), "Playlist dialog bottom navigation shows current row position");
        var toggle = Controls<Button>(dialog).First(button => (button.Content as string) == "Убрать всё");
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(entries.All(entry => !entry.Selected) && (string)toggle.Content == "Выбрать всё", "Playlist deselect-all button changes with checkbox state");
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Controls<Button>(dialog).First(button => (button.Content as string) == "Загрузить весь плейлист").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for (var attempt = 0; entries.Count < 120 && attempt < 100; attempt++) await Task.Delay(20);
        Check(entries.Count == 120 && entries.All(entry => entry.Selected), "Playlist dialog loads and selects more than fifty tracks");
        entries[0].Selected = false;
        Check((string)toggle.Content == "Выбрать всё", "Bulk-selection label reacts to individual checkbox changes");
        Render(dialog, "playlist-dark.png");
        dialog.Close();
    }
}

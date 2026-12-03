using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace YtDlpDesktop;

public sealed class DownloadJob : INotifyPropertyChanged
{
    public required string Name { get; init; }
    public required string Executable { get; init; }
    public required string[] Arguments { get; init; }
    public required string WorkingDirectory { get; init; }
    public required CookieSource Cookies { get; init; }
    public bool RemoveAudio { get; init; }
    public Conversion? Conversion { get; init; }
    public bool EmbedCover { get; init; }
    public bool AllowTikTokIpv4Retry { get; init; }
    public string FfmpegExecutable { get; init; } = "";
    public List<string> Files { get; } = new();
    public const int LogLimit = 5000;
    private readonly List<string> log = new();
    private int logCharacters;
    public IReadOnlyList<string> Log => log;
    public void AddLog(string line)
    {
        if (line.Length > LogLimit) line = line[^LogLimit..];
        log.Add(line); logCharacters += line.Length + Environment.NewLine.Length;
        while (logCharacters > LogLimit && log.Count > 1)
        {
            logCharacters -= log[0].Length + Environment.NewLine.Length; log.RemoveAt(0);
        }
    }
    public CancellationTokenSource Cancellation { get; } = new();
    private string status = "Ожидает";
    public string Status { get => status; set { status = value; PropertyChanged?.Invoke(this, new(nameof(Status))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class DownloadQueue(Dispatcher dispatcher)
{
    public ObservableCollection<DownloadJob> Jobs { get; } = new();
    public bool Busy { get; private set; }
    public event Action? Changed;

    public void Add(DownloadJob job)
    {
        Jobs.Add(job);
        _ = Pump();
    }

    public void Cancel(DownloadJob job)
    {
        job.Cancellation.Cancel();
        if (job.Status == "Ожидает") job.Status = "Отменено";
    }

    public void Retry(DownloadJob job, CookieSource? cookies = null) => Add(new DownloadJob {
        Name = job.Name, Executable = job.Executable, Arguments = job.Arguments.ToArray(),
        WorkingDirectory = job.WorkingDirectory, Cookies = cookies ?? job.Cookies, RemoveAudio = job.RemoveAudio, Conversion = job.Conversion, EmbedCover = job.EmbedCover, AllowTikTokIpv4Retry = job.AllowTikTokIpv4Retry, FfmpegExecutable = job.FfmpegExecutable });

    private async Task Pump()
    {
        if (Busy) return;
        Busy = true;
        Changed?.Invoke();
        try
        {
            while (Jobs.FirstOrDefault(j => j.Status == "Ожидает") is { } job)
            {
                job.Status = "Загрузка…";
                try
                {
                    using var cookies = new CookieLease(job.Cookies);
                    var downloaded = new List<string>();
                    var errors = false;
                    Action<string> onLine = line => dispatcher.Invoke(() => {
                            // Cookie file contents are never emitted by the application.
                            errors |= line.Contains("ERROR:", StringComparison.OrdinalIgnoreCase);
                            job.AddLog(line.StartsWith("GUI_FILE:") ? "Файл: " + JsonSerializer.Deserialize<string>(line[9..]) : line);
                            if (line.StartsWith("GUI_PROGRESS:")) job.Status = line[13..].Trim();
                            if (line.StartsWith("GUI_FILE:"))
                            {
                                var path = JsonSerializer.Deserialize<string>(line[9..]);
                                if (path != null)
                                {
                                    var absolute = Path.GetFullPath(path, job.WorkingDirectory);
                                    if (job.RemoveAudio || job.Conversion?.Required == true) downloaded.Add(absolute); else job.Files.Add(absolute);
                                }
                            }
                            Changed?.Invoke();
                        });
                    var result = await Runner.Run(job.Executable, cookies.Arguments.Concat(job.Arguments), job.WorkingDirectory, onLine, job.Cancellation.Token);
                    if (job.AllowTikTokIpv4Retry && job.Files.Count == 0 && downloaded.Count == 0 && SiteNetwork.RetryTikTokIpv4(job.Arguments, result))
                    {
                        job.AddLog("TikTok: повторяем загрузку через IPv4 после ошибки DNS.");
                        errors = false;
                        result = await Runner.Run(job.Executable, cookies.Arguments.Concat(SiteNetwork.WithIpv4(job.Arguments)), job.WorkingDirectory, onLine, job.Cancellation.Token);
                    }
                    foreach (var file in downloaded.Distinct())
                    {
                        job.Status = "Преобразование…"; Changed?.Invoke();
                        var conversionOptions = job.Conversion ?? new Conversion(Silent: true);
                        var extension = conversionOptions.Extension(file);
                        var destination = Path.ChangeExtension(file, extension);
                        var temporary = Path.Combine(Path.GetDirectoryName(file)!, ".convert-" + Guid.NewGuid().ToString("N") + "." + extension);
                        try
                        {
                            if (!destination.Equals(file, StringComparison.OrdinalIgnoreCase) && File.Exists(destination))
                                destination = Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file) + " [converted-" + Guid.NewGuid().ToString("N")[..8] + "]." + extension);
                            var conversion = await Runner.Run(job.FfmpegExecutable, conversionOptions.Arguments(file, temporary), job.WorkingDirectory, null, job.Cancellation.Token);
                            if (conversion.ExitCode != 0) throw new IOException("Не удалось преобразовать файл. Исходник сохранён: " + file + "\n" + conversion.Error);
                            if (!File.Exists(temporary) || new FileInfo(temporary).Length == 0)
                                throw new IOException("Преобразование не создало готовый файл. Исходник сохранён: " + file);
                            File.Move(temporary, destination, true); job.Files.Add(destination);
                            if (!destination.Equals(file, StringComparison.OrdinalIgnoreCase)) File.Delete(file);
                        }
                        catch { if (File.Exists(file) && !job.Files.Contains(file)) job.Files.Add(file); throw; }
                        finally { if (File.Exists(temporary)) File.Delete(temporary); }
                    }
                    job.Status = result.ExitCode == 0 && !errors ? "Готово" : job.Files.Count > 0 ? "Частично готово" : "Ошибка";
                    if (errors || result.ExitCode != 0) job.AddLog(Diagnostics.Hint(result.Error + result.Output));
                }
                catch (OperationCanceledException) { job.Status = "Отменено"; }
                catch (Exception error) { job.Status = job.Files.Count > 0 ? "Частично готово" : "Ошибка"; job.AddLog(error.Message); }
                Changed?.Invoke();
            }
        }
        finally { Busy = false; Changed?.Invoke(); }
    }
}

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
        WorkingDirectory = job.WorkingDirectory, Cookies = cookies ?? job.Cookies, RemoveAudio = job.RemoveAudio, FfmpegExecutable = job.FfmpegExecutable });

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
                    var result = await Runner.Run(job.Executable, cookies.Arguments.Concat(job.Arguments), job.WorkingDirectory,
                        line => dispatcher.Invoke(() => {
                            // Cookie file contents are never emitted by the application.
                            errors |= line.Contains("ERROR:", StringComparison.OrdinalIgnoreCase);
                            job.AddLog(line);
                            if (line.StartsWith("GUI_PROGRESS:")) job.Status = line[13..].Trim();
                            if (line.StartsWith("GUI_FILE:"))
                            {
                                var path = JsonSerializer.Deserialize<string>(line[9..]);
                                if (path != null)
                                {
                                    var absolute = Path.GetFullPath(path, job.WorkingDirectory);
                                    if (job.RemoveAudio) downloaded.Add(absolute); else job.Files.Add(absolute);
                                }
                            }
                            Changed?.Invoke();
                        }), job.Cancellation.Token);
                    foreach (var file in downloaded.Distinct())
                    {
                        job.Status = "Сохранение видео без звука…"; Changed?.Invoke();
                        var temporary = Path.Combine(Path.GetDirectoryName(file)!, ".silent-" + Guid.NewGuid().ToString("N") + Path.GetExtension(file));
                        try
                        {
                            var conversion = await Runner.Run(job.FfmpegExecutable, ["-nostdin", "-y", "-i", file, "-map", "0:v:0", "-c:v", "copy", "-an", temporary], job.WorkingDirectory, null, job.Cancellation.Token);
                            if (conversion.ExitCode != 0) throw new IOException("Не удалось убрать звук из видео. " + conversion.Error);
                            File.Move(temporary, file, true); job.Files.Add(file);
                        }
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

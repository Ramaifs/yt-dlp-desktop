using System.Diagnostics;
using System.IO;
using System.Text;

namespace YtDlpDesktop;

public sealed record ProcessResult(int ExitCode, string Output, string Error);

public static class Runner
{
    public static async Task<ProcessResult> Run(string executable, IEnumerable<string> arguments, string directory,
        Action<string>? onLine, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(executable) {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = start };
        process.Start();
        using var registration = cancellation.Register(() => {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
        });
        async Task<string> Drain(StreamReader reader)
        {
            var output = new StringBuilder();
            while (await reader.ReadLineAsync() is { } line)
            {
                output.AppendLine(line);
                if (onLine != null && output.Length > DownloadJob.LogLimit) output.Remove(0, output.Length - DownloadJob.LogLimit);
                onLine?.Invoke(line);
            }
            return output.ToString();
        }
        var stdout = Drain(process.StandardOutput);
        var stderr = Drain(process.StandardError);
        await process.WaitForExitAsync(CancellationToken.None);
        var result = new ProcessResult(process.ExitCode, await stdout, await stderr);
        cancellation.ThrowIfCancellationRequested();
        return result;
    }
}

public static class Diagnostics
{
    public static string Hint(string error)
    {
        var value = error.ToLowerInvariant();
        if (value.Contains("not a bot") || value.Contains("sign in") || value.Contains("login required"))
            return "YouTube требует входа или проверки. Откройте ссылку в браузере, пройдите проверку, выберите cookies и вручную повторите запрос. Если проверка повторяется, попробуйте другой профиль или свежий cookies.txt.";
        if (value.Contains("cookie") || value.Contains("dpapi"))
            return "Не удалось прочитать cookies. Закройте браузер и повторите запрос, выберите другой профиль или cookies.txt.";
        if (value.Contains("deno") || value.Contains("ejs") || value.Contains("challenge") || value.Contains("javascript"))
            return "Проверьте Deno в разделе «Утилиты». Обновите yt-dlp или распакуйте новый полный ZIP со скриптами EJS.";
        if (value.Contains("network") || value.Contains("timed out") || value.Contains("resolve") || value.Contains("connection"))
            return "Ошибка сети. Проверьте доступность сайта и повторите запрос.";
        return "Операция завершилась с ошибкой. Подробности доступны в журнале. Можно повторить запрос или запустить пресет напрямую.";
    }
}

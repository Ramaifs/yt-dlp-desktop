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
        start.Environment["PYTHONIOENCODING"] = "utf-8";
        start.Environment["PYTHONUTF8"] = "1";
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
            return "Сайт требует входа или проверки.\nОткрываем исходную ссылку в браузере и проходим проверку сайта.\nВ приложении открываем «Помощь» и инструкцию «Запрашиваются cookies».\nДля профиля браузера открываем «Настройки», нажимаем «Найти профили» и выбираем нужный профиль.\nДля файла экспортируем cookies конечного сайта по инструкции и нажимаем «Выбрать cookies.txt» в настройках.\nВозвращаемся в «Загрузка» и нажимаем «Получить информацию».\nДля задания с ошибкой нажимаем «Повторить с текущими cookies» в разделе «Очередь».";
        if (value.Contains("cookie") || value.Contains("dpapi"))
            return "Не удалось прочитать cookies.\nПри занятой базе полностью закрываем браузер и повторяем запрос.\nОткрываем «Помощь» и инструкцию «Запрашиваются cookies».\nВ настройках выбираем другой профиль браузера или подключаем cookies.txt по инструкции экспорта.\nПосле выбора повторяем предпросмотр или нажимаем «Повторить с текущими cookies» в очереди.";
        if (value.Contains("deno") || value.Contains("ejs") || value.Contains("challenge") || value.Contains("javascript"))
            return "Проверяем Deno в разделе «Настройки».\nОбновляем yt-dlp или распаковываем полный ZIP со скриптами EJS.";
        if (value.Contains("network") || value.Contains("timed out") || value.Contains("resolve") || value.Contains("connection"))
            return "Ошибка сети.\nПроверяем доступность сайта.\nПовторяем запрос.";
        return "Операция завершилась с ошибкой. Подробности доступны в журнале. Можно повторить запрос или запустить пресет напрямую.";
    }
}

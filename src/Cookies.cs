using System.IO;

namespace YtDlpDesktop;

public sealed record CookieSource(string Browser = "", string Profile = "", string File = "");
public sealed record BrowserProfile(string Browser, string Path)
{
    public override string ToString() => $"{Browser} — {System.IO.Path.GetFileName(Path)}";
}

public static class Cookies
{
    // Port of normalize_netscape_cookie_file from imsyy/yt-dlp-gui, see docs/THIRD-PARTY-NOTICES.md.
    public static string Normalize(string text)
    {
        var lines = text.TrimStart('\uFEFF').Replace("\r\n", "\n").Split('\n');
        if (lines[0] is not ("# Netscape HTTP Cookie File" or "# HTTP Cookie File"))
            throw new InvalidDataException("cookies.txt должен начинаться с # Netscape HTTP Cookie File.");
        var count = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Length == 0 || line.StartsWith('#') && !line.StartsWith("#HttpOnly_")) continue;
            var fields = line.Split('\t');
            if (fields.Length != 7 || fields[0].Length == 0 || fields[1] is not ("TRUE" or "FALSE") ||
                !fields[2].StartsWith('/') || fields[3] is not ("TRUE" or "FALSE") ||
                !long.TryParse(fields[4], out _) || fields[5].Length == 0)
                throw new InvalidDataException($"Неверная структура cookies.txt в строке {i + 1}.");
            count++;
        }
        if (count == 0) throw new InvalidDataException("В cookies.txt отсутствуют записи cookies.");
        return string.Join('\n', lines).TrimEnd('\n') + "\n";
    }

    public static IEnumerable<BrowserProfile> Discover()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var roots = new[] {
            ("chrome", Path.Combine(local, "Google/Chrome/User Data")),
            ("edge", Path.Combine(local, "Microsoft/Edge/User Data")),
            ("brave", Path.Combine(local, "BraveSoftware/Brave-Browser/User Data")),
            ("chromium", Path.Combine(local, "Chromium/User Data")),
            ("vivaldi", Path.Combine(local, "Vivaldi/User Data")),
            ("opera", Path.Combine(roaming, "Opera Software/Opera Stable")),
            ("firefox", Path.Combine(roaming, "Mozilla/Firefox/Profiles")) };
        foreach (var (browser, root) in roots)
        {
            if (!Directory.Exists(root)) continue;
            if (browser == "opera") { yield return new(browser, root); continue; }
            foreach (var path in Directory.EnumerateDirectories(root))
                if (browser == "firefox" || Path.GetFileName(path) == "Default" || Path.GetFileName(path).StartsWith("Profile "))
                    yield return new(browser, path);
        }
    }
}

public sealed class CookieLease : IDisposable
{
    private string? temporary;
    public List<string> Arguments { get; } = new();
    public CookieLease(CookieSource source)
    {
        if (source.File.Length > 0)
        {
            var normalized = Cookies.Normalize(System.IO.File.ReadAllText(source.File));
            temporary = Path.Combine(Path.GetTempPath(), "yt-dlp-desktop-" + Guid.NewGuid().ToString("N") + ".txt");
            try { System.IO.File.WriteAllText(temporary, normalized); }
            catch { Dispose(); throw; }
            Arguments.AddRange(["--cookies", temporary]);
        }
        else if (source.Browser.Length > 0)
            Arguments.AddRange(["--cookies-from-browser", source.Browser + (source.Profile.Length > 0 ? ":" + source.Profile : "")]);
    }
    public void Dispose()
    {
        if (temporary != null && System.IO.File.Exists(temporary)) System.IO.File.Delete(temporary);
    }
}

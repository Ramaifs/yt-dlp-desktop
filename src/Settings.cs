using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace YtDlpDesktop;

public sealed record SavedCommand(string Name, string Command, string WorkingDirectory);

public sealed class Settings
{
    public string WorkingDirectory { get; set; } = AppContext.BaseDirectory;
    public Dictionary<string, string> Tools { get; set; } = new();
    public List<SavedCommand> Commands { get; set; } = new();
    public string Theme { get; set; } = "Light";
    public bool FollowSystemTheme { get; set; } = true;
    public bool AdvancedSettings { get; set; }
    private int playlistPageSize = 50;
    public int PlaylistPageSize { get => playlistPageSize; set => playlistPageSize = Math.Clamp(value, 1, 1000); }
    public string VideoDirectory { get; set; } = "";
    public string AudioDirectory { get; set; } = "";
    [JsonIgnore] public string VideoPath => string.IsNullOrWhiteSpace(VideoDirectory) ? Path.Combine(WorkingDirectory, "UserOutput", "Video") : VideoDirectory;
    [JsonIgnore] public string AudioPath => string.IsNullOrWhiteSpace(AudioDirectory) ? Path.Combine(WorkingDirectory, "UserOutput", "Music") : AudioDirectory;
    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "AppData", "settings.json");

    public static Settings Load()
    {
        var legacy = Path.Combine(AppContext.BaseDirectory, "settings.json");
        var source = File.Exists(FilePath) ? FilePath : legacy;
        var settings = File.Exists(source) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(source))
            ?? throw new InvalidDataException("Не удалось прочитать settings.json.") : new Settings();
        settings.MigrateOutput();
        return settings;
    }

    private void MigrateOutput()
    {
        static bool SamePath(string left, string right) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(left))
            .Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)), StringComparison.OrdinalIgnoreCase);
        string Migrate(string configured, string name)
        {
            if (configured.Length == 0 && !SamePath(WorkingDirectory, AppContext.BaseDirectory)) return configured;
            var oldPath = Path.Combine(AppContext.BaseDirectory, name);
            if (configured.Length > 0 && !SamePath(configured, oldPath)) return configured;
            var target = Path.Combine(AppContext.BaseDirectory, "UserOutput", name);
            if (Directory.Exists(oldPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (Directory.Exists(target) && !Directory.EnumerateFileSystemEntries(target).Any()) Directory.Delete(target);
                // Preserve both trees when the new destination already contains files.
                if (Directory.Exists(target)) target = Path.Combine(target, "Previous-" + Guid.NewGuid().ToString("N")[..8]);
                Directory.Move(oldPath, target);
            }
            return target;
        }
        VideoDirectory = Migrate(VideoDirectory, "Video");
        AudioDirectory = Migrate(AudioDirectory, "Music");
    }

    public string Tool(string name) => Tools.TryGetValue(name, out var path)
        ? Path.GetFullPath(path, AppContext.BaseDirectory)
        : name == "yt-dlp" ? Path.Combine(AppContext.BaseDirectory, "tools", "yt-dlp", "yt-dlp.exe")
        : Path.Combine(AppContext.BaseDirectory, "tools", name + ".exe");

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, FilePath, true);
    }
}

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
    [JsonIgnore] public string VideoPath => string.IsNullOrWhiteSpace(VideoDirectory) ? Path.Combine(WorkingDirectory, "Video") : VideoDirectory;
    [JsonIgnore] public string AudioPath => string.IsNullOrWhiteSpace(AudioDirectory) ? Path.Combine(WorkingDirectory, "Music") : AudioDirectory;
    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "settings.json");

    public static Settings Load()
    {
        if (!File.Exists(FilePath)) return new();
        return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath))
            ?? throw new InvalidDataException("Не удалось прочитать settings.json.");
    }

    public string Tool(string name) => Tools.TryGetValue(name, out var path)
        ? Path.GetFullPath(path, AppContext.BaseDirectory)
        : name == "yt-dlp" ? Path.Combine(AppContext.BaseDirectory, "tools", "yt-dlp", "yt-dlp.exe")
        : Path.Combine(AppContext.BaseDirectory, "tools", name + ".exe");

    public void Save()
    {
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, FilePath, true);
    }
}

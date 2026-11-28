using System.Runtime.InteropServices;
using System.Text;

namespace YtDlpDesktop;

public static class CommandLine
{
    [DllImport("shell32.dll", SetLastError = true)]
    private static extern IntPtr CommandLineToArgvW([MarshalAs(UnmanagedType.LPWStr)] string command, out int count);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    public static List<string> Parse(string command)
    {
        // A dummy executable gives arguments the Windows argument quoting rules.
        var memory = CommandLineToArgvW("dummy.exe " + command, out var count);
        if (memory == IntPtr.Zero) throw new InvalidOperationException("Не удалось разобрать команду.");
        try
        {
            var args = Enumerable.Range(1, count - 1)
                .Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(memory, i * IntPtr.Size))!).ToList();
            if (args.Count > 0 && System.IO.Path.GetFileNameWithoutExtension(args[0]).Equals("yt-dlp", StringComparison.OrdinalIgnoreCase))
                args.RemoveAt(0);
            return args;
        }
        finally { LocalFree(memory); }
    }

    public static string Quote(string value)
    {
        var result = new StringBuilder("\"");
        var slashes = 0;
        foreach (var character in value)
        {
            if (character == '\\') { slashes++; continue; }
            result.Append('\\', character == '"' ? slashes * 2 + 1 : slashes);
            result.Append(character);
            slashes = 0;
        }
        return result.Append('\\', slashes * 2).Append('"').ToString();
    }

    public static string Display(IEnumerable<string> arguments) => "yt-dlp.exe " + string.Join(" ", arguments.Select(Quote));
}

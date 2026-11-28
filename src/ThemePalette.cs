using System.Windows;
using System.Windows.Media;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Microsoft.Win32;

namespace YtDlpDesktop;

public static class ThemePalette
{
    public static bool SystemIsDark()
    {
        return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int value && value == 0;
    }

    public static bool IsDark(string theme) => theme == "Dark" || theme == "System" && SystemIsDark();

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    public static void ApplyTitleBar(Window window, bool dark)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var value = dark ? 1 : 0;
        DwmSetWindowAttribute(handle, 20, ref value, sizeof(int));
    }

    public static void Apply(ResourceDictionary resources, string theme)
    {
        var dark = IsDark(theme);
        var colors = new Dictionary<string, string> {
            ["Accent"] = dark ? "#63E2B7" : "#18A058",
            ["AccentText"] = dark ? "#122C23" : "#FFFFFF",
            ["AccentSoft"] = dark ? "#243D34" : "#E8F5EE",
            ["Ink"] = dark ? "#E6EAE8" : "#25332D",
            ["Muted"] = dark ? "#9DA9A3" : "#738078",
            ["Line"] = dark ? "#353C38" : "#E4EAE6",
            ["Canvas"] = dark ? "#101413" : "#F6F8F7",
            ["Surface"] = dark ? "#1B211E" : "#FFFFFF",
            ["Hover"] = dark ? "#252D28" : "#F0F4F1",
            ["TableHeader"] = dark ? "#222B25" : "#F4F7F5",
            ["AlternateRow"] = dark ? "#1F2722" : "#FAFCFB"
        };
        foreach (var (name, color) in colors)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze(); resources[name] = brush;
        }
    }
}

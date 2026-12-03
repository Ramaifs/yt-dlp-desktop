namespace YtDlpDesktop;

public static class SiteNetwork
{
    public static bool RetryTikTokIpv4(IEnumerable<string> arguments, ProcessResult result)
    {
        var args = arguments.ToArray();
        if (result.ExitCode == 0 || args.Any(arg => arg is "-4" or "-6" or "--force-ipv4" or "--force-ipv6")) return false;
        var tiktok = args.Any(arg => Uri.TryCreate(arg, UriKind.Absolute, out var uri) &&
            uri.Scheme is "http" or "https" && (uri.Host.Equals("tiktok.com", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".tiktok.com", StringComparison.OrdinalIgnoreCase)));
        var error = result.Error + result.Output;
        return tiktok && (error.Contains("Resolving timed out", StringComparison.OrdinalIgnoreCase) ||
            error.Contains("Could not resolve host", StringComparison.OrdinalIgnoreCase) ||
            error.Contains("Name or service not known", StringComparison.OrdinalIgnoreCase));
    }

    public static List<string> WithIpv4(IEnumerable<string> arguments)
    {
        var args = arguments.ToList();
        var separator = args.IndexOf("--");
        args.Insert(separator < 0 ? 0 : separator, "--force-ipv4");
        return args;
    }
}

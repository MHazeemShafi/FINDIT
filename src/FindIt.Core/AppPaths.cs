using System.IO;

namespace FindIt.Core;

public static class AppPaths
{
    public static bool IsPortableMode { get; } = DetectPortableMode();

    public static string DataDirectory { get; } = ResolveDataDirectory();
    public static string DatabasePath => Path.Combine(DataDirectory, "index.db");
    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");
    public static string LogsDirectory => Path.Combine(DataDirectory, "logs");
    public static string WebView2Directory => Path.Combine(DataDirectory, "WebView2");

    private static bool DetectPortableMode()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            if (args.Any(a => a.Equals("--portable", StringComparison.OrdinalIgnoreCase))) return true;
            var flag = Path.Combine(AppContext.BaseDirectory, "portable.flag");
            return File.Exists(flag);
        }
        catch
        {
            return false;
        }
    }

    private static string ResolveDataDirectory()
    {
        // Keep user data separate from Velopack's %LocalAppData%\FindIt installation directory
        // so uninstalling the app preserves index.db, settings, and favorites unless explicitly deleted.
        var dir = IsPortableMode
            ? Path.Combine(AppContext.BaseDirectory, "Data")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FindItData");
        Directory.CreateDirectory(dir);
        return dir;
    }
}

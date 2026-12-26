using System.IO;
using FindIt.Core;
using Microsoft.Web.WebView2.Core;

namespace FindIt.Desktop.Services;

public static class WebViewHostHelper
{
    public const string VirtualHostName = "app.findit.local";
    private static CoreWebView2Environment? _sharedEnv;

    public static string UserDataFolder => AppPaths.WebView2Directory;

    public static async Task<CoreWebView2Environment> GetSharedEnvironmentAsync()
    {
        if (_sharedEnv is not null) return _sharedEnv;
        Directory.CreateDirectory(UserDataFolder);
        _sharedEnv = await CoreWebView2Environment.CreateAsync(null, UserDataFolder);
        return _sharedEnv;
    }

    public static void ConfigureHardenedWebView(CoreWebView2 core, string uiDistPath)
    {
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
#if !DEBUG
        core.Settings.AreDevToolsEnabled = false;
#endif
        core.SetVirtualHostNameToFolderMapping(
            VirtualHostName,
            uiDistPath,
            CoreWebView2HostResourceAccessKind.DenyCors);

        core.NavigationStarting += (_, args) =>
        {
            if (!Uri.TryCreate(args.Uri, UriKind.Absolute, out var uri) ||
                !uri.Host.Equals(VirtualHostName, StringComparison.OrdinalIgnoreCase))
            {
                args.Cancel = true;
            }
        };
    }

    public static string ResolveUiDistPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var sibling = Path.Combine(dir.FullName, "ui-dist");
            if (File.Exists(Path.Combine(sibling, "index.html"))) return sibling;
            var candidate = Path.Combine(dir.FullName, "src", "FindIt.UI", "dist");
            if (File.Exists(Path.Combine(candidate, "index.html"))) return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate ui-dist or src/FindIt.UI/dist.");
    }
}

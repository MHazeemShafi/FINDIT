using System.IO;
using System.Windows;
using FindIt.Core;
using FindIt.Windows;
using Velopack;

namespace FindIt.Desktop;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ =>
            {
                StartupManager.RemoveStartupRegistryEntry();

                bool isSilent = Environment.GetCommandLineArgs()
                    .Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase) ||
                              a.Equals("-s", StringComparison.OrdinalIgnoreCase));

                if (!isSilent && Directory.Exists(AppPaths.DataDirectory))
                {
                    var choice = System.Windows.MessageBox.Show(
                        "Do you also want to delete your local FindIt index database, settings, favorites, and indexed location configuration?\n\n" +
                        "• Click NO (Recommended) to keep your local data for future reinstallation.\n" +
                        "• Click YES to permanently delete FindIt's local data folder.\n\n" +
                        "Note: Your original files on disk will NEVER be modified or deleted.",
                        "FindIt Uninstall — Local Data",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning,
                        MessageBoxResult.No);

                    if (choice == MessageBoxResult.Yes)
                    {
                        try
                        {
                            Directory.Delete(AppPaths.DataDirectory, recursive: true);
                        }
                        catch
                        {
                            // Best-effort cleanup if user explicitly confirmed
                        }
                    }
                }
            })
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}

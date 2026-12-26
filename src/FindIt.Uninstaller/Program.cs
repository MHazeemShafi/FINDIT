using System.Diagnostics;
using System.IO;

namespace FindIt.Uninstaller;

internal static class Program
{
    public static void Main(string[] args)
    {
        // Installed layout: %LocalAppData%\FindIt\current\Uninstall.exe -> ..\Update.exe --uninstall
        string? parentDir = Directory.GetParent(AppContext.BaseDirectory.TrimEnd('\\'))?.FullName;
        string? updateExe = parentDir is not null ? Path.Combine(parentDir, "Update.exe") : null;

        if (updateExe is not null && File.Exists(updateExe))
        {
            var psi = new ProcessStartInfo(updateExe, "--uninstall")
            {
                UseShellExecute = true
            };
            Process.Start(psi);
        }
    }
}

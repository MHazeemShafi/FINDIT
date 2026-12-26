using FindIt.Core.Logging;
using Microsoft.Win32;

namespace FindIt.Windows;

public sealed class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppValueName = "FindIt";
    private readonly IAppLogger _logger;

    public StartupManager(IAppLogger logger)
    {
        _logger = logger;
    }

    public void ApplyStartupSetting(bool startWithWindows)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);

            if (startWithWindows)
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    key.SetValue(AppValueName, $"\"{exePath}\" --background");
                    _logger.Info("Startup", "Enabled Windows startup registry entry.");
                }
            }
            else
            {
                RemoveStartupRegistryEntry();
                _logger.Info("Startup", "Removed Windows startup registry entry.");
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Startup", "Failed to update Windows startup registry entry.", ex);
        }
    }

    public static void RemoveStartupRegistryEntry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            key?.DeleteValue(AppValueName, throwOnMissingValue: false);
        }
        catch
        {
            // Ignore during uninstall
        }
    }
}

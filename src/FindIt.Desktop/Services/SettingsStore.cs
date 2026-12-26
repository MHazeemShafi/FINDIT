using System.IO;
using System.Text.Json;
using FindIt.Core;
using FindIt.Core.Contracts;
using FindIt.Core.Logging;
using FindIt.Core.Models;

namespace FindIt.Desktop.Services;

public sealed class SettingsStore
{
    private readonly string _settingsPath;
    private readonly IAppLogger _logger;

    public AppSettings Current { get; private set; } = new();

    public SettingsStore(IAppLogger logger)
    {
        _logger = logger;
        _settingsPath = AppPaths.SettingsPath;
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                var json = File.ReadAllText(_settingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, BridgeJsonOptions.Default);
                if (loaded is not null)
                {
                    Current = loaded;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Settings", $"Failed to load settings.json; using defaults. {ex.Message}");
            Current = new AppSettings();
        }
        return Current;
    }

    public void Save(AppSettings settings)
    {
        Current = settings;
        try
        {
            var tmp = _settingsPath + ".tmp";
            var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions(BridgeJsonOptions.Default)
            {
                WriteIndented = true
            });
            File.WriteAllText(tmp, json);
            File.Move(tmp, _settingsPath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.Error("Settings", "Failed to persist settings.json.", ex);
        }
    }
}

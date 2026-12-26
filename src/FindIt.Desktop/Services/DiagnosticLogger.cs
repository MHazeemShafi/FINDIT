using System.IO;
using FindIt.Core;
using FindIt.Core.Logging;

namespace FindIt.Desktop.Services;

public sealed class DiagnosticLogger : IAppLogger
{
    private readonly string _logPath;
    private readonly object _sync = new();

    public DiagnosticLogger()
    {
        Directory.CreateDirectory(AppPaths.LogsDirectory);
        _logPath = Path.Combine(AppPaths.LogsDirectory, "findit.log");
    }

    public void Info(string category, string message) => Write("INFO", category, message);
    public void Warn(string category, string message) => Write("WARN", category, message);
    public void Error(string category, string message, Exception? ex = null) =>
        Write("ERROR", category, ex is null ? message : $"{message} ({ex.GetType().Name}: {ex.Message})");

    private void Write(string level, string category, string message)
    {
        var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] [{category}] {message}";
        lock (_sync)
        {
            try
            {
                File.AppendAllText(_logPath, line + Environment.NewLine);
            }
            catch
            {
                // Logging must never crash the desktop host
            }
        }
    }
}

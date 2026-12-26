using System.Diagnostics;
using System.Windows;

namespace FindIt.Poc.Host;

public partial class App : System.Windows.Application
{
    public static readonly Stopwatch ProcessStopwatch = Stopwatch.StartNew();

    private FloatingPocWindow? _window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var useComposition = e.Args.Contains("--composition", StringComparer.OrdinalIgnoreCase);
        var runBenchmark = e.Args.Contains("--benchmark", StringComparer.OrdinalIgnoreCase);
        var screenshotDir = GetArgValue(e.Args, "--screenshots");

        _window = new FloatingPocWindow(useComposition, runBenchmark, screenshotDir);
        _window.Show();
    }

    private static string? GetArgValue(string[] args, string key)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
        return null;
    }
}

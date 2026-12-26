using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using FindIt.Core.Models;
using FindIt.Desktop.Services;
using FindIt.Extraction;
using FindIt.Indexing;
using FindIt.Search;
using FindIt.Storage;
using FindIt.Storage.Repositories;
using FindIt.Windows;
using Microsoft.Win32;
using Velopack;

namespace FindIt.Desktop;

public partial class App : System.Windows.Application
{
    static App()
    {
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => StartupManager.RemoveStartupRegistryEntry())
            .Run();
    }
    private DiagnosticLogger? _logger;
    private SingleInstanceManager? _singleInstance;
    private SettingsStore? _settingsStore;
    private HotkeyManager? _hotkeyManager;
    private StartupManager? _startupManager;
    private TrayIconService? _trayIconService;
    private SemaphoreSlim? _dbWriterLock;
    private SqliteConnectionFactory? _dbFactory;
    private DatabaseMigrator? _migrator;
    private IndexedLocationRepository? _locRepo;
    private FileMetadataRepository? _fileRepo;
    private IndexingJobRepository? _jobRepo;
    private IndexingOrchestrator? _orchestrator;
    private BridgeRouter? _bridgeRouter;
    private FloatingSearchWindow? _floatingWindow;
    private MainWindow? _mainWindow;
    private bool _isBenchmark;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _isBenchmark = e.Args.Contains("--benchmark", StringComparer.OrdinalIgnoreCase);
        bool isBackground = e.Args.Contains("--background", StringComparer.OrdinalIgnoreCase);
        string? screenshotDir = GetArgValue(e.Args, "--screenshots");

        _logger = new DiagnosticLogger();
        _logger.Info("App", "Starting FindIt Phase 2 desktop host.");

        if (!_isBenchmark)
        {
            _singleInstance = new SingleInstanceManager(_logger);
            if (!_singleInstance.IsPrimaryInstance)
            {
                _singleInstance.SignalPrimaryInstance(isBackground ? "TOGGLE_SEARCH" : "OPEN_MAIN");
                Shutdown();
                return;
            }
            _singleInstance.StartListening();
            _singleInstance.CommandReceived += cmd => Dispatcher.Invoke(() =>
            {
                if (cmd == "TOGGLE_SEARCH") _floatingWindow?.ToggleVisibility();
                else OpenMainWindow(null);
            });
        }

        _settingsStore = new SettingsStore(_logger);
        var settings = _settingsStore.Load();

        // Storage & Indexing initialization
        _dbWriterLock = new SemaphoreSlim(1, 1);
        string? benchDbPath = _isBenchmark
            ? Path.Combine(Path.GetTempPath(), $"findit-bench-{Guid.NewGuid():N}.db")
            : null;
        _dbFactory = new SqliteConnectionFactory(benchDbPath);
        _migrator = new DatabaseMigrator(_dbFactory, _logger, _dbWriterLock);
        _migrator.InitializeAndMigrate();

        _locRepo = new IndexedLocationRepository(_dbFactory, _dbWriterLock, _migrator);
        _fileRepo = new FileMetadataRepository(_dbFactory, _dbWriterLock);
        _jobRepo = new IndexingJobRepository(_dbFactory, _dbWriterLock);
        var contentRepo = new FileContentRepository(_dbFactory, _dbWriterLock);
        var favRepo = new FavoritesRepository(_dbFactory, _dbWriterLock);
        var historyRepo = new RecentSearchesRepository(_dbFactory, _dbWriterLock);

        var extractor = new ContentExtractorService();
        var extractionWorker = new ContentExtractionWorker(_fileRepo, contentRepo, _jobRepo, extractor, _logger);
        var searchEngine = new SearchEngine(_dbFactory, favRepo);
        var previewService = new PreviewService(_fileRepo, contentRepo, favRepo, extractor);

        var policy = new ExclusionPolicy();
        var scanner = new FilesystemDiscoveryScanner(_fileRepo, _locRepo, _jobRepo, policy, _logger);
        var watchers = new WatcherCoordinator(_fileRepo, _locRepo, _jobRepo, policy, _logger);
        _orchestrator = new IndexingOrchestrator(_locRepo, _fileRepo, _jobRepo, scanner, watchers, _logger, extractionWorker);
        _orchestrator.StatusChanged += status => Dispatcher.BeginInvoke(() =>
        {
            _mainWindow?.PostEvent("indexing.progress", status);
            _floatingWindow?.PostEvent("indexing.progress", status);
        });

        _startupManager = new StartupManager(_logger);
        _hotkeyManager = new HotkeyManager(_logger);
        var hkStatus = _hotkeyManager.Register(settings.Hotkey);
        _hotkeyManager.HotkeyPressed += () => _floatingWindow?.ToggleVisibility();

        _bridgeRouter = new BridgeRouter(
            _settingsStore,
            _hotkeyManager,
            _startupManager,
            _migrator,
            _locRepo,
            _fileRepo,
            contentRepo,
            _jobRepo,
            favRepo,
            historyRepo,
            _orchestrator,
            extractionWorker,
            searchEngine,
            previewService,
            _logger);

        _bridgeRouter.HideFloatingRequested += () => _floatingWindow?.Hide();
        _bridgeRouter.ResizeFloatingRequested += (h, w) => _floatingWindow?.SetTargetSize(h, w);
        _bridgeRouter.OpenMainRequested += route => OpenMainWindow(route);
        _bridgeRouter.ShowFloatingRequested += () => _floatingWindow?.ShowAndFocus();
        _bridgeRouter.SettingsUpdated += updated =>
        {
            _floatingWindow?.ApplyTheme(updated.Theme);
            _mainWindow?.ApplyTheme(updated.Theme);
            var payload = new
            {
                theme = updated.Theme,
                reducedMotion = updated.ReducedMotion,
                startWithWindows = updated.StartWithWindows,
                stayInTray = updated.StayInTray,
                floatingQueryTtlMinutes = updated.FloatingQueryTtlMinutes,
                hotkey = updated.Hotkey,
                onboardingCompleted = updated.OnboardingCompleted,
                systemDark = DwmBackdropHelper.IsSystemDarkTheme(),
                hotkeyStatus = _hotkeyManager.Status
            };
            _floatingWindow?.PostEvent("settings.changed", payload);
            _mainWindow?.PostEvent("settings.changed", payload);
        };

        if (!_isBenchmark)
        {
            _trayIconService = new TrayIconService();
            _trayIconService.Initialize();
            if (!hkStatus.IsRegistered && hkStatus.ErrorMessage is not null)
            {
                _trayIconService.UpdateTooltip($"FindIt — {hkStatus.ErrorMessage}");
            }
            _trayIconService.OpenSearchRequested += () => _floatingWindow?.ToggleVisibility();
            _trayIconService.OpenMainWindowRequested += () => OpenMainWindow(null);
            _trayIconService.ExitRequested += ShutdownApp;
        }

        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;

        await _orchestrator.StartAsync();

        // Pre-warm FloatingSearchWindow
        _floatingWindow = new FloatingSearchWindow(_bridgeRouter, _settingsStore);
        _floatingWindow.Opacity = 0;
        _floatingWindow.Show();
        _floatingWindow.Hide();
        _floatingWindow.Opacity = 1;

        if (_isBenchmark)
        {
            _floatingWindow.SetSuppressAutoHide(true);
            _ = RunPhase2BenchmarkAsync(screenshotDir, benchDbPath!);
        }
        else if (!isBackground)
        {
            OpenMainWindow(null);
        }
    }

    private void OnSystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General || _settingsStore is null) return;
        Dispatcher.Invoke(() =>
        {
            if (_settingsStore.Current.Theme == ThemePreference.System)
            {
                _floatingWindow?.ApplyTheme(ThemePreference.System);
                _mainWindow?.ApplyTheme(ThemePreference.System);
            }
        });
    }

    private void OpenMainWindow(string? route)
    {
        if (_bridgeRouter is null || _settingsStore is null) return;
        _mainWindow ??= new MainWindow(_bridgeRouter, _settingsStore);
        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }
        _mainWindow.Activate();
        if (!string.IsNullOrWhiteSpace(route))
        {
            _mainWindow.PostEvent("main.navigate", new { route });
        }
    }

    private async Task RunPhase2BenchmarkAsync(string? screenshotDir, string benchDbPath)
    {
        var readyTcs = new TaskCompletionSource<bool>();
        _floatingWindow!.Ready += () => readyTcs.TrySetResult(true);
        await Task.WhenAny(readyTcs.Task, Task.Delay(10000));
        double reactReadyMs = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;

        var coldFocusTcs = new TaskCompletionSource<bool>();
        void OnFocus(bool ok) => coldFocusTcs.TrySetResult(ok);
        _bridgeRouter!.FocusPerfReceived += OnFocus;
        _floatingWindow.ShowAndFocus();
        await Task.WhenAny(coldFocusTcs.Task, Task.Delay(3000));
        double coldToFocusMs = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
        _bridgeRouter.FocusPerfReceived -= OnFocus;

        // 20 warm show/hide cycles
        var openTimes = new List<double>(20);
        var focusTimes = new List<double>(20);
        int focusedCount = 0;

        for (int i = 0; i < 20; i++)
        {
            _floatingWindow.Hide();
            await Task.Delay(80);
            var tcs = new TaskCompletionSource<bool>();
            void Handler(bool ok) => tcs.TrySetResult(ok);
            _bridgeRouter.FocusPerfReceived += Handler;
            var sw = Stopwatch.StartNew();
            _floatingWindow.ShowAndFocus();
            openTimes.Add(sw.Elapsed.TotalMilliseconds);
            var completed = await Task.WhenAny(tcs.Task, Task.Delay(1000));
            focusTimes.Add(sw.Elapsed.TotalMilliseconds);
            if (completed == tcs.Task && await tcs.Task) focusedCount++;
            _bridgeRouter.FocusPerfReceived -= Handler;
            await Task.Delay(40);
        }
        _floatingWindow.Hide();

        // Repeatable 2,000-file dataset with real text/code content for Search + Extraction benchmarks
        string tempDatasetDir = Path.Combine(Path.GetTempPath(), $"findit-batch2-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDatasetDir);
        for (int d = 0; d < 20; d++)
        {
            var sub = Path.Combine(tempDatasetDir, $"project_{d:D2}");
            Directory.CreateDirectory(sub);
            for (int f = 0; f < 100; f++)
            {
                if (f % 4 == 0)
                {
                    File.WriteAllText(Path.Combine(sub, $"report_{d:D2}_{f:D3}.txt"),
                        $"Quarterly report {d}-{f}. Database normalization and Boyce-Codd Normal Form guide for local search.");
                }
                else if (f % 4 == 1)
                {
                    File.WriteAllText(Path.Combine(sub, $"QueryPlanner_{d:D2}_{f:D3}.java"),
                        $"public class QueryPlanner_{d}_{f} {{ // database connection pooling and FTS5 ranking }}");
                }
                else if (f % 4 == 2)
                {
                    File.WriteAllText(Path.Combine(sub, $"notes_{d:D2}_{f:D3}.md"),
                        $"# Architecture Notes {d}\nLocal-first indexing pipeline with SQLite WAL.");
                }
                else
                {
                    File.WriteAllBytes(Path.Combine(sub, $"mockup_{d:D2}_{f:D3}.png"), [0x89, 0x50, 0x4E, 0x47]);
                }
            }
        }

        var hostProc = Process.GetCurrentProcess();
        var idxSw = Stopwatch.StartNew();
        await _orchestrator!.AddLocationAsync(tempDatasetDir, false);
        while (true)
        {
            var stats = await _jobRepo!.GetHomeStatsAsync(_orchestrator.CurrentStatus.State);
            var pending = await new FileContentRepository(_dbFactory!, _dbWriterLock!).GetPendingExtractionIdsAsync(1);
            if (stats.TotalIndexedFiles >= 2000 && pending.Count == 0 && _orchestrator.CurrentStatus.State == "idle") break;
            if (idxSw.Elapsed.TotalSeconds > 30) break;
            await Task.Delay(50);
        }
        idxSw.Stop();
        double indexingAndExtractionMs = idxSw.Elapsed.TotalMilliseconds;
        double dbSizeMb = File.Exists(benchDbPath)
            ? Math.Round(new FileInfo(benchDbPath).Length / (1024.0 * 1024.0), 3)
            : 0;

        // Measure real search latencies
        var benchSearch = new SearchEngine(_dbFactory!, new FavoritesRepository(_dbFactory!, _dbWriterLock!));
        var fnRes = await benchSearch.SearchAsync(101, "report_05_012");
        var fzRes = await benchSearch.SearchAsync(102, "QueryPlaner");
        var fltRes = await benchSearch.SearchAsync(103, "ext:java QueryPlanner");
        var ftsRes = await benchSearch.SearchAsync(104, "Boyce-Codd");
        var phrRes = await benchSearch.SearchAsync(105, "content:\"database connection\"");

        if (!string.IsNullOrWhiteSpace(screenshotDir))
        {
            Directory.CreateDirectory(screenshotDir);

            _floatingWindow.ShowAndFocus();
            _floatingWindow.ApplyTheme(ThemePreference.Dark);
            _floatingWindow.PostEvent("theme.set", new { mode = "dark" });

            // 1. Real filename search + Compact Preview (Dark)
            _floatingWindow.PostEvent("demo.setQuery", new { query = "report_05_012" });
            await Task.Delay(600);
            CaptureWindow(_floatingWindow, Path.Combine(screenshotDir, "batch2_floating_filename_compact.png"));

            // 2. Real FTS5 content phrase search (Dark)
            _floatingWindow.PostEvent("demo.setQuery", new { query = "content:\"database connection\"" });
            await Task.Delay(600);
            CaptureWindow(_floatingWindow, Path.Combine(screenshotDir, "batch2_floating_fts_phrase.png"));

            // 3. Real advanced filter (Light)
            _floatingWindow.ApplyTheme(ThemePreference.Light);
            _floatingWindow.PostEvent("theme.set", new { mode = "light" });
            _floatingWindow.PostEvent("demo.setQuery", new { query = "ext:java QueryPlanner" });
            await Task.Delay(600);
            CaptureWindow(_floatingWindow, Path.Combine(screenshotDir, "batch2_floating_filter_light.png"));

            _floatingWindow.PostEvent("demo.setQuery", new { query = "" });
            _floatingWindow.Hide();
        }

        // 5-second idle CPU sample
        await Task.Delay(300);
        var idleCpuStart = hostProc.TotalProcessorTime;
        var idleWall = Stopwatch.StartNew();
        await Task.Delay(5000);
        double idleCpu5sPercent = Math.Round(
            ((hostProc.TotalProcessorTime - idleCpuStart).TotalMilliseconds /
             (idleWall.Elapsed.TotalMilliseconds * Environment.ProcessorCount)) * 100.0,
            3);

        // FindIt-only memory (host + msedgewebview2 processes matching FindIt\WebView2)
        hostProc.Refresh();
        double hostPrivateMb = hostProc.PrivateMemorySize64 / (1024.0 * 1024.0);
        double hostWorkingMb = hostProc.WorkingSet64 / (1024.0 * 1024.0);

        var findItWebViews = GetFindItWebViewProcesses();
        double wvPrivateMb = findItWebViews.Sum(p => p.PrivateMemorySize64) / (1024.0 * 1024.0);
        double wvWorkingMb = findItWebViews.Sum(p => p.WorkingSet64) / (1024.0 * 1024.0);

        var report = new
        {
            batch = "2 (Phases 3, 4, 5)",
            hotkeyRegistered = _hotkeyManager!.Status.IsRegistered,
            trueColdToReactReadyMs = Math.Round(reactReadyMs, 2),
            trueColdToSearchFocusMs = Math.Round(coldToFocusMs, 2),
            cycles = openTimes.Count,
            focusedCycles = focusedCount,
            warmOpenAvgMs = Math.Round(openTimes.Average(), 2),
            warmOpenP95Ms = Math.Round(Percentile(openTimes, 0.95), 2),
            focusAvgMs = Math.Round(focusTimes.Average(), 2),
            focusP95Ms = Math.Round(Percentile(focusTimes, 0.95), 2),
            datasetFiles = 2000,
            indexingAndExtractionMs = Math.Round(indexingAndExtractionMs, 2),
            filenameSearchMs = fnRes.DurationMs,
            fuzzySearchMs = fzRes.DurationMs,
            metadataFilterSearchMs = fltRes.DurationMs,
            ftsContentSearchMs = ftsRes.DurationMs,
            exactPhraseSearchMs = phrRes.DurationMs,
            databaseSizeMb = dbSizeMb,
            hostPrivateMemoryMb = Math.Round(hostPrivateMb, 2),
            hostWorkingSetMb = Math.Round(hostWorkingMb, 2),
            findItWebView2ProcessCount = findItWebViews.Count,
            findItWebView2PrivateMb = Math.Round(wvPrivateMb, 2),
            findItWebView2WorkingMb = Math.Round(wvWorkingMb, 2),
            totalAppPrivateMb = Math.Round(hostPrivateMb + wvPrivateMb, 2),
            totalAppWorkingMb = Math.Round(hostWorkingMb + wvWorkingMb, 2),
            idleCpu5sPercent = idleCpu5sPercent
        };

        var outPath = Path.Combine(screenshotDir ?? AppContext.BaseDirectory, "benchmark_batch2.json");
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

        try { Directory.Delete(tempDatasetDir, true); } catch { /* ignore */ }
        ShutdownApp();
        try
        {
            if (File.Exists(benchDbPath)) File.Delete(benchDbPath);
            if (File.Exists(benchDbPath + "-wal")) File.Delete(benchDbPath + "-wal");
            if (File.Exists(benchDbPath + "-shm")) File.Delete(benchDbPath + "-shm");
        }
        catch { /* ignore */ }
    }

    private static List<Process> GetFindItWebViewProcesses()
    {
        var list = new List<Process>();
        string marker = WebViewHostHelper.UserDataFolder;
        foreach (var p in Process.GetProcessesByName("msedgewebview2"))
        {
            try
            {
                string? cmdLine = TryGetCommandLine(p.Handle);
                if (cmdLine is not null && cmdLine.Contains(marker, StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(p);
                }
            }
            catch { /* ignore */ }
        }
        return list;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(
        IntPtr processHandle, int processInformationClass, IntPtr processInformation, int processInformationLength, out int returnLength);

    private static string? TryGetCommandLine(IntPtr hProcess)
    {
        int size = 4096;
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            int status = NtQueryInformationProcess(hProcess, 60, buffer, size, out _);
            if (status != 0) return null;
            // UNICODE_STRING: Length (ushort), MaximumLength (ushort), padding (4 bytes on x64), Buffer (IntPtr)
            ushort len = (ushort)Marshal.ReadInt16(buffer);
            IntPtr strPtr = Marshal.ReadIntPtr(buffer, IntPtr.Size == 8 ? 8 : 4);
            if (len == 0 || strPtr == IntPtr.Zero) return null;
            return Marshal.PtrToStringUni(strPtr, len / 2);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void CaptureWindow(Window window, string path)
    {
        var source = PresentationSource.FromVisual(window);
        double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
        int x = (int)Math.Round(window.Left * dpiX);
        int y = (int)Math.Round(window.Top * dpiY);
        int w = (int)Math.Round(window.ActualWidth * dpiX);
        int h = (int)Math.Round(window.ActualHeight * dpiY);
        if (w <= 0 || h <= 0) return;
        using var bmp = new Bitmap(w, h);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(w, h));
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    private static double Percentile(List<double> values, double p)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        if (sorted.Length == 0) return 0;
        int idx = Math.Clamp((int)Math.Ceiling(p * sorted.Length) - 1, 0, sorted.Length - 1);
        return sorted[idx];
    }

    private static string? GetArgValue(string[] args, string key)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(key, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        }
        return null;
    }

    private void ShutdownApp()
    {
        SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
        _orchestrator?.Dispose();
        _migrator?.MarkCleanShutdown();
        _dbWriterLock?.Dispose();
        _mainWindow?.ForceClose();
        _floatingWindow?.Close();
        _trayIconService?.Dispose();
        _hotkeyManager?.Dispose();
        _singleInstance?.Dispose();
        Shutdown();
    }
}

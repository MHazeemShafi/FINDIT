using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;

namespace FindIt.Poc.Host;

public partial class FloatingPocWindow : Window
{
    private readonly bool _useComposition;
    private readonly bool _runBenchmark;
    private readonly string? _screenshotDir;

    private IWebView2Adapter? _webViewAdapter;
    private HwndSource? _hwndSource;
    private IntPtr _hwnd;
    private bool _isReady;
    private string _hotkeyStatus = "Not registered";
    private int _cycleCounter;

    private readonly Stopwatch _showStopwatch = new();
    private double _coldStartupMs;
    private double _webViewInitMs;
    private TaskCompletionSource<bool>? _focusTcs;
    private TaskCompletionSource<bool>? _uiReadyTcs;

    public FloatingPocWindow(bool useComposition, bool runBenchmark, string? screenshotDir)
    {
        _useComposition = useComposition;
        _runBenchmark = runBenchmark;
        _screenshotDir = screenshotDir;

        InitializeComponent();

        if (_useComposition)
        {
            // WebView2CompositionControl requires AllowsTransparency or transparent WPF surface to blend
            AllowsTransparency = true;
        }

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Deactivated += OnDeactivated;
        Closed += OnClosed;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);

        // Exclude from Alt+Tab
        var exStyle = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle | NativeMethods.WS_EX_TOOLWINDOW));

        ApplyWindows11Acrylic(isDark: IsSystemDarkTheme());
        PositionOnActiveMonitor();
        RegisterGlobalHotkey();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _coldStartupMs = App.ProcessStopwatch.Elapsed.TotalMilliseconds;

        var initSw = Stopwatch.StartNew();
        _uiReadyTcs = new TaskCompletionSource<bool>();

        var userDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FindItPoc",
            _useComposition ? "WebView2Comp" : "WebView2Std");

        var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder);

        if (_useComposition)
        {
            var comp = new WebView2CompositionControl
            {
                DefaultBackgroundColor = System.Drawing.Color.Transparent
            };
            RootGrid.Children.Add(comp);
            await comp.EnsureCoreWebView2Async(env);
            _webViewAdapter = new CompositionWebViewAdapter(comp);
        }
        else
        {
            var std = new WebView2
            {
                DefaultBackgroundColor = System.Drawing.Color.Transparent
            };
            RootGrid.Children.Add(std);
            await std.EnsureCoreWebView2Async(env);
            _webViewAdapter = new StandardWebViewAdapter(std);
        }

        var core = _webViewAdapter.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;

        var uiDistPath = ResolveUiDistPath();
        core.SetVirtualHostNameToFolderMapping(
            "app.findit.local",
            uiDistPath,
            CoreWebView2HostResourceAccessKind.DenyCors);

        core.WebMessageReceived += OnWebMessageReceived;
        core.Navigate("https://app.findit.local/index.html");

        await _uiReadyTcs.Task;
        _webViewInitMs = initSw.Elapsed.TotalMilliseconds;
        _isReady = true;

        SendHostInfo();
        NotifyShown();

        if (_runBenchmark)
        {
            await RunAutomatedBenchmarkAsync();
        }
    }

    private void ApplyWindows11Acrylic(bool isDark)
    {
        if (_hwnd == IntPtr.Zero) return;

        int darkMode = isDark ? 1 : 0;
        NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

        int corner = NativeMethods.DWMWCP_ROUND;
        NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

        if (!_useComposition)
        {
            var margins = new NativeMethods.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            NativeMethods.DwmExtendFrameIntoClientArea(_hwnd, ref margins);

            int backdrop = NativeMethods.DWMSBT_TRANSIENTWINDOW;
            NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
        }
    }

    private void RegisterGlobalHotkey()
    {
        bool ok = NativeMethods.RegisterHotKey(
            _hwnd,
            NativeMethods.HOTKEY_ID,
            NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT,
            NativeMethods.VK_SPACE);

        if (ok)
        {
            _hotkeyStatus = "Alt + Space registered";
        }
        else
        {
            int err = Marshal.GetLastWin32Error();
            _hotkeyStatus = $"Alt + Space conflict (Win32 error {err})";
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == NativeMethods.HOTKEY_ID)
        {
            handled = true;
            ToggleFloatingWindow();
        }
        return IntPtr.Zero;
    }

    public void ToggleFloatingWindow()
    {
        if (!_isReady) return;

        if (IsVisible)
        {
            Hide();
        }
        else
        {
            ShowAndFocus();
        }
    }

    public void ShowAndFocus()
    {
        _showStopwatch.Restart();
        PositionOnActiveMonitor();
        Show();
        Activate();
        NativeMethods.SetForegroundWindow(_hwnd);
        _webViewAdapter?.FocusControl();
        NotifyShown();
    }

    private void PositionOnActiveMonitor()
    {
        var fg = NativeMethods.GetForegroundWindow();
        IntPtr hMonitor = fg != IntPtr.Zero && fg != _hwnd
            ? NativeMethods.MonitorFromWindow(fg, NativeMethods.MONITOR_DEFAULTTONEAREST)
            : IntPtr.Zero;

        if (hMonitor == IntPtr.Zero && NativeMethods.GetCursorPos(out var pt))
        {
            hMonitor = NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);
        }

        var mi = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (hMonitor == IntPtr.Zero || !NativeMethods.GetMonitorInfo(hMonitor, ref mi))
        {
            return;
        }

        double scaleX = 1.0, scaleY = 1.0;
        if (NativeMethods.GetDpiForMonitor(hMonitor, 0, out uint dpiX, out uint dpiY) == 0)
        {
            scaleX = dpiX / 96.0;
            scaleY = dpiY / 96.0;
        }

        double workLeft = mi.rcWork.Left / scaleX;
        double workTop = mi.rcWork.Top / scaleY;
        double workWidth = (mi.rcWork.Right - mi.rcWork.Left) / scaleX;
        double workHeight = (mi.rcWork.Bottom - mi.rcWork.Top) / scaleY;

        Left = workLeft + (workWidth - Width) / 2.0;
        Top = Math.Min(workTop + Math.Min(140.0, workHeight * 0.16), workTop + workHeight - Height - 24.0);
    }

    private void NotifyShown()
    {
        _cycleCounter++;
        PostEvent("window.shown", new { cycleId = _cycleCounter });
    }

    private void SendHostInfo()
    {
        PostEvent("host.info", new
        {
            rendererMode = _useComposition ? "WebView2CompositionControl" : "Standard WebView2 (DWM Acrylic)",
            hotkeyStatus = _hotkeyStatus,
            systemDark = IsSystemDarkTheme()
        });
    }

    private void PostEvent(string eventName, object payload)
    {
        var json = JsonSerializer.Serialize(new { @event = eventName, payload });
        _webViewAdapter?.CoreWebView2.PostWebMessageAsJson(json);
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var typeProp)) return;
            var type = typeProp.GetString();

            switch (type)
            {
                case "ui.ready":
                    _uiReadyTcs?.TrySetResult(true);
                    break;
                case "window.hide":
                    if (!_runBenchmark) Hide();
                    break;
                case "window.resize":
                    if (root.TryGetProperty("payload", out var rp) &&
                        rp.TryGetProperty("height", out var hp) &&
                        hp.TryGetDouble(out var h))
                    {
                        Height = Math.Clamp(h, 90, 620);
                    }
                    break;
                case "theme.changed":
                    if (root.TryGetProperty("payload", out var tp) &&
                        tp.TryGetProperty("effective", out var ep))
                    {
                        ApplyWindows11Acrylic(ep.GetString() == "dark");
                    }
                    break;
                case "perf.focused":
                    _focusTcs?.TrySetResult(true);
                    break;
            }
        }
        catch
        {
            // Ignore malformed PoC messages
        }
    }

    private async Task RunAutomatedBenchmarkAsync()
    {
        await Task.Delay(500);

        var openTimes = new List<double>(20);
        var focusTimes = new List<double>(20);

        for (int i = 0; i < 20; i++)
        {
            Hide();
            await Task.Delay(100);

            _focusTcs = new TaskCompletionSource<bool>();
            var sw = Stopwatch.StartNew();
            ShowAndFocus();
            var openMs = sw.Elapsed.TotalMilliseconds;
            openTimes.Add(openMs);

            await Task.WhenAny(_focusTcs.Task, Task.Delay(1000));
            var focusMs = sw.Elapsed.TotalMilliseconds;
            focusTimes.Add(focusMs);

            await Task.Delay(60);
        }

        // Capture screenshots if requested
        if (!string.IsNullOrWhiteSpace(_screenshotDir))
        {
            Directory.CreateDirectory(_screenshotDir);
            var tag = _useComposition ? "composition" : "standard";

            // 1. Dark empty
            PostEvent("theme.set", new { mode = "dark" });
            ApplyWindows11Acrylic(true);
            await Task.Delay(350);
            CaptureWindowPng(Path.Combine(_screenshotDir, $"poc_{tag}_dark_empty.png"));

            // 2. Dark expanded (sample query)
            PostEvent("demo.setQuery", new { query = "a" });
            await Task.Delay(450);
            CaptureWindowPng(Path.Combine(_screenshotDir, $"poc_{tag}_dark_expanded.png"));

            // 3. Light expanded (sample query)
            PostEvent("theme.set", new { mode = "light" });
            ApplyWindows11Acrylic(false);
            await Task.Delay(450);
            CaptureWindowPng(Path.Combine(_screenshotDir, $"poc_{tag}_light_expanded.png"));
            PostEvent("demo.setQuery", new { query = "" });
        }

        // Measure idle CPU over 1000ms while hidden
        Hide();
        await Task.Delay(200);
        var proc = Process.GetCurrentProcess();
        var cpuStart = proc.TotalProcessorTime;
        var wallStart = Stopwatch.StartNew();
        await Task.Delay(1000);
        var cpuDeltaMs = (proc.TotalProcessorTime - cpuStart).TotalMilliseconds;
        var wallMs = wallStart.Elapsed.TotalMilliseconds;
        var idleCpuPercent = Math.Round((cpuDeltaMs / (wallMs * Environment.ProcessorCount)) * 100.0, 2);

        proc.Refresh();
        var privateMb = proc.PrivateMemorySize64 / (1024.0 * 1024.0);
        var workingSetMb = proc.WorkingSet64 / (1024.0 * 1024.0);

        var screens = System.Windows.Forms.Screen.AllScreens
            .Select((s, idx) => $"{idx + 1}:{s.Bounds.Width}x{s.Bounds.Height}(Primary={s.Primary})")
            .ToArray();

        var result = new
        {
            renderer = _useComposition ? "WebView2CompositionControl" : "Standard WebView2 (HwndHost + DWM Acrylic)",
            hotkeyStatus = _hotkeyStatus,
            screens,
            coldStartupMs = Math.Round(_coldStartupMs, 2),
            webViewInitMs = Math.Round(_webViewInitMs, 2),
            cycles = openTimes.Count,
            warmOpenAvgMs = Math.Round(openTimes.Average(), 2),
            warmOpenP95Ms = Math.Round(Percentile(openTimes, 0.95), 2),
            warmOpenMaxMs = Math.Round(openTimes.Max(), 2),
            focusAvgMs = Math.Round(focusTimes.Average(), 2),
            focusP95Ms = Math.Round(Percentile(focusTimes, 0.95), 2),
            focusMaxMs = Math.Round(focusTimes.Max(), 2),
            privateMemoryMb = Math.Round(privateMb, 2),
            workingSetMb = Math.Round(workingSetMb, 2),
            idleCpuPercent
        };

        var outPath = Path.Combine(
            _screenshotDir ?? AppContext.BaseDirectory,
            _useComposition ? "benchmark_composition.json" : "benchmark_standard.json");
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));

        System.Windows.Application.Current.Shutdown();
    }

    private void CaptureWindowPng(string path)
    {
        var source = PresentationSource.FromVisual(this);
        var dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        var dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        int pxLeft = (int)Math.Round(Left * dpiX);
        int pxTop = (int)Math.Round(Top * dpiY);
        int pxWidth = (int)Math.Round(ActualWidth * dpiX);
        int pxHeight = (int)Math.Round(ActualHeight * dpiY);

        if (pxWidth <= 0 || pxHeight <= 0) return;

        using var bmp = new Bitmap(pxWidth, pxHeight);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(pxLeft, pxTop, 0, 0, new System.Drawing.Size(pxWidth, pxHeight));
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    private static double Percentile(List<double> values, double p)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        if (sorted.Length == 0) return 0;
        int idx = Math.Clamp((int)Math.Ceiling(p * sorted.Length) - 1, 0, sorted.Length - 1);
        return sorted[idx];
    }

    private static bool IsSystemDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("AppsUseLightTheme");
            return val is int i && i == 0;
        }
        catch
        {
            return true;
        }
    }

    private static string ResolveUiDistPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "FindIt.Poc.UI", "dist");
            if (Directory.Exists(candidate)) return candidate;
            var sibling = Path.Combine(dir.FullName, "dist");
            if (File.Exists(Path.Combine(sibling, "index.html"))) return sibling;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate FindIt.Poc.UI/dist. Run 'npm run build' in FindIt.Poc.UI first.");
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        if (_isReady && !_runBenchmark)
        {
            Hide();
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_hwnd != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(_hwnd, NativeMethods.HOTKEY_ID);
        }
        _hwndSource?.RemoveHook(WndProc);
    }

    private interface IWebView2Adapter
    {
        CoreWebView2 CoreWebView2 { get; }
        void FocusControl();
    }

    private sealed class StandardWebViewAdapter(WebView2 control) : IWebView2Adapter
    {
        public CoreWebView2 CoreWebView2 => control.CoreWebView2;
        public void FocusControl() => control.Focus();
    }

    private sealed class CompositionWebViewAdapter(WebView2CompositionControl control) : IWebView2Adapter
    {
        public CoreWebView2 CoreWebView2 => control.CoreWebView2;
        public void FocusControl() => control.Focus();
    }
}

using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using FindIt.Core.Contracts;
using FindIt.Core.Models;
using FindIt.Desktop.Services;
using FindIt.Windows;
using Microsoft.Web.WebView2.Core;

namespace FindIt.Desktop;

public partial class FloatingSearchWindow : Window
{
    private readonly BridgeRouter _bridgeRouter;
    private readonly SettingsStore _settingsStore;
    private IntPtr _hwnd;
    private bool _isReady;
    private bool _suppressAutoHide;
    private int _cycleCounter;

    public bool IsReady => _isReady;
    public event Action? Ready;

    public FloatingSearchWindow(BridgeRouter bridgeRouter, SettingsStore settingsStore)
    {
        _bridgeRouter = bridgeRouter;
        _settingsStore = settingsStore;

        InitializeComponent();

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Deactivated += OnDeactivated;
    }

    public void SetSuppressAutoHide(bool suppress) => _suppressAutoHide = suppress;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        DwmBackdropHelper.HideFromAltTab(_hwnd);
        ApplyTheme(_settingsStore.Current.Theme);
        MonitorPositioner.PositionOnActiveMonitor(this, _hwnd);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_isReady) return;

        var env = await WebViewHostHelper.GetSharedEnvironmentAsync();
        await WebView.EnsureCoreWebView2Async(env);

        var uiDist = WebViewHostHelper.ResolveUiDistPath();
        WebViewHostHelper.ConfigureHardenedWebView(WebView.CoreWebView2, uiDist);

        WebView.CoreWebView2.WebMessageReceived += async (_, args) =>
        {
            var response = await _bridgeRouter.HandleMessageAsync(args.WebMessageAsJson);
            var json = JsonSerializer.Serialize(response, BridgeJsonOptions.Default);
            WebView.CoreWebView2.PostWebMessageAsJson(json);
        };

        _bridgeRouter.UiReadyReceived += OnUiReady;
        WebView.CoreWebView2.Navigate($"https://{WebViewHostHelper.VirtualHostName}/index.html#floating");
    }

    private void OnUiReady()
    {
        if (_isReady) return;
        _isReady = true;
        Dispatcher.Invoke(() => Ready?.Invoke());
    }

    public void ApplyTheme(ThemePreference preference)
    {
        if (_hwnd == IntPtr.Zero) return;
        bool isDark = preference switch
        {
            ThemePreference.Dark => true,
            ThemePreference.Light => false,
            _ => DwmBackdropHelper.IsSystemDarkTheme()
        };
        DwmBackdropHelper.ApplyFloatingAcrylic(_hwnd, isDark);
    }

    public void ShowAndFocus()
    {
        if (!_isReady) return;
        MonitorPositioner.PositionOnActiveMonitor(this, _hwnd);
        Show();
        Activate();
        MonitorPositioner.ActivateWindow(_hwnd);
        WebView.Focus();
        _cycleCounter++;
        PostEvent("window.shown", new { cycleId = _cycleCounter });
    }

    public void ToggleVisibility()
    {
        if (!_isReady) return;
        if (IsVisible) Hide();
        else ShowAndFocus();
    }

    public void SetTargetSize(double height, double? width = null)
    {
        Height = Math.Clamp(height, 90, 620);
        if (width.HasValue)
        {
            double targetW = Math.Clamp(width.Value, 640, 960);
            if (Math.Abs(Width - targetW) > 1.0)
            {
                double delta = targetW - Width;
                Width = targetW;
                Left = Math.Max(24, Left - delta / 2.0);
            }
        }
    }

    public void PostEvent(string eventName, object? payload = null)
    {
        if (WebView.CoreWebView2 is null) return;
        var json = JsonSerializer.Serialize(BridgeEvent.Create(eventName, payload), BridgeJsonOptions.Default);
        WebView.CoreWebView2.PostWebMessageAsJson(json);
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        if (_isReady && !_suppressAutoHide)
        {
            Hide();
        }
    }
}

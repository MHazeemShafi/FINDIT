using System.ComponentModel;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using FindIt.Core.Contracts;
using FindIt.Core.Models;
using FindIt.Desktop.Services;
using FindIt.Windows;

namespace FindIt.Desktop;

public partial class MainWindow : Window
{
    private readonly BridgeRouter _bridgeRouter;
    private readonly SettingsStore _settingsStore;
    private IntPtr _hwnd;
    private bool _isReady;
    private bool _allowClose;

    public MainWindow(BridgeRouter bridgeRouter, SettingsStore settingsStore)
    {
        _bridgeRouter = bridgeRouter;
        _settingsStore = settingsStore;

        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        ApplyTheme(_settingsStore.Current.Theme);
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

        WebView.CoreWebView2.Navigate($"https://{WebViewHostHelper.VirtualHostName}/index.html#main");
        _isReady = true;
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
        DwmBackdropHelper.ApplyMainWindowTheme(_hwnd, isDark);
    }

    public void PostEvent(string eventName, object? payload = null)
    {
        if (WebView.CoreWebView2 is null) return;
        var json = JsonSerializer.Serialize(BridgeEvent.Create(eventName, payload), BridgeJsonOptions.Default);
        WebView.CoreWebView2.PostWebMessageAsJson(json);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose) return;

        if (_settingsStore.Current.StayInTray)
        {
            e.Cancel = true;
            Hide();
        }
        else
        {
            System.Windows.Application.Current.Shutdown();
        }
    }
}

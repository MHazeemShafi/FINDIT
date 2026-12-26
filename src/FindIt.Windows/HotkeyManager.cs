using System.Runtime.InteropServices;
using System.Windows.Interop;
using FindIt.Core.Logging;
using FindIt.Core.Models;

namespace FindIt.Windows;

public sealed record HotkeyStatus(bool IsRegistered, string DisplayText, string? ErrorMessage);

public sealed class HotkeyManager : IDisposable
{
    private const int HotkeyId = 0x9001;
    private const int TestHotkeyId = 0x9002;

    private readonly IAppLogger _logger;
    private HwndSource? _source;
    private bool _isRegistered;

    public HotkeyConfig CurrentConfig { get; private set; } = HotkeyConfig.Default;
    public HotkeyStatus Status { get; private set; } = new(false, HotkeyConfig.Default.DisplayText, "Not initialized");

    public event Action? HotkeyPressed;

    public HotkeyManager(IAppLogger logger)
    {
        _logger = logger;
    }

    public HotkeyStatus Register(HotkeyConfig config)
    {
        EnsureMessageWindow();
        Unregister();

        CurrentConfig = config;
        uint mods = config.Modifiers | NativeMethods.MOD_NOREPEAT;
        bool ok = NativeMethods.RegisterHotKey(_source!.Handle, HotkeyId, mods, config.VirtualKey);

        if (ok)
        {
            _isRegistered = true;
            Status = new HotkeyStatus(true, config.DisplayText, null);
            _logger.Info("Hotkey", $"Registered global shortcut: {config.DisplayText}");
        }
        else
        {
            int err = Marshal.GetLastWin32Error();
            _isRegistered = false;
            string reason = err == 1409
                ? $"{config.DisplayText} is already claimed by another application or Windows shortcut."
                : $"Failed to register {config.DisplayText} (Win32 error {err}).";
            Status = new HotkeyStatus(false, config.DisplayText, reason);
            _logger.Warn("Hotkey", reason);
        }

        return Status;
    }

    public HotkeyStatus TestCandidate(HotkeyConfig candidate)
    {
        EnsureMessageWindow();
        bool sameAsCurrent = _isRegistered
            && candidate.Modifiers == CurrentConfig.Modifiers
            && candidate.VirtualKey == CurrentConfig.VirtualKey;
        if (sameAsCurrent)
        {
            return new HotkeyStatus(true, candidate.DisplayText, null);
        }

        uint mods = candidate.Modifiers | NativeMethods.MOD_NOREPEAT;
        bool ok = NativeMethods.RegisterHotKey(_source!.Handle, TestHotkeyId, mods, candidate.VirtualKey);
        if (ok)
        {
            NativeMethods.UnregisterHotKey(_source.Handle, TestHotkeyId);
            return new HotkeyStatus(true, candidate.DisplayText, null);
        }

        int err = Marshal.GetLastWin32Error();
        string reason = err == 1409
            ? $"{candidate.DisplayText} conflicts with an existing shortcut."
            : $"Unavailable (Win32 error {err}).";
        return new HotkeyStatus(false, candidate.DisplayText, reason);
    }

    public void Unregister()
    {
        if (_source is not null && _isRegistered)
        {
            NativeMethods.UnregisterHotKey(_source.Handle, HotkeyId);
            _isRegistered = false;
        }
    }

    private void EnsureMessageWindow()
    {
        if (_source is not null) return;
        var parameters = new HwndSourceParameters("FindItHotkeySink")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            HotkeyPressed?.Invoke();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Unregister();
        _source?.RemoveHook(WndProc);
        _source?.Dispose();
        _source = null;
    }
}

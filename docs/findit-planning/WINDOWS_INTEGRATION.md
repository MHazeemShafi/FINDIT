# FindIt — Windows Integration & Windowing Specification

---

## 1. Dual-Window Architecture

FindIt separates its two UI surfaces into **two distinct native WPF windows** hosting dedicated WebView2 instances (sharing one `CoreWebView2Environment` user data folder to minimize memory):

1. **`FloatingSearchWindow` (Transient Spotlight Bar):**
   - Separate native borderless window (`WindowStyle="None"`, `ResizeMode="NoResize"`, `ShowInTaskbar="False"`, `Topmost="True"` while visible).
   - **Pre-warmed & Hidden:** Created and initialized at startup (or first launch) and kept hidden (`Hide()`) when dismissed, rather than destroyed/recreated, so `Alt + Space` appears in `<250 ms`.
   - **Alt+Tab Exclusion:** Apply `WS_EX_TOOLWINDOW` extended style so the floating bar does not clutter `Alt + Tab`.
   - **Auto-Dismiss:** Hides on `Esc` (after clearing query/preview), on opening a result, or on `Deactivated` (clicking outside), unless pinned/locked by an open modal dialog.

2. **`MainWindow` (Full Management Application):**
   - Standard resizable desktop window (`ShowInTaskbar="True"`, `MinWidth="900"`, `MinHeight="600"`).
   - Created lazily when the user opens Settings, Onboarding, Indexed Locations, or selects "Open FindIt" from the tray.
   - **Close Behavior:** If "Stay in system tray" is enabled, closing `MainWindow` hides/closes the window cleanly while keeping the background host & indexer alive; if "Only run when manually opened" is selected, closing `MainWindow` triggers graceful shutdown.

---

## 2. Transparency, Backdrop Blur & Composition

- **Primary Platform — Windows 11 (Build 22621+):**
  - Use `DwmSetWindowAttribute` with `DWMWA_SYSTEMBACKDROP_TYPE (38)` = `DWMSBT_TRANSIENTWINDOW (3)` (Acrylic) and `DWMWA_WINDOW_CORNER_PREFERENCE (33)` = `DWMWCP_ROUND (2)`.
  - Extend glass frame (`DwmExtendFrameIntoClientArea` with `-1` margins) and set `WebView2.DefaultBackgroundColor = System.Drawing.Color.Transparent`.
  - React root renders `--bg-glass` (`rgba(25,28,35,0.72)` dark / `rgba(255,255,255,0.78)` light) **without** stacking a redundant heavy CSS `backdrop-filter: blur()` over native Acrylic, avoiding double-blur GPU overhead.
- **Windows 10 Compatibility (Evaluated Separately):**
  - `DWMWA_SYSTEMBACKDROP_TYPE` is unavailable on Windows 10. Windows 10 compatibility (`SetWindowCompositionAttribute` `ACCENT_ENABLE_ACRYLICBLURBEHIND` or `--bg-glass-fallback` 94% opaque surface) will be evaluated separately after the Windows 11 Phase 1 PoC succeeds.
- **Airspace Mitigation:**
  - All floating popovers, tooltips, and context menus render **inside** the React WebView2 DOM (via Radix UI), never as WPF overlays on top of `HwndHost`, avoiding airspace clipping while keeping standard `WebView2` hardware-accelerated frame rates. (`WebView2CompositionControl` remains our documented fallback if native WPF overlays are ever needed.)

---

## 3. Global Shortcut (`Alt + Space`)

- **API:** Win32 `RegisterHotKey(hwnd, HOTKEY_ID, MOD_ALT | MOD_NOREPEAT, VK_SPACE)` on a dedicated message-only or hidden helper `HwndSource`.
- **Conflict Handling:**
  - `Alt + Space` is also the Windows system menu shortcut for the active window, and tools like PowerToys Run / Everything may claim it.
  - If `RegisterHotKey` returns `false` (`ERROR_HOTKEY_ALREADY_REGISTERED`, `1409`), FindIt:
    1. Does **not** pretend the shortcut works.
    2. Shows a tray notification / Settings warning explaining the conflict.
    3. Offers one-click alternative presets (`Ctrl + Space`, `Ctrl + Alt + F`, `Alt + Shift + Space`) or custom key recording.
- **Re-registration:** Unregister old hotkey before registering new; re-verify on `WM_DISPLAYCHANGE` / session unlock (`WM_WTSSESSION_CHANGE`).

---

## 4. Active-Monitor, Multi-Monitor & Mixed-DPI Placement

- **Manifest:** `<dpiAwareness>PerMonitorV2</dpiAwareness>` in `app.manifest`.
- **Active Monitor Detection:**
  1. Check `GetForegroundWindow()` → `MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST)`.
  2. Fallback to `GetCursorPos()` → `MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST)`.
- **Work Area Calculation:**
  - Call `GetMonitorInfo` to obtain `rcWork` (excludes taskbar regardless of top/bottom/left/right taskbar placement).
  - Convert physical pixels to WPF DIPs using that specific monitor's DPI (`GetDpiForMonitor` / `VisualTreeHelper.GetDpi`).
  - Position horizontally centered in `rcWork`, vertically at `rcWork.Top + min(140px, rcWork.Height * 0.16)`, clamped so `Bottom <= rcWork.Bottom - 24px`.
- **Display Disconnect / Sleep / Resume:** Listen to `SystemEvents.DisplaySettingsChanged` and `SystemEvents.PowerModeChanged`; if the floating window is off-screen, reset position on next show.

---

## 5. System Tray, Startup & Single-Instance Lifecycle

- **Single-Instance:** Named `Mutex` (`Local\FindIt_SingleInstance_<UserSID>`) + Named Pipe (`FindIt_IPC_<UserSID>`). Launching a second instance sends an `ActivateMainWindow` or `ToggleSearch` command over the pipe to the running instance and exits immediately.
- **System Tray:** `H.NotifyIcon.Wpf` (MIT) with left-click → Toggle Quick Search, double-click → Open Main Window, and right-click menu:
  - *Quick Search (`Alt + Space`)*
  - *Open FindIt*
  - *Pause / Resume Indexing*
  - *Exit FindIt*
- **Windows Startup:**
  - **Option A (Start with Windows):** Write `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\FindIt` = `"<exe>" --background` (no admin required).
  - **Option B (Manual only):** Remove the `Run` registry value.
  - **Uninstall Cleanup:** Velopack uninstall hook removes the `Run` registry entry and offers optional removal of `%LocalAppData%\FindIt` index data.
- **Focus & Full-Screen Apps:** When `Alt + Space` is pressed, use `SetForegroundWindow` (valid because global hotkey press grants foreground activation rights in Windows). If a full-screen exclusive DirectX game is active, respect user focus or allow normal Windows behavior without forcing crash-prone topmost loops.

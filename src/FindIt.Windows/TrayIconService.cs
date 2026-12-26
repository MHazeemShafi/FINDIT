using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using H.NotifyIcon;

namespace FindIt.Windows;

public sealed class TrayIconService : IDisposable
{
    private TaskbarIcon? _trayIcon;
    private Icon? _generatedIcon;

    public event Action? OpenSearchRequested;
    public event Action? OpenMainWindowRequested;
    public event Action? ExitRequested;

    public void Initialize()
    {
        if (_trayIcon is not null) return;

        _generatedIcon = CreateMinimalIcon();

        var menu = new System.Windows.Controls.ContextMenu();

        var searchItem = new System.Windows.Controls.MenuItem { Header = "Quick Search (Alt + Space)" };
        searchItem.Click += (_, _) => OpenSearchRequested?.Invoke();

        var openItem = new System.Windows.Controls.MenuItem { Header = "Open FindIt" };
        openItem.Click += (_, _) => OpenMainWindowRequested?.Invoke();

        var exitItem = new System.Windows.Controls.MenuItem { Header = "Exit FindIt" };
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(searchItem);
        menu.Items.Add(openItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exitItem);

        _trayIcon = new TaskbarIcon
        {
            Icon = _generatedIcon,
            ToolTipText = "FindIt — Universal Local Search (Phase 1B Shell)",
            ContextMenu = menu
        };

        _trayIcon.TrayLeftMouseDown += (_, _) => OpenSearchRequested?.Invoke();
        _trayIcon.TrayMouseDoubleClick += (_, _) => OpenMainWindowRequested?.Invoke();
        _trayIcon.ForceCreate();
    }

    public void UpdateTooltip(string text)
    {
        if (_trayIcon is not null)
        {
            _trayIcon.ToolTipText = text;
        }
    }

    private static Icon CreateMinimalIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(Color.FromArgb(57, 133, 255));
        g.FillEllipse(bgBrush, 2, 2, 28, 28);

        using var pen = new Pen(Color.White, 2.8f);
        g.DrawEllipse(pen, 9, 9, 10, 10);
        g.DrawLine(pen, 18, 18, 23, 23);

        return Icon.FromHandle(bmp.GetHicon());
    }

    public void Dispose()
    {
        _trayIcon?.Dispose();
        _trayIcon = null;
        _generatedIcon?.Dispose();
        _generatedIcon = null;
    }
}

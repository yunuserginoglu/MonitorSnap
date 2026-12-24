using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace MonitorSnap;

internal sealed class TrayHost : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;
    private readonly ContextMenuStrip _menu;
    private readonly Font _boldFont;
    private readonly ToolStripMenuItem _openItem;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _reloadItem;
    private readonly ToolStripMenuItem? _adminItem;
    private readonly ToolStripMenuItem _exitItem;
    private bool _shownMinimizeHint;
    private bool _disposed;

    public TrayHost(
        Action onOpen,
        Action<bool> onTogglePause,
        Action onReload,
        Action onRelaunchAdmin,
        Action onExit)
    {
        _trayIcon = LoadAppIcon();
        _menu = new ContextMenuStrip();
        _boldFont = new Font(_menu.Font, FontStyle.Bold);

        _openItem = new ToolStripMenuItem(Loc.T("TrayOpen"))
        {
            Font = _boldFont
        };
        _openItem.Click += (_, _) => onOpen();

        _pauseItem = new ToolStripMenuItem(Loc.T("TrayPause"))
        {
            CheckOnClick = true
        };
        _pauseItem.CheckedChanged += (_, _) => onTogglePause(_pauseItem.Checked);

        _reloadItem = new ToolStripMenuItem(Loc.T("TrayReload"));
        _reloadItem.Click += (_, _) => onReload();

        _menu.Items.Add(_openItem);
        _menu.Items.Add(_pauseItem);
        _menu.Items.Add(_reloadItem);

        if (!AdminHelper.IsCurrentProcessElevated())
        {
            _adminItem = new ToolStripMenuItem(Loc.T("TrayRelaunchAdmin"));
            _adminItem.Click += (_, _) => onRelaunchAdmin();
            _menu.Items.Add(_adminItem);
        }

        _menu.Items.Add(new ToolStripSeparator());

        _exitItem = new ToolStripMenuItem(Loc.T("TrayExit"));
        _exitItem.Click += (_, _) => onExit();
        _menu.Items.Add(_exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "MonitorSnap",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                onOpen();
            }
        };
    }

    public void RefreshLanguage()
    {
        _openItem.Text = Loc.T("TrayOpen");
        _pauseItem.Text = Loc.T("TrayPause");
        _reloadItem.Text = Loc.T("TrayReload");
        if (_adminItem is not null)
        {
            _adminItem.Text = Loc.T("TrayRelaunchAdmin");
        }

        _exitItem.Text = Loc.T("TrayExit");
    }

    private static Icon LoadAppIcon()
    {
        try
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            string? resourceName = asm.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("MonitorSnap.ico", StringComparison.OrdinalIgnoreCase));

            if (resourceName is not null)
            {
                using Stream? stream = asm.GetManifestResourceStream(resourceName);
                if (stream is not null)
                {
                    return new Icon(stream, new Size(32, 32));
                }
            }
        }
        catch
        {
        }

        return TrayIconFactory.CreateDualMonitorIcon();
    }

    public void UpdateState(string hotkey, bool isPaused)
    {
        if (_pauseItem.Checked != isPaused)
        {
            _pauseItem.Checked = isPaused;
        }

        string tooltip = isPaused
            ? Loc.T("TrayTooltipPaused")
            : $"MonitorSnap ({hotkey})";
        _notifyIcon.Text = tooltip.Length <= 63 ? tooltip : tooltip[..63];
    }

    public void ShowMinimizeHintOnce()
    {
        if (_shownMinimizeHint)
        {
            return;
        }

        _shownMinimizeHint = true;
        ShowInfo(Loc.T("TrayHintMinimized"), 2400);
    }

    public void ShowInfo(string message, int timeoutMs = 2000)
    {
        _notifyIcon.ShowBalloonTip(timeoutMs, "MonitorSnap", message, ToolTipIcon.Info);
    }

    public void ShowWarning(string message, int timeoutMs = 4000)
    {
        _notifyIcon.ShowBalloonTip(timeoutMs, "MonitorSnap", message, ToolTipIcon.Warning);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _boldFont.Dispose();
        _trayIcon.Dispose();
    }
}

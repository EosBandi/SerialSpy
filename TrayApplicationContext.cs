using System.Diagnostics;
using System.Reflection;
using Timer = System.Windows.Forms.Timer;

namespace SerialSpy;

/// <summary>Owns the tray icon, the hidden device watcher and the port list popup.</summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly Settings _settings;
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _autostartItem;
    private readonly ToolStripMenuItem _baudMenu;
    private readonly DeviceChangeWatcher _watcher;
    private readonly Timer _debounce;
    private readonly PortListForm _form;

    private List<SerialPortInfo> _ports = new();
    private readonly Dictionary<string, DateTime> _firstSeen = new(StringComparer.OrdinalIgnoreCase);
    private string? _lastArrivedPort;
    private Icon? _icon;

    public TrayApplicationContext()
    {
        _settings = Settings.Load();

        _form = new PortListForm(() => _settings.DefaultBaud, OpenTerminal);
        _form.RefreshRequested += () => Refresh(notify: true);

        _baudMenu = new ToolStripMenuItem("Default baud rate");
        _autostartItem = new ToolStripMenuItem("Start with Windows", null, (_, _) => ToggleAutostart())
        {
            CheckOnClick = false,
            Checked = Autostart.IsEnabled(),
        };
        _menu = BuildMenu();

        _tray = new NotifyIcon
        {
            ContextMenuStrip = _menu,
            Text = "SerialSpy",
            Visible = true,
        };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ToggleList(); };
        _tray.BalloonTipClicked += (_, _) => OnBalloonClicked();

        _debounce = new Timer { Interval = 700 };
        _debounce.Tick += (_, _) => { _debounce.Stop(); Refresh(notify: true); };

        _watcher = new DeviceChangeWatcher();
        _watcher.DevicesChanged += () => { _debounce.Stop(); _debounce.Start(); };
        _watcher.ShowRequested += ShowList;

        Refresh(notify: false);
    }

    // ---- menu ------------------------------------------------------------------------------

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();

        var show = new ToolStripMenuItem("Show serial ports", null, (_, _) => ShowList());
        show.Font = new Font(show.Font, FontStyle.Bold);
        menu.Items.Add(show);
        menu.Items.Add(new ToolStripMenuItem("Refresh", null, (_, _) => Refresh(notify: true)));
        menu.Items.Add(new ToolStripSeparator());

        RebuildBaudMenu();
        menu.Items.Add(_baudMenu);
        menu.Items.Add(_autostartItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("About SerialSpy…", null, (_, _) => ShowAbout()));
        menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitThread()));
        return menu;
    }

    private void RebuildBaudMenu()
    {
        _baudMenu.DropDownItems.Clear();
        foreach (var rate in Settings.BaudRates)
        {
            int r = rate;
            _baudMenu.DropDownItems.Add(new ToolStripMenuItem(r.ToString(), null, (_, _) =>
            {
                _settings.DefaultBaud = r;
                _settings.Save();
                RebuildBaudMenu();
                _form.SetPorts(_ports, _firstSeen);
            })
            { Checked = r == _settings.DefaultBaud });
        }
    }

    private void ToggleAutostart()
    {
        try
        {
            bool enable = !_autostartItem.Checked;
            Autostart.SetEnabled(enable);
            _autostartItem.Checked = Autostart.IsEnabled();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not update the Run registry key:\n{ex.Message}", "SerialSpy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ShowAbout()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?";
        var ss = TerminalLauncher.SimplySerialPath ?? "not found";
        var wt = TerminalLauncher.WindowsTerminalPath ?? "not found (will use a plain console)";
        MessageBox.Show(
            $"SerialSpy {version}\n\nWatches serial ports and opens SimplySerial on double-click.\n\n" +
            $"SimplySerial: {ss}\nWindows Terminal: {wt}\n\n" +
            "Left-click the tray icon to list ports. Right-click a port for other baud rates.",
            "About SerialSpy", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // ---- list popup --------------------------------------------------------------------------

    private void ToggleList()
    {
        if (_form.Visible) _form.Hide();
        else if (!_form.WasJustHidden) ShowList();
    }

    private void ShowList()
    {
        Refresh(notify: true);
        _form.ShowNearCursor();
    }

    // ---- enumeration & notifications ----------------------------------------------------------

    private void Refresh(bool notify)
    {
        List<SerialPortInfo> current;
        try
        {
            current = SerialPortEnumerator.Enumerate();
        }
        catch (Exception ex)
        {
            _tray.Text = Truncate($"SerialSpy – enumeration failed: {ex.Message}", 127);
            return;
        }

        var oldKeys = _ports.Select(p => p.Key).ToHashSet();
        var newKeys = current.Select(p => p.Key).ToHashSet();
        var added = current.Where(p => !oldKeys.Contains(p.Key)).ToList();
        var removed = _ports.Where(p => !newKeys.Contains(p.Key)).ToList();

        var now = DateTime.Now;
        foreach (var p in removed) _firstSeen.Remove(p.PortName);
        foreach (var p in added) _firstSeen[p.PortName] = now;

        _ports = current;
        UpdateTrayIcon();
        _form.SetPorts(_ports, _firstSeen);

        if (notify && (added.Count > 0 || removed.Count > 0))
            Notify(added, removed);
    }

    private void UpdateTrayIcon()
    {
        var old = _icon;
        _icon = TrayIconRenderer.Render(_ports.Count);
        _tray.Icon = _icon;
        old?.Dispose();

        string tip = _ports.Count == 0
            ? "SerialSpy – no serial ports"
            : $"SerialSpy – {_ports.Count} port{(_ports.Count == 1 ? "" : "s")}: {string.Join(", ", _ports.Select(p => p.PortName))}";
        _tray.Text = Truncate(tip, 127);
    }

    private void Notify(List<SerialPortInfo> added, List<SerialPortInfo> removed)
    {
        string title;
        string body;
        ToolTipIcon icon;

        if (added.Count > 0)
        {
            _lastArrivedPort = added.Count == 1 ? added[0].PortName : null;
            title = added.Count == 1 ? $"{added[0].PortName} connected" : $"{added.Count} serial ports connected";
            body = string.Join("\n", added.Select(p => p.OneLine));
            if (removed.Count > 0) body += "\nRemoved: " + string.Join(", ", removed.Select(p => p.PortName));
            body += added.Count == 1 ? $"\nClick to open SimplySerial at {_settings.DefaultBaud}." : "\nClick to show the port list.";
            icon = ToolTipIcon.Info;
        }
        else
        {
            _lastArrivedPort = null;
            title = removed.Count == 1 ? $"{removed[0].PortName} removed" : $"{removed.Count} serial ports removed";
            body = string.Join("\n", removed.Select(p => p.OneLine));
            icon = ToolTipIcon.None;
        }

        _tray.ShowBalloonTip(5000, Truncate(title, 63), Truncate(body, 255), icon);
    }

    private void OnBalloonClicked()
    {
        var port = _lastArrivedPort is null ? null : _ports.FirstOrDefault(p => p.PortName.Equals(_lastArrivedPort, StringComparison.OrdinalIgnoreCase));
        _lastArrivedPort = null;
        if (port is not null) OpenTerminal(port, _settings.DefaultBaud);
        else ShowList();
    }

    // ---- actions -----------------------------------------------------------------------------

    private void OpenTerminal(SerialPortInfo port, int baud)
    {
        try
        {
            TerminalLauncher.Open(port, baud);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open {port.PortName}:\n\n{ex.Message}", "SerialSpy", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    protected override void ExitThreadCore()
    {
        _tray.Visible = false;
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _debounce.Dispose();
            _watcher.Dispose();
            _tray.Dispose();
            _menu.Dispose();
            _form.Dispose();
            _icon?.Dispose();
        }
        base.Dispose(disposing);
    }
}

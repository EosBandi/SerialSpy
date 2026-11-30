using System.Diagnostics;

namespace SerialSpy;

/// <summary>Compact always-on-top popup listing the present serial ports. Hides itself when it loses focus.</summary>
internal sealed class PortListForm : Form
{
    private static readonly TimeSpan RecentWindow = TimeSpan.FromMinutes(2);

    private readonly ListView _list;
    private readonly Label _status;
    private readonly Func<int> _defaultBaud;
    private readonly Action<SerialPortInfo, int> _open;
    private readonly Stopwatch _sinceHidden = new();
    private readonly Font _boldFont;

    public event Action? RefreshRequested;

    public PortListForm(Func<int> defaultBaud, Action<SerialPortInfo, int> open)
    {
        _defaultBaud = defaultBaud;
        _open = open;

        Text = "SerialSpy – serial ports";
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        MinimizeBox = false;
        MaximizeBox = false;
        KeyPreview = true;
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(640, 260);
        _boldFont = new Font(Font, FontStyle.Bold);

        _list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
            HideSelection = false,
            ShowItemToolTips = true,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            BorderStyle = BorderStyle.None,
        };
        _list.Columns.Add("Port", 64);
        _list.Columns.Add("Name", 200);
        _list.Columns.Add("Driver", 180);
        _list.Columns.Add("VID:PID", 80);
        _list.Columns.Add("Manufacturer", -2);

        _list.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && _list.HitTest(e.Location).Item?.Tag is SerialPortInfo p)
                _open(p, _defaultBaud());
        };
        _list.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && _list.HitTest(e.Location).Item is { Tag: SerialPortInfo p } item)
            {
                item.Selected = true;
                BuildRowMenu(p).Show(_list, e.Location);
            }
        };

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(8, 0, 8, 0) };
        _status = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = SystemColors.GrayText, AutoEllipsis = true };
        var refresh = new Button { Text = "Refresh", Dock = DockStyle.Right, Width = 80, Margin = Padding.Empty, FlatStyle = FlatStyle.System };
        refresh.Click += (_, _) => RefreshRequested?.Invoke();
        bottom.Controls.Add(_status);
        bottom.Controls.Add(refresh);

        Controls.Add(_list);
        Controls.Add(bottom);

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { Hide(); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter && _list.SelectedItems.Count > 0 && _list.SelectedItems[0].Tag is SerialPortInfo p)
            { _open(p, _defaultBaud()); e.Handled = true; }
            else if (e.KeyCode == Keys.F5) { RefreshRequested?.Invoke(); e.Handled = true; }
        };

        Deactivate += (_, _) => HideSoftly();
        FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; HideSoftly(); }
        };
    }

    /// <summary>True when the window was hidden a moment ago, e.g. because the tray click itself deactivated it.</summary>
    public bool WasJustHidden => _sinceHidden.IsRunning && _sinceHidden.ElapsedMilliseconds < 400;

    private void HideSoftly()
    {
        Hide();
        _sinceHidden.Restart();
    }

    public void SetPorts(IReadOnlyList<SerialPortInfo> ports, IReadOnlyDictionary<string, DateTime> firstSeen)
    {
        string? selectedKey = _list.SelectedItems.Count > 0 ? (_list.SelectedItems[0].Tag as SerialPortInfo)?.Key : null;
        var now = DateTime.Now;

        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var p in ports)
        {
            var item = new ListViewItem(p.PortName) { Tag = p };
            item.SubItems.Add(p.DisplayName);
            item.SubItems.Add(p.DriverDescription.Equals(p.DisplayName, StringComparison.OrdinalIgnoreCase) ? "" : p.DriverDescription);
            item.SubItems.Add(p.VidPid);
            item.SubItems.Add(p.Manufacturer ?? "");
            item.ToolTipText = BuildToolTip(p);

            if (firstSeen.TryGetValue(p.PortName, out var seen) && now - seen < RecentWindow)
            {
                item.Font = _boldFont;
                item.ForeColor = Color.FromArgb(0x0B, 0x6E, 0x2F);
            }

            if (p.Key == selectedKey) item.Selected = true;
            _list.Items.Add(item);
        }
        _list.EndUpdate();

        _status.Text = ports.Count == 0
            ? "No serial ports present."
            : $"{ports.Count} port{(ports.Count == 1 ? "" : "s")}  ·  double-click opens SimplySerial at {_defaultBaud()} baud  ·  right-click for other rates";
    }

    public void SelectPort(string portName)
    {
        foreach (ListViewItem item in _list.Items)
        {
            item.Selected = item.Text.Equals(portName, StringComparison.OrdinalIgnoreCase);
            if (item.Selected) item.EnsureVisible();
        }
    }

    public void ShowNearCursor()
    {
        var cursor = Cursor.Position;
        var area = Screen.FromPoint(cursor).WorkingArea;

        int x = Math.Clamp(cursor.X - Width / 2, area.Left, Math.Max(area.Left, area.Right - Width));
        int y = cursor.Y + Height + 16 > area.Bottom
            ? Math.Max(area.Top, area.Bottom - Height - 8)
            : cursor.Y + 8;
        Location = new Point(x, y);

        Show();
        Activate();
        _list.Focus();
    }

    private ContextMenuStrip BuildRowMenu(SerialPortInfo p)
    {
        var menu = new ContextMenuStrip();
        int def = _defaultBaud();

        var open = new ToolStripMenuItem($"Open {p.PortName} at {def} baud", null, (_, _) => _open(p, def))
        {
            Font = _boldFont,
        };
        menu.Items.Add(open);

        var other = new ToolStripMenuItem("Open at…");
        foreach (var rate in Settings.BaudRates)
        {
            int r = rate;
            other.DropDownItems.Add(new ToolStripMenuItem(r.ToString(), null, (_, _) => _open(p, r)) { Checked = r == def });
        }
        menu.Items.Add(other);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem($"Copy \"{p.PortName}\"", null, (_, _) => TrySetClipboard(p.PortName)));
        menu.Items.Add(new ToolStripMenuItem("Copy details", null, (_, _) => TrySetClipboard(BuildToolTip(p))));
        return menu;
    }

    private static void TrySetClipboard(string text)
    {
        try { Clipboard.SetText(text); } catch { /* clipboard busy */ }
    }

    private static string BuildToolTip(SerialPortInfo p)
    {
        var lines = new List<string> { p.OneLine };
        if (!string.IsNullOrEmpty(p.Manufacturer)) lines.Add($"Manufacturer: {p.Manufacturer}");
        if (!string.IsNullOrEmpty(p.HardwareId)) lines.Add($"Hardware ID: {p.HardwareId}");
        if (!string.IsNullOrEmpty(p.InstanceId)) lines.Add($"Instance ID: {p.InstanceId}");
        if (!string.IsNullOrEmpty(p.LocationInfo)) lines.Add($"Location: {p.LocationInfo}");
        return string.Join(Environment.NewLine, lines);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _boldFont.Dispose();
        base.Dispose(disposing);
    }
}

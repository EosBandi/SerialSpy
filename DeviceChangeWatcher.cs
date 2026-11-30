namespace SerialSpy;

/// <summary>
/// Hidden top-level window that receives WM_DEVICECHANGE broadcasts (device tree changed)
/// and the "show ports" message posted by a second instance of the app.
/// </summary>
internal sealed class DeviceChangeWatcher : NativeWindow, IDisposable
{
    private const int WM_DEVICECHANGE = 0x0219;
    private const int DBT_DEVNODES_CHANGED = 0x0007;
    private const int DBT_DEVICEARRIVAL = 0x8000;
    private const int DBT_DEVICEREMOVECOMPLETE = 0x8004;

    public event Action? DevicesChanged;
    public event Action? ShowRequested;

    public DeviceChangeWatcher()
    {
        CreateHandle(new CreateParams { Caption = "SerialSpy.DeviceWatcher" });
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_DEVICECHANGE)
        {
            int eventType = (int)(m.WParam.ToInt64() & 0xFFFF);
            if (eventType is DBT_DEVNODES_CHANGED or DBT_DEVICEARRIVAL or DBT_DEVICEREMOVECOMPLETE)
                DevicesChanged?.Invoke();
        }
        else if (Program.ShowPortsMessage != 0 && m.Msg == (int)Program.ShowPortsMessage)
        {
            ShowRequested?.Invoke();
        }

        base.WndProc(ref m);
    }

    public void Dispose() => DestroyHandle();
}

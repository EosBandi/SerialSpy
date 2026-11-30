using System.Text.RegularExpressions;

namespace SerialSpy;

/// <summary>Everything we know about one present COM port.</summary>
internal sealed partial record SerialPortInfo(
    string PortName,
    string? FriendlyName,
    string? DeviceDescription,
    string? BusReportedDescription,
    string? Manufacturer,
    string? HardwareId,
    string InstanceId,
    string? LocationInfo)
{
    /// <summary>Numeric part of COMn, used for sorting and for SimplySerial's -com: argument.</summary>
    public int PortNumber =>
        int.TryParse(PortName.AsSpan(3), out var n) ? n : int.MaxValue;

    public string? Vid => VidRegex().Match(HardwareId ?? InstanceId).Groups[1].Value is { Length: 4 } v ? v.ToUpperInvariant() : null;
    public string? Pid => PidRegex().Match(HardwareId ?? InstanceId).Groups[1].Value is { Length: 4 } p ? p.ToUpperInvariant() : null;

    public string VidPid => Vid is not null && Pid is not null ? $"{Vid}:{Pid}" : "";

    /// <summary>
    /// The most specific name available. USB devices usually report their product string
    /// (e.g. "ArduPilot MAVLink", "CubeOrange", "CP2102N USB to UART Bridge Controller") through
    /// the bus; otherwise fall back to the driver's friendly name or device description.
    /// </summary>
    public string DisplayName =>
        BusReportedDescription
        ?? StripPortSuffix(FriendlyName)
        ?? DeviceDescription
        ?? "Unknown device";

    /// <summary>The driver-level description, e.g. "USB Serial Device" or "Silicon Labs CP210x USB to UART Bridge".</summary>
    public string DriverDescription =>
        StripPortSuffix(FriendlyName) ?? DeviceDescription ?? "";

    /// <summary>A unique key for change detection: the same port number can be reused by a different device.</summary>
    public string Key => $"{PortName}|{InstanceId}";

    public string OneLine
    {
        get
        {
            var s = $"{PortName} — {DisplayName}";
            if (DriverDescription.Length > 0 && !DriverDescription.Equals(DisplayName, StringComparison.OrdinalIgnoreCase))
                s += $" ({DriverDescription})";
            if (VidPid.Length > 0) s += $" [{VidPid}]";
            return s;
        }
    }

    private static string? StripPortSuffix(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var stripped = PortSuffixRegex().Replace(name, "").Trim();
        return stripped.Length > 0 ? stripped : null;
    }

    [GeneratedRegex(@"VID_([0-9A-Fa-f]{4})")]
    private static partial Regex VidRegex();

    [GeneratedRegex(@"PID_([0-9A-Fa-f]{4})")]
    private static partial Regex PidRegex();

    [GeneratedRegex(@"\s*\((COM\d+)\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex PortSuffixRegex();
}

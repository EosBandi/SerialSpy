using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace SerialSpy;

/// <summary>
/// Enumerates present COM ports through SetupAPI so that each port carries its driver friendly name,
/// the USB bus-reported product string, manufacturer, hardware IDs (VID/PID) and device instance ID.
/// </summary>
internal static class SerialPortEnumerator
{
    // Device setup class "Ports (COM & LPT)".
    private static readonly Guid PortsClassGuid = new("4D36E978-E325-11CE-BFC1-08002BE10318");

    // DEVPKEY_Device_BusReportedDeviceDesc: the product string the device itself reports (USB iProduct / interface string).
    private static readonly DEVPROPKEY BusReportedDeviceDesc = new()
    {
        fmtid = new Guid("540b947e-8b40-45bc-a8a2-6a0b894cbda2"),
        pid = 4,
    };

    public static List<SerialPortInfo> Enumerate()
    {
        var result = new List<SerialPortInfo>();
        var guid = PortsClassGuid;

        IntPtr set = SetupDiGetClassDevsW(ref guid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT);
        if (set == InvalidHandle)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "SetupDiGetClassDevs failed");

        try
        {
            var data = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
            for (uint index = 0; SetupDiEnumDeviceInfo(set, index, ref data); index++)
            {
                string? portName = ReadPortName(set, ref data);
                if (portName is null || !portName.StartsWith("COM", StringComparison.OrdinalIgnoreCase))
                    continue; // LPT ports and devices without a port name

                result.Add(new SerialPortInfo(
                    PortName: portName.ToUpperInvariant(),
                    FriendlyName: GetRegistryProperty(set, ref data, SPDRP_FRIENDLYNAME),
                    DeviceDescription: GetRegistryProperty(set, ref data, SPDRP_DEVICEDESC),
                    BusReportedDescription: GetDeviceProperty(set, ref data, BusReportedDeviceDesc),
                    Manufacturer: GetRegistryProperty(set, ref data, SPDRP_MFG),
                    HardwareId: GetRegistryProperty(set, ref data, SPDRP_HARDWAREID),
                    InstanceId: GetInstanceId(set, ref data),
                    LocationInfo: GetRegistryProperty(set, ref data, SPDRP_LOCATION_INFORMATION)));
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        // Safety net: anything in SERIALCOMM that SetupAPI did not surface (rare virtual ports) is added bare.
        foreach (var name in ReadSerialCommPorts())
        {
            if (!result.Any(p => p.PortName.Equals(name, StringComparison.OrdinalIgnoreCase)))
                result.Add(new SerialPortInfo(name.ToUpperInvariant(), null, null, null, null, null, "", null));
        }

        return result
            .OrderBy(p => p.PortNumber)
            .ThenBy(p => p.PortName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IEnumerable<string> ReadSerialCommPorts()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM");
            if (key is null) return Array.Empty<string>();
            return key.GetValueNames()
                .Select(n => key.GetValue(n) as string)
                .Where(v => v is not null && v.StartsWith("COM", StringComparison.OrdinalIgnoreCase))
                .Select(v => v!)
                .ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    private static string? ReadPortName(IntPtr set, ref SP_DEVINFO_DATA data)
    {
        IntPtr hKey = SetupDiOpenDevRegKey(set, ref data, DICS_FLAG_GLOBAL, 0, DIREG_DEV, KEY_READ);
        if (hKey == InvalidHandle || hKey == IntPtr.Zero) return null;

        using var key = RegistryKey.FromHandle(new SafeRegistryHandle(hKey, ownsHandle: true));
        return key.GetValue("PortName") as string;
    }

    private static string? GetRegistryProperty(IntPtr set, ref SP_DEVINFO_DATA data, uint property)
    {
        var buffer = new byte[4096];
        if (!SetupDiGetDeviceRegistryPropertyW(set, ref data, property, out uint regType, buffer, (uint)buffer.Length, out uint required))
            return null;

        int length = (int)Math.Min(required, (uint)buffer.Length);
        string text = Encoding.Unicode.GetString(buffer, 0, length);

        text = regType == REG_MULTI_SZ
            ? text.Split('\0', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? ""
            : text.TrimEnd('\0');

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static string? GetDeviceProperty(IntPtr set, ref SP_DEVINFO_DATA data, DEVPROPKEY key)
    {
        var buffer = new byte[4096];
        if (!SetupDiGetDevicePropertyW(set, ref data, ref key, out uint propType, buffer, (uint)buffer.Length, out uint required, 0))
            return null;
        if (propType != DEVPROP_TYPE_STRING) return null;

        int length = (int)Math.Min(required, (uint)buffer.Length);
        string text = Encoding.Unicode.GetString(buffer, 0, length).TrimEnd('\0').Trim();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private static string GetInstanceId(IntPtr set, ref SP_DEVINFO_DATA data)
    {
        var buffer = new char[1024];
        if (!SetupDiGetDeviceInstanceIdW(set, ref data, buffer, (uint)buffer.Length, out uint required) || required == 0)
            return "";
        return new string(buffer, 0, (int)required - 1);
    }

    // ---- SetupAPI interop -------------------------------------------------------------------

    private static readonly IntPtr InvalidHandle = new(-1);

    private const uint DIGCF_PRESENT = 0x00000002;
    private const uint SPDRP_DEVICEDESC = 0x00000000;
    private const uint SPDRP_HARDWAREID = 0x00000001;
    private const uint SPDRP_MFG = 0x0000000B;
    private const uint SPDRP_FRIENDLYNAME = 0x0000000C;
    private const uint SPDRP_LOCATION_INFORMATION = 0x0000000D;
    private const uint DICS_FLAG_GLOBAL = 0x00000001;
    private const uint DIREG_DEV = 0x00000001;
    private const uint KEY_READ = 0x00020019;
    private const uint REG_MULTI_SZ = 7;
    private const uint DEVPROP_TYPE_STRING = 0x00000012;

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVINFO_DATA
    {
        public uint cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DEVPROPKEY
    {
        public Guid fmtid;
        public uint pid;
    }

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr deviceInfoSet, uint memberIndex, ref SP_DEVINFO_DATA deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiGetDeviceRegistryPropertyW(
        IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData, uint property,
        out uint propertyRegDataType, byte[] propertyBuffer, uint propertyBufferSize, out uint requiredSize);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiGetDevicePropertyW(
        IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData, ref DEVPROPKEY propertyKey,
        out uint propertyType, byte[] propertyBuffer, uint propertyBufferSize, out uint requiredSize, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern IntPtr SetupDiOpenDevRegKey(
        IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData, uint scope, uint hwProfile, uint keyType, uint samDesired);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool SetupDiGetDeviceInstanceIdW(
        IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData, char[] deviceInstanceId, uint deviceInstanceIdSize, out uint requiredSize);
}

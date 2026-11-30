using System.Runtime.InteropServices;

namespace SerialSpy;

internal static class Program
{
    private const string MutexName = @"Local\SerialSpy.SingleInstance.3f1c7a2e";

    /// <summary>Registered window message used to ask a running instance to show its port list.</summary>
    public static readonly uint ShowPortsMessage = RegisterWindowMessageW("SerialSpy.ShowPorts.3f1c7a2e");

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Any(a => a.Equals("--list", StringComparison.OrdinalIgnoreCase) || a.Equals("-l", StringComparison.OrdinalIgnoreCase)))
        {
            ListPortsToConsole();
            return;
        }

        using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            // Another instance is running: ask it to pop up its port list and quit.
            PostMessageW(HWND_BROADCAST, ShowPortsMessage, IntPtr.Zero, IntPtr.Zero);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApplicationContext());
    }

    /// <summary>Diagnostic mode: print what the enumerator sees and which tools would be launched.</summary>
    private static void ListPortsToConsole()
    {
        AttachConsole(ATTACH_PARENT_PROCESS);
        Console.WriteLine();
        Console.WriteLine($"SimplySerial:     {TerminalLauncher.SimplySerialPath ?? "not found"}");
        Console.WriteLine($"Windows Terminal: {TerminalLauncher.WindowsTerminalPath ?? "not found"}");
        Console.WriteLine();
        try
        {
            var ports = SerialPortEnumerator.Enumerate();
            Console.WriteLine($"{ports.Count} serial port(s):");
            foreach (var p in ports)
            {
                Console.WriteLine($"  {p.OneLine}");
                Console.WriteLine($"      bus name: {p.BusReportedDescription ?? "-"}");
                Console.WriteLine($"      friendly: {p.FriendlyName ?? "-"}");
                Console.WriteLine($"      desc:     {p.DeviceDescription ?? "-"}");
                Console.WriteLine($"      mfg:      {p.Manufacturer ?? "-"}");
                Console.WriteLine($"      hwid:     {p.HardwareId ?? "-"}");
                Console.WriteLine($"      instance: {p.InstanceId}");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Enumeration failed: {ex}");
        }
    }

    private const uint ATTACH_PARENT_PROCESS = 0xFFFFFFFF;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(uint dwProcessId);

    private static readonly IntPtr HWND_BROADCAST = new(0xFFFF);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string lpString);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
}

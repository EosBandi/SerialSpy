using System.Diagnostics;

namespace SerialSpy;

/// <summary>Starts SimplySerial (ss.exe) on a port, inside a new Windows Terminal window when available.</summary>
internal static class TerminalLauncher
{
    public static string? SimplySerialPath => FindOnPath("ss.exe") ?? FirstExisting(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SimplySerial", "ss.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "SimplySerial", "ss.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SimplySerial", "ss.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "SimplySerial", "ss.exe"));

    public static string? WindowsTerminalPath => FindOnPath("wt.exe") ?? FirstExisting(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "wt.exe"));

    public static void Open(SerialPortInfo port, int baud)
    {
        string ss = SimplySerialPath ?? throw new FileNotFoundException(
            "SimplySerial (ss.exe) was not found on PATH or in its usual install folders.\n" +
            "Install it from https://github.com/fasteddy516/SimplySerial and try again.");

        string ssArgs = $"-com:{port.PortNumber} -baud:{baud}";
        string title = Sanitize($"{port.PortName} @ {baud} - {port.DisplayName}");

        string? wt = WindowsTerminalPath;
        ProcessStartInfo psi = wt is not null
            ? new ProcessStartInfo(wt)
            {
                // -w new: always a fresh window. --suppressApplicationTitle keeps our tab title.
                Arguments = $"-w new new-tab --title \"{title}\" --suppressApplicationTitle \"{ss}\" {ssArgs}",
                UseShellExecute = true,
            }
            : new ProcessStartInfo(ss)
            {
                Arguments = ssArgs,
                UseShellExecute = true,
            };

        Process.Start(psi);
    }

    private static string Sanitize(string s) => s.Replace('"', '\'').Replace('\r', ' ').Replace('\n', ' ');

    private static string? FirstExisting(params string[] candidates) => candidates.FirstOrDefault(File.Exists);

    private static string? FindOnPath(string exe)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var candidate = Path.Combine(dir, exe);
                if (File.Exists(candidate)) return candidate;
            }
            catch
            {
                // malformed PATH entry; ignore
            }
        }
        return null;
    }
}

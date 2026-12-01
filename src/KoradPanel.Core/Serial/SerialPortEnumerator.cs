using System.IO.Ports;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace KoradPanel.Core.Serial;

/// <summary>Lists serial ports with as much descriptive information as the platform provides.</summary>
public static class SerialPortEnumerator
{
    public static IReadOnlyList<SerialPortInfo> GetPorts()
    {
        try
        {
            IEnumerable<SerialPortInfo> ports;
            if (OperatingSystem.IsLinux())
                ports = GetLinuxPorts();
            else if (OperatingSystem.IsWindows())
                ports = GetWindowsPorts();
            else if (OperatingSystem.IsMacOS())
                ports = GetMacPorts();
            else
                ports = SerialPort.GetPortNames().Select(p => new SerialPortInfo(p));

            return ports
                .DistinctBy(p => p.PortName)
                .OrderByDescending(p => p.IsUsb)
                .ThenBy(p => p.PortName, NaturalStringComparer.Instance)
                .ToList();
        }
        catch
        {
            return SerialPort.GetPortNames().Select(p => new SerialPortInfo(p)).ToList();
        }
    }

    // ---------------- Linux ----------------
    // Uses sysfs like pyserial: /sys/class/tty/<name>/device must exist and
    // legacy 8250 "platform" ports without real hardware are skipped.
    [SupportedOSPlatform("linux")]
    private static IEnumerable<SerialPortInfo> GetLinuxPorts()
    {
        const string sysTty = "/sys/class/tty";
        if (!Directory.Exists(sysTty))
        {
            foreach (var p in SerialPort.GetPortNames()) yield return new SerialPortInfo(p);
            yield break;
        }

        foreach (var entry in Directory.EnumerateFileSystemEntries(sysTty))
        {
            var name = Path.GetFileName(entry);
            var deviceLink = Path.Combine(entry, "device");
            if (!Directory.Exists(deviceLink)) continue;

            var devPath = "/dev/" + name;
            if (!File.Exists(devPath)) continue;

            // Legacy 8250 UARTs are always registered (ttyS0..31); type 0 = PORT_UNKNOWN = no hardware.
            if (name.StartsWith("ttyS", StringComparison.Ordinal) && ReadText(Path.Combine(entry, "type")) == "0")
                continue;

            var realDevice = RealPath(deviceLink);
            var subsystem = realDevice is null ? null : Path.GetFileName(RealPath(Path.Combine(realDevice, "subsystem")));

            string? desc = null, vid = null, pid = null;
            var usbDir = FindUpwards(realDevice, "idVendor");
            if (usbDir is not null)
            {
                vid = ReadText(Path.Combine(usbDir, "idVendor"));
                pid = ReadText(Path.Combine(usbDir, "idProduct"));
                var manufacturer = ReadText(Path.Combine(usbDir, "manufacturer"));
                var product = ReadText(Path.Combine(usbDir, "product"));
                desc = string.Join(" ", new[] { manufacturer, product }.Where(s => !string.IsNullOrWhiteSpace(s)));
                if (desc.Length == 0) desc = null;
            }
            else if (subsystem is not null)
            {
                desc = "UART";
            }

            yield return new SerialPortInfo(devPath, desc, vid?.ToUpperInvariant(), pid?.ToUpperInvariant());
        }
    }

    private static string? FindUpwards(string? dir, string fileName)
    {
        for (var d = dir; !string.IsNullOrEmpty(d) && d != "/"; d = Path.GetDirectoryName(d))
        {
            if (File.Exists(Path.Combine(d, fileName))) return d;
        }
        return null;
    }

    [DllImport("libc", EntryPoint = "realpath", SetLastError = true)]
    private static extern IntPtr realpath_native(string path, IntPtr resolved);

    [DllImport("libc", EntryPoint = "free")]
    private static extern void free_native(IntPtr ptr);

    /// <summary>Canonical path with all symlinks resolved (sysfs is a maze of relative links).</summary>
    private static string? RealPath(string path)
    {
        try
        {
            var ptr = realpath_native(path, IntPtr.Zero);
            if (ptr == IntPtr.Zero) return null;
            try { return Marshal.PtrToStringUTF8(ptr); }
            finally { free_native(ptr); }
        }
        catch { return null; }
    }

    private static string? ReadText(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path).Trim() : null; }
        catch { return null; }
    }

    // ---------------- Windows ----------------
    [SupportedOSPlatform("windows")]
    private static IEnumerable<SerialPortInfo> GetWindowsPorts()
    {
        // HKLM\HARDWARE\DEVICEMAP\SERIALCOMM maps kernel device names (e.g. \Device\USBSER000) to COMx.
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM");
            if (key is not null)
            {
                foreach (var valueName in key.GetValueNames())
                {
                    if (key.GetValue(valueName) is string com)
                        map[com] = valueName.Replace(@"\Device\", "", StringComparison.OrdinalIgnoreCase);
                }
            }
        }
        catch { /* ignore */ }

        foreach (var p in SerialPort.GetPortNames())
            yield return new SerialPortInfo(p, map.TryGetValue(p, out var d) ? d : null);
    }

    // ---------------- macOS ----------------
    private static IEnumerable<SerialPortInfo> GetMacPorts()
    {
        // Prefer call-out devices (/dev/cu.*) – opening /dev/tty.* blocks waiting for DCD.
        IEnumerable<string> names;
        try
        {
            names = Directory.EnumerateFiles("/dev", "cu.*");
        }
        catch
        {
            names = SerialPort.GetPortNames();
        }

        foreach (var n in names)
        {
            var desc = n.Contains("usbmodem", StringComparison.OrdinalIgnoreCase) ? "USB modem (CDC)"
                     : n.Contains("usbserial", StringComparison.OrdinalIgnoreCase) ? "USB serial"
                     : null;
            yield return new SerialPortInfo(n, desc);
        }
    }

    private sealed class NaturalStringComparer : IComparer<string>
    {
        public static readonly NaturalStringComparer Instance = new();

        public int Compare(string? x, string? y)
        {
            if (x is null || y is null) return string.Compare(x, y, StringComparison.Ordinal);
            int i = 0, j = 0;
            while (i < x.Length && j < y.Length)
            {
                if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
                {
                    int si = i, sj = j;
                    while (i < x.Length && char.IsDigit(x[i])) i++;
                    while (j < y.Length && char.IsDigit(y[j])) j++;
                    var a = long.Parse(x.AsSpan(si, Math.Min(i - si, 18)));
                    var b = long.Parse(y.AsSpan(sj, Math.Min(j - sj, 18)));
                    if (a != b) return a.CompareTo(b);
                }
                else
                {
                    var c = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
                    if (c != 0) return c;
                    i++; j++;
                }
            }
            return (x.Length - i).CompareTo(y.Length - j);
        }
    }
}

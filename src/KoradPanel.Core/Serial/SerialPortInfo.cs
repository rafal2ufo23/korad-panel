namespace KoradPanel.Core.Serial;

/// <summary>Serial port found in the system.</summary>
/// <param name="PortName">Name passed to <see cref="System.IO.Ports.SerialPort"/> (e.g. COM3, /dev/ttyACM0).</param>
/// <param name="Description">Human readable description (USB product, manufacturer) if available.</param>
/// <param name="UsbVendorId">USB VID (hex) if the port is a USB device.</param>
/// <param name="UsbProductId">USB PID (hex) if the port is a USB device.</param>
public sealed record SerialPortInfo(
    string PortName,
    string? Description = null,
    string? UsbVendorId = null,
    string? UsbProductId = null)
{
    public bool IsUsb => UsbVendorId is not null;

    public string DisplayName
    {
        get
        {
            var extra = new List<string>();
            if (!string.IsNullOrWhiteSpace(Description)) extra.Add(Description!);
            if (IsUsb) extra.Add($"{UsbVendorId}:{UsbProductId}");
            return extra.Count == 0 ? PortName : $"{PortName}  —  {string.Join(", ", extra)}";
        }
    }

    public override string ToString() => DisplayName;
}

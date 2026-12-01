using KoradPanel.Core.Serial;

namespace KoradPanel.Core.Protocol;

public sealed record DetectedDevice(SerialPortInfo Port, int BaudRate, string Identity);

/// <summary>Probes serial ports with <c>*IDN?</c> to find a KORAD (or compatible) power supply.</summary>
public static class KoradDetector
{
    public static async Task<string?> ProbeAsync(SerialConnectionSettings settings, CancellationToken ct = default)
    {
        using var transport = new KoradSerialTransport();
        try
        {
            transport.Open(settings);
            var idn = await transport.QueryAsync(KoradCommands.Identify, ct).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(idn) ? null : idn;
        }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
    }

    public static async Task<IReadOnlyList<DetectedDevice>> ScanAsync(
        IEnumerable<SerialPortInfo> ports,
        SerialConnectionSettings template,
        IEnumerable<int>? baudRates = null,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        var found = new List<DetectedDevice>();
        var rates = (baudRates ?? [template.BaudRate]).ToList();
        foreach (var port in ports)
        {
            foreach (var baud in rates)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report($"{port.PortName} @ {baud}…");
                var s = template.Clone();
                s.PortName = port.PortName;
                s.BaudRate = baud;
                var idn = await ProbeAsync(s, ct).ConfigureAwait(false);
                if (idn is not null && LooksLikeKorad(idn))
                {
                    found.Add(new DetectedDevice(port, baud, idn));
                    break;
                }
            }
        }
        return found;
    }

    /// <summary>KORAD and rebranded units (Velleman, Tenma, RND, Stamos…) answer with a model code like KA3005P / KD3005P.</summary>
    public static bool LooksLikeKorad(string idn) =>
        idn.Contains("KORAD", StringComparison.OrdinalIgnoreCase) ||
        idn.Contains("KA", StringComparison.Ordinal) ||
        idn.Contains("KD", StringComparison.Ordinal) ||
        idn.Contains("TENMA", StringComparison.OrdinalIgnoreCase) ||
        idn.Contains("VELLEMAN", StringComparison.OrdinalIgnoreCase) ||
        idn.Contains("RND", StringComparison.OrdinalIgnoreCase);
}

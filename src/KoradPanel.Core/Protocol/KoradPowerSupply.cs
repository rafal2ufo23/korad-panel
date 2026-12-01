using System.Globalization;
using KoradPanel.Core.Serial;

namespace KoradPanel.Core.Protocol;

/// <summary>High level API of a single channel KORAD KA/KD power supply.</summary>
public sealed class KoradPowerSupply(KoradSerialTransport transport, int channel = 1)
{
    public KoradSerialTransport Transport { get; } = transport;
    public int Channel { get; } = channel;

    public Task<string> GetIdentityAsync(CancellationToken ct = default) =>
        Transport.QueryAsync(KoradCommands.Identify, ct);

    public async Task<KoradStatus> GetStatusAsync(CancellationToken ct = default)
    {
        var bytes = await Transport.QueryBytesAsync(KoradCommands.Status, ct).ConfigureAwait(false);
        if (bytes.Length == 0) throw new InvalidDataException("Pusta odpowiedź na STATUS?.");
        return new KoradStatus(bytes[0]);
    }

    public Task SetVoltageAsync(double v, CancellationToken ct = default) => Transport.SendAsync(KoradCommands.SetVoltage(Channel, v), ct);
    public Task SetCurrentAsync(double a, CancellationToken ct = default) => Transport.SendAsync(KoradCommands.SetCurrent(Channel, a), ct);
    public Task<double> GetVoltageSetpointAsync(CancellationToken ct = default) => QueryNumberAsync(KoradCommands.GetVoltageSetpoint(Channel), ct);
    public Task<double> GetCurrentSetpointAsync(CancellationToken ct = default) => QueryNumberAsync(KoradCommands.GetCurrentSetpoint(Channel), ct);
    public Task<double> GetOutputVoltageAsync(CancellationToken ct = default) => QueryNumberAsync(KoradCommands.GetOutputVoltage(Channel), ct);
    public Task<double> GetOutputCurrentAsync(CancellationToken ct = default) => QueryNumberAsync(KoradCommands.GetOutputCurrent(Channel), ct);
    public Task SetOutputAsync(bool on, CancellationToken ct = default) => Transport.SendAsync(KoradCommands.Output(on), ct);
    public Task SetBeepAsync(bool on, CancellationToken ct = default) => Transport.SendAsync(KoradCommands.Beep(on), ct);
    public Task SetOcpAsync(bool on, CancellationToken ct = default) => Transport.SendAsync(KoradCommands.Ocp(on), ct);
    public Task SetOvpAsync(bool on, CancellationToken ct = default) => Transport.SendAsync(KoradCommands.Ovp(on), ct);
    public Task RecallAsync(int memory, CancellationToken ct = default) => Transport.SendAsync(KoradCommands.Recall(memory), ct);
    public Task SaveAsync(int memory, CancellationToken ct = default) => Transport.SendAsync(KoradCommands.Save(memory), ct);

    private async Task<double> QueryNumberAsync(string cmd, CancellationToken ct)
    {
        var reply = await Transport.QueryAsync(cmd, ct).ConfigureAwait(false);
        return ParseNumber(reply);
    }

    /// <summary>
    /// Parses numeric replies. Some firmware versions append garbage characters
    /// (e.g. "2.225K"), so only the leading numeric part is used.
    /// </summary>
    public static double ParseNumber(string reply)
    {
        var s = reply.Trim();
        var end = 0;
        while (end < s.Length && (char.IsDigit(s[end]) || s[end] is '.' or '-' or '+')) end++;
        if (end == 0 || !double.TryParse(s.AsSpan(0, end), NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
            throw new FormatException($"Nieprawidłowa odpowiedź liczbowa: \"{reply}\".");
        return v;
    }
}

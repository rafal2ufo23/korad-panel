using System.Diagnostics;
using System.IO.Ports;
using System.Text;

namespace KoradPanel.Core.Serial;

public enum TrafficDirection { Tx, Rx }

public sealed record TrafficEvent(DateTime Timestamp, TrafficDirection Direction, byte[] Data)
{
    public string Text => Encoding.ASCII.GetString(Data).Replace("\0", "\\0");
}

/// <summary>
/// Low level transport for the KORAD protocol. The protocol has no line terminator: a command is
/// sent as plain ASCII and the end of a reply is detected by line silence.
/// All operations are serialized – only one command is on the wire at a time.
/// </summary>
public sealed class KoradSerialTransport : IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Stopwatch _sinceLastCommand = Stopwatch.StartNew();
    private SerialPort? _port;

    public SerialConnectionSettings Settings { get; private set; } = new();
    public bool IsOpen => _port?.IsOpen == true;

    /// <summary>Raised for every frame sent/received (for the communication log). Raised on a worker thread.</summary>
    public event EventHandler<TrafficEvent>? Traffic;

    public void Open(SerialConnectionSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrWhiteSpace(settings.PortName))
            throw new ArgumentException("Nie wybrano portu szeregowego.", nameof(settings));

        Close();
        Settings = settings.Clone();
        var port = new SerialPort(settings.PortName, settings.BaudRate, settings.Parity, settings.DataBits, settings.StopBits)
        {
            Handshake = settings.Handshake,
            DtrEnable = settings.DtrEnable,
            RtsEnable = settings.RtsEnable,
            ReadTimeout = settings.ReadTimeoutMs,
            WriteTimeout = Math.Max(settings.ReadTimeoutMs, 500),
            Encoding = Encoding.ASCII,
        };
        port.Open();
        port.DiscardInBuffer();
        port.DiscardOutBuffer();
        _port = port;
    }

    public void Close()
    {
        var p = _port;
        _port = null;
        if (p is null) return;
        try { if (p.IsOpen) p.Close(); } catch { /* ignore */ }
        p.Dispose();
    }

    public Task SendAsync(string command, CancellationToken ct = default) =>
        RunLockedAsync(() => { WriteCore(command); return true; }, ct);

    public Task<byte[]> QueryBytesAsync(string command, CancellationToken ct = default) =>
        RunLockedAsync(() => { WriteCore(command); return ReadReplyCore(ct); }, ct);

    public async Task<string> QueryAsync(string command, CancellationToken ct = default)
    {
        var bytes = await QueryBytesAsync(command, ct).ConfigureAwait(false);
        return Encoding.ASCII.GetString(bytes).TrimEnd('\0', '\r', '\n', ' ');
    }

    private async Task<T> RunLockedAsync<T>(Func<T> action, CancellationToken ct)
    {
        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var wait = Settings.CommandDelayMs - (int)_sinceLastCommand.ElapsedMilliseconds;
            if (wait > 0) await Task.Delay(wait, ct).ConfigureAwait(false);
            return await Task.Run(action, ct).ConfigureAwait(false);
        }
        finally
        {
            _sinceLastCommand.Restart();
            _lock.Release();
        }
    }

    private SerialPort RequirePort() =>
        _port is { IsOpen: true } p ? p : throw new InvalidOperationException("Port szeregowy nie jest otwarty.");

    private void WriteCore(string command)
    {
        var port = RequirePort();
        var bytes = Encoding.ASCII.GetBytes(command);
        port.DiscardInBuffer();
        port.Write(bytes, 0, bytes.Length);
        Traffic?.Invoke(this, new TrafficEvent(DateTime.Now, TrafficDirection.Tx, bytes));
    }

    private byte[] ReadReplyCore(CancellationToken ct)
    {
        var port = RequirePort();
        var result = new List<byte>(32);
        var buf = new byte[256];
        var total = Stopwatch.StartNew();
        var idle = new Stopwatch();

        // Inter-character gap: ~ 3 characters at the configured baud rate, but no less than 20 ms
        // (USB CDC adapters deliver data in packets).
        var bitsPerChar = 1 + Settings.DataBits + (Settings.Parity == Parity.None ? 0 : 1) + 2;
        var gapMs = Math.Max(20, (int)Math.Ceiling(3000.0 * bitsPerChar / Settings.BaudRate));

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var available = port.BytesToRead;
            if (available > 0)
            {
                var n = port.Read(buf, 0, Math.Min(buf.Length, available));
                for (var i = 0; i < n; i++) result.Add(buf[i]);
                idle.Restart();
                continue;
            }

            if (result.Count > 0)
            {
                if (idle.ElapsedMilliseconds >= gapMs) break;
            }
            else if (total.ElapsedMilliseconds >= Settings.ReadTimeoutMs)
            {
                throw new TimeoutException($"Brak odpowiedzi urządzenia w ciągu {Settings.ReadTimeoutMs} ms.");
            }

            Thread.Sleep(2);
        }

        var data = result.ToArray();
        Traffic?.Invoke(this, new TrafficEvent(DateTime.Now, TrafficDirection.Rx, data));
        return data;
    }

    public void Dispose()
    {
        Close();
        _lock.Dispose();
    }
}

using System.Diagnostics;
using System.IO.Ports;
using System.Text;

namespace KoradPanel.Core.Serial;

public enum TrafficDirection { Tx, Rx }

/// <param name="IsBackground">True for frames sent inside <see cref="KoradSerialTransport.BeginBackground"/> (cyclic polling).</param>
public sealed record TrafficEvent(DateTime Timestamp, TrafficDirection Direction, byte[] Data, bool IsBackground = false)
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
    // True when the previous command got no reply (VSET1:…, OUT1…): the device recognises the end of
    // such a command only by silence, so the next command must wait CommandDelayMs. After a query the
    // received reply already marks the end of the command and no extra pause is needed.
    private bool _lastWasWriteOnly;
    private readonly AsyncLocal<bool> _background = new();
    private SerialPort? _port;

    /// <summary>
    /// Marks commands issued in the current async flow as background (polling) traffic,
    /// so the UI can hide them in the communication log. Dispose to end the scope.
    /// </summary>
    public IDisposable BeginBackground()
    {
        var previous = _background.Value;
        _background.Value = true;
        return new Scope(() => _background.Value = previous);
    }

    private sealed class Scope(Action onDispose) : IDisposable
    {
        private Action? _onDispose = onDispose;
        public void Dispose() => Interlocked.Exchange(ref _onDispose, null)?.Invoke();
    }

    public SerialConnectionSettings Settings { get; private set; } = new();
    public bool IsOpen => _port?.IsOpen == true;

    /// <summary>Raised for every frame sent/received (for the communication log). Raised on a worker thread.</summary>
    public event EventHandler<TrafficEvent>? Traffic;

    public void Open(SerialConnectionSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrWhiteSpace(settings.PortName))
            throw new ArgumentException("No serial port selected.", nameof(settings));

        Close();
        // Reopening right after closing: give the previous handle a moment to be released
        // (it may never finish when the old device vanished – then the new open simply proceeds).
        _closing?.Wait(TimeSpan.FromSeconds(1));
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

    /// <summary>
    /// Closes the port without blocking the caller. On Linux, SerialPort.Close/Dispose can hang forever
    /// (or throw) when the device has disappeared (USB power supply switched off), so the handle is
    /// released on a worker thread and any error is ignored.
    /// </summary>
    public void Close()
    {
        var p = _port;
        _port = null;
        _lostRaised = false;
        if (p is null) return;
        _closing = Task.Run(() =>
        {
            try { if (p.IsOpen) p.Close(); } catch { /* device gone */ }
            try { p.Dispose(); } catch { /* device gone */ }
        });
    }

    /// <summary>
    /// Raised once (on a worker thread) when the connection is lost: I/O errors, the port closed by
    /// the system, or the device file disappeared (USB device switched off / unplugged).
    /// Not raised for <see cref="Close"/> called by the application.
    /// </summary>
    public event EventHandler<Exception>? ConnectionLost;

    private volatile bool _lostRaised;
    private Task? _closing;

    private bool IsConnectionError(Exception ex) => ex switch
    {
        IOException or UnauthorizedAccessException or InvalidOperationException => true,   // incl. ObjectDisposedException
        TimeoutException => !PortExists(),   // silence only means "lost" when the device is gone
        _ => false,
    };

    /// <summary>True while the port's device still exists in the system.</summary>
    private bool PortExists()
    {
        var name = Settings.PortName;
        if (string.IsNullOrEmpty(name)) return false;
        try
        {
            return OperatingSystem.IsWindows()
                ? SerialPort.GetPortNames().Contains(name, StringComparer.OrdinalIgnoreCase)
                : File.Exists(name);
        }
        catch { return true; }
    }

    private void ReportLost(Exception ex)
    {
        if (_port is null || _lostRaised) return;   // closed by the application / already reported
        _lostRaised = true;
        var handler = ConnectionLost;
        if (handler is not null) _ = Task.Run(() => handler(this, ex));
    }

    public Task SendAsync(string command, CancellationToken ct = default) =>
        RunLockedAsync(bg => { WriteCore(command, bg); _lastWasWriteOnly = true; return true; }, ct);

    /// <param name="expectedLength">
    /// Known reply length in bytes (e.g. 5 for "12.34", 1 for STATUS?). The reply is complete as soon
    /// as that many bytes arrived, which saves the end-of-reply silence detection. Null = unknown
    /// length (e.g. *IDN?): the reply ends after a short silence on the line.
    /// </param>
    public Task<byte[]> QueryBytesAsync(string command, CancellationToken ct = default, int? expectedLength = null) =>
        RunLockedAsync(bg =>
        {
            WriteCore(command, bg);
            _lastWasWriteOnly = true;   // until a reply has actually been received
            var reply = ReadReplyCore(bg, expectedLength, ct);
            _lastWasWriteOnly = false;
            return reply;
        }, ct);

    public async Task<string> QueryAsync(string command, CancellationToken ct = default, int? expectedLength = null)
    {
        var bytes = await QueryBytesAsync(command, ct, expectedLength).ConfigureAwait(false);
        return Encoding.ASCII.GetString(bytes).TrimEnd('\0', '\r', '\n', ' ');
    }

    private async Task<T> RunLockedAsync<T>(Func<bool, T> action, CancellationToken ct)
    {
        var background = _background.Value;
        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var wait = _lastWasWriteOnly ? Settings.CommandDelayMs - (int)_sinceLastCommand.ElapsedMilliseconds : 0;
            if (wait > 0) await Task.Delay(wait, ct).ConfigureAwait(false);
            return await Task.Run(() => action(background), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && IsConnectionError(ex))
        {
            ReportLost(ex);
            throw;
        }
        finally
        {
            _sinceLastCommand.Restart();
            _lock.Release();
        }
    }

    private SerialPort RequirePort() =>
        _port is { IsOpen: true } p ? p : throw new InvalidOperationException("Serial port is not open.");

    private void WriteCore(string command, bool background)
    {
        var port = RequirePort();
        var bytes = Encoding.ASCII.GetBytes(command);
        port.DiscardInBuffer();
        port.Write(bytes, 0, bytes.Length);
        Traffic?.Invoke(this, new TrafficEvent(DateTime.Now, TrafficDirection.Tx, bytes, background));
    }

    private byte[] ReadReplyCore(bool background, int? expectedLength, CancellationToken ct)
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
                if (expectedLength is { } len && result.Count >= len) break;   // complete reply
                continue;
            }

            if (result.Count > 0)
            {
                if (idle.ElapsedMilliseconds >= gapMs) break;
            }
            else if (total.ElapsedMilliseconds >= Settings.ReadTimeoutMs)
            {
                throw new TimeoutException($"No response from the device within {Settings.ReadTimeoutMs} ms.");
            }

            Thread.Sleep(2);
        }

        var data = result.ToArray();
        Traffic?.Invoke(this, new TrafficEvent(DateTime.Now, TrafficDirection.Rx, data, background));
        return data;
    }

    public void Dispose()
    {
        Close();
        _lock.Dispose();
    }
}

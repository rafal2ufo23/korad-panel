using System.IO.Ports;

namespace KoradPanel.Core.Serial;

/// <summary>Serial link parameters. Defaults match KORAD KA/KD series (9600 8N1, no flow control).</summary>
public sealed class SerialConnectionSettings
{
    public static readonly int[] StandardBaudRates = [1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200];

    public string? PortName { get; set; }
    public int BaudRate { get; set; } = 9600;
    public int DataBits { get; set; } = 8;
    public Parity Parity { get; set; } = Parity.None;
    public StopBits StopBits { get; set; } = StopBits.One;
    public Handshake Handshake { get; set; } = Handshake.None;
    public bool DtrEnable { get; set; }
    public bool RtsEnable { get; set; }

    /// <summary>Maximum time waiting for the first byte of an answer.</summary>
    public int ReadTimeoutMs { get; set; } = 500;

    /// <summary>
    /// Minimum pause between consecutive commands. KORAD firmware has no command terminator –
    /// commands are separated by silence on the line. Applies after commands without a reply
    /// (VSET1:…, OUT1…); after a query the reply itself marks the end of the command, so queries
    /// follow each other without a pause (measured on a KA3005P: reply ~15 ms after the query).
    /// </summary>
    public int CommandDelayMs { get; set; } = 50;

    public SerialConnectionSettings Clone() => (SerialConnectionSettings)MemberwiseClone();

    public override string ToString()
    {
        var parity = Parity switch
        {
            Parity.None => 'N', Parity.Odd => 'O', Parity.Even => 'E', Parity.Mark => 'M', Parity.Space => 'S', _ => '?'
        };
        var stop = StopBits switch { StopBits.One => "1", StopBits.OnePointFive => "1.5", StopBits.Two => "2", _ => "0" };
        return $"{PortName ?? "?"} {BaudRate} {DataBits}{parity}{stop}";
    }
}

namespace KoradPanel.Core.Protocol;

public enum RegulationMode { ConstantCurrent, ConstantVoltage }

public enum TrackingMode { Independent, Series, Parallel, Unknown }

/// <summary>Decoded reply of the <c>STATUS?</c> command (single byte, see protocol doc §9).</summary>
public readonly record struct KoradStatus(byte Raw)
{
    public RegulationMode Channel1Mode => (Raw & 0x01) != 0 ? RegulationMode.ConstantVoltage : RegulationMode.ConstantCurrent;
    public RegulationMode Channel2Mode => (Raw & 0x02) != 0 ? RegulationMode.ConstantVoltage : RegulationMode.ConstantCurrent;

    public TrackingMode Tracking => ((Raw >> 2) & 0x03) switch
    {
        0b00 => TrackingMode.Independent,
        0b01 => TrackingMode.Series,
        0b11 => TrackingMode.Parallel,
        _ => TrackingMode.Unknown,
    };

    public bool BeepEnabled => (Raw & 0x10) != 0;

    /// <summary>Per documentation: bit5 0 = locked, 1 = unlocked.</summary>
    public bool Locked => (Raw & 0x20) == 0;

    public bool OutputEnabled => (Raw & 0x40) != 0;

    public override string ToString() =>
        $"0x{Raw:X2} CH1={(Channel1Mode == RegulationMode.ConstantVoltage ? "CV" : "CC")} " +
        $"OUT={(OutputEnabled ? "ON" : "OFF")} BEEP={(BeepEnabled ? "ON" : "OFF")} LOCK={(Locked ? "ON" : "OFF")}";
}

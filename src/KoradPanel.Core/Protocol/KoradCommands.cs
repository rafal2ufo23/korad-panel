using System.Globalization;

namespace KoradPanel.Core.Protocol;

/// <summary>Command strings of the KA series remote control syntax V2.0.</summary>
public static class KoradCommands
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public const string Identify = "*IDN?";
    public const string Status = "STATUS?";

    public static string SetVoltage(int ch, double volts) => $"VSET{ch}:{volts.ToString("0.00", Inv)}";
    public static string GetVoltageSetpoint(int ch) => $"VSET{ch}?";
    public static string SetCurrent(int ch, double amps) => $"ISET{ch}:{amps.ToString("0.000", Inv)}";
    public static string GetCurrentSetpoint(int ch) => $"ISET{ch}?";
    public static string GetOutputVoltage(int ch) => $"VOUT{ch}?";
    public static string GetOutputCurrent(int ch) => $"IOUT{ch}?";
    public static string Output(bool on) => on ? "OUT1" : "OUT0";
    public static string Beep(bool on) => on ? "BEEP1" : "BEEP0";
    public static string Ocp(bool on) => on ? "OCP1" : "OCP0";
    public static string Ovp(bool on) => on ? "OVP1" : "OVP0";
    public static string Recall(int memory) => $"RCL{ValidateMemory(memory)}";
    public static string Save(int memory) => $"SAV{ValidateMemory(memory)}";

    private static int ValidateMemory(int m) =>
        m is >= 1 and <= 5 ? m : throw new ArgumentOutOfRangeException(nameof(m), "Memory number must be in the range 1–5.");
}

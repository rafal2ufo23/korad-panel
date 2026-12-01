using System.Text.RegularExpressions;

namespace KoradPanel.Core.Protocol;

/// <summary>Output limits derived from the model name returned by <c>*IDN?</c>.</summary>
public sealed partial record KoradModel(string Name, double RatedVoltage, double RatedCurrent)
{
    /// <summary>Default when the model cannot be recognised (KA3005P).</summary>
    public static readonly KoradModel Default = new("KA3005P", 30, 5);

    /// <summary>KORAD units accept setpoints slightly above the rating (e.g. 31 V / 5.1 A for KA3005P).</summary>
    public double MaxVoltage => RatedVoltage + 1;
    public double MaxCurrent => RatedCurrent + RatedCurrent * 0.02;

    /// <summary>Parses e.g. "KORAD KA3005P V5.8 SN:…" → 30 V / 5 A, "KA6003P" → 60 V / 3 A, "KD3010P" → 30 V / 10 A.</summary>
    public static KoradModel FromIdentity(string? idn)
    {
        if (string.IsNullOrWhiteSpace(idn)) return Default;
        var m = ModelRegex().Match(idn);
        if (!m.Success) return Default;
        var v = int.Parse(m.Groups["v"].Value);
        var a = int.Parse(m.Groups["a"].Value);
        if (v == 0 || a == 0) return Default;
        return new KoradModel(m.Value, v, a);
    }

    [GeneratedRegex(@"K[AD](?<v>\d{2})(?<a>\d{2})[A-Z]*")]
    private static partial Regex ModelRegex();
}

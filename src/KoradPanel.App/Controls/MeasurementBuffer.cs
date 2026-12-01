using KoradPanel.Core.Protocol;

namespace KoradPanel.App.Controls;

public sealed record MeasurementSample(DateTime Time, double Voltage, double Current, RegulationMode Mode, bool OutputOn)
{
    /// <summary>Output is on and the supply limits current (constant current mode).</summary>
    public bool IsCc => OutputOn && Mode == RegulationMode.ConstantCurrent;
}

/// <summary>Time ordered measurement history shared by the view model (CSV export) and <see cref="TrendChart"/>.</summary>
public sealed class MeasurementBuffer(int capacity = 200_000)
{
    private readonly List<MeasurementSample> _items = new(1024);

    public int Capacity { get; } = capacity;
    public int Count => _items.Count;
    public IReadOnlyList<MeasurementSample> Items => _items;

    /// <summary>Raised (on the UI thread) when samples were added or cleared.</summary>
    public event EventHandler? Changed;

    public void Add(MeasurementSample sample)
    {
        _items.Add(sample);
        if (_items.Count > Capacity) _items.RemoveRange(0, _items.Count - Capacity);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        _items.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Index of the first sample with Time &gt;= t (binary search).</summary>
    public int LowerBound(DateTime t)
    {
        int lo = 0, hi = _items.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (_items[mid].Time < t) lo = mid + 1; else hi = mid;
        }
        return lo;
    }
}

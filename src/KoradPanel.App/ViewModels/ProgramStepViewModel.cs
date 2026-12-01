using CommunityToolkit.Mvvm.ComponentModel;
using KoradPanel.App.Services;

namespace KoradPanel.App.ViewModels;

/// <summary>One row of the programmed test table (order = position in the table).</summary>
public sealed partial class ProgramStepViewModel : ViewModelBase
{
    // Values are nullable because the input fields may be temporarily empty while typing.
    [ObservableProperty] private bool _enabled = true;
    [ObservableProperty] private decimal? _voltage;
    [ObservableProperty] private decimal? _current;
    [ObservableProperty] private decimal? _seconds = 1;

    /// <summary>True while the test executes this step (row highlighted green).</summary>
    [ObservableProperty] private bool _isActive;

    public bool IsValid => Voltage is not null && Current is not null && Seconds is > 0;

    public ProgramStepData ToData() => new()
    {
        Enabled = Enabled,
        Voltage = (double)(Voltage ?? 0),
        Current = (double)(Current ?? 0),
        Seconds = (double)(Seconds ?? 1),
    };

    public static ProgramStepViewModel FromData(ProgramStepData d) => new()
    {
        Enabled = d.Enabled,
        Voltage = (decimal)d.Voltage,
        Current = (decimal)d.Current,
        Seconds = (decimal)d.Seconds,
    };
}

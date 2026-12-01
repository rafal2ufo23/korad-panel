using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KoradPanel.App.Controls;
using KoradPanel.Core.Protocol;

namespace KoradPanel.App.ViewModels;

/// <summary>Front panel: live readings, setpoints, output/OVP/OCP/beep, memories M1–M5 and charts.</summary>
public sealed partial class ControlPanelViewModel : ViewModelBase, IDisposable
{
    private const int SetpointRefreshEvery = 5;   // re-read VSET?/ISET? every N polling cycles
    private const int FailuresBeforeWarning = 3;

    private readonly ConnectionViewModel _connection;
    private readonly LogSink _log;
    private CancellationTokenSource? _pollCts;
    private bool _suppressCommands;
    private bool _voltageEditDirty, _currentEditDirty;

    public ControlPanelViewModel(ConnectionViewModel connection, LogSink log, int pollIntervalMs, int chartWindowSeconds)
    {
        _connection = connection;
        _log = log;
        _pollIntervalMs = Math.Clamp(pollIntervalMs, 100, 5000);
        _selectedChartWindow = ChartWindows.FirstOrDefault(o => o.Value == chartWindowSeconds) ?? ChartWindows[1];
        _connection.ConnectionChanged += OnConnectionChanged;
    }

    private KoradPowerSupply Psu => _connection.PowerSupply;

    // ---------- state ----------
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private bool _commOk = true;
    [ObservableProperty] private string _modelName = KoradModel.Default.Name;
    [ObservableProperty] private double _maxVoltage = KoradModel.Default.MaxVoltage;
    [ObservableProperty] private double _maxCurrent = KoradModel.Default.MaxCurrent;

    // ---------- readings ----------
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VoltageText), nameof(PowerText))]
    private double _measuredVoltage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentText), nameof(PowerText))]
    private double _measuredCurrent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeText), nameof(IsCv), nameof(IsCc))]
    private KoradStatus? _status;

    public string VoltageText => IsActive ? MeasuredVoltage.ToString("00.00", CultureInfo.InvariantCulture) : "--.--";
    public string CurrentText => IsActive ? MeasuredCurrent.ToString("0.000", CultureInfo.InvariantCulture) : "-.---";
    public string PowerText => IsActive ? (MeasuredVoltage * MeasuredCurrent).ToString("0.00", CultureInfo.InvariantCulture) + " W" : "— W";
    public bool IsCv => Status is { } s && s.Channel1Mode == RegulationMode.ConstantVoltage && IsOutputOn;
    public bool IsCc => Status is { } s && s.Channel1Mode == RegulationMode.ConstantCurrent && IsOutputOn;
    public string ModeText => !IsActive || Status is null ? "—" : !IsOutputOn ? "OFF" : IsCv ? "CV" : "CC";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeText), nameof(IsCv), nameof(IsCc))]
    private bool _isOutputOn;

    [ObservableProperty] private bool _isLocked;

    // ---------- setpoints ----------
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VoltageSetpointText))]
    private double? _deviceVoltageSetpoint;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentSetpointText))]
    private double? _deviceCurrentSetpoint;

    /// <summary>Setpoint stored in the supply (VSET?/ISET?), formatted like the readout display.</summary>
    public string VoltageSetpointText => IsActive && DeviceVoltageSetpoint is { } v ? v.ToString("00.00", CultureInfo.InvariantCulture) : "--.--";
    public string CurrentSetpointText => IsActive && DeviceCurrentSetpoint is { } a ? a.ToString("0.000", CultureInfo.InvariantCulture) : "-.---";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VoltageSlider))]
    private decimal _voltageSetpoint;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentSlider))]
    private decimal _currentSetpoint;

    public double VoltageSlider
    {
        get => (double)VoltageSetpoint;
        set => VoltageSetpoint = Math.Round((decimal)value, 2);
    }

    public double CurrentSlider
    {
        get => (double)CurrentSetpoint;
        set => CurrentSetpoint = Math.Round((decimal)value, 3);
    }

    partial void OnVoltageSetpointChanged(decimal value) { if (!_suppressCommands) _voltageEditDirty = true; }
    partial void OnCurrentSetpointChanged(decimal value) { if (!_suppressCommands) _currentEditDirty = true; }

    // ---------- toggles ----------
    [ObservableProperty] private bool _ovpOn;
    [ObservableProperty] private bool _ocpOn;
    [ObservableProperty] private bool _beepOn;

    partial void OnOvpOnChanged(bool value) => SendToggle(KoradCommands.Ovp(value), Psu.SetOvpAsync, value);
    partial void OnOcpOnChanged(bool value) => SendToggle(KoradCommands.Ocp(value), Psu.SetOcpAsync, value);
    partial void OnBeepOnChanged(bool value) => SendToggle(KoradCommands.Beep(value), Psu.SetBeepAsync, value);

    private void SendToggle(string name, Func<bool, CancellationToken, Task> send, bool value)
    {
        if (_suppressCommands || !IsActive) return;
        _ = RunAsync(() => send(value, CancellationToken.None), $"Nie udało się wysłać {name}");
    }

    // ---------- polling / charts ----------
    [ObservableProperty] private int _pollIntervalMs;

    public IReadOnlyList<Option<int>> ChartWindows { get; } =
    [
        new(30, "30 s"), new(60, "1 min"), new(300, "5 min"), new(900, "15 min"), new(3600, "1 h"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChartWindowSeconds))]
    private Option<int> _selectedChartWindow;

    public double ChartWindowSeconds => SelectedChartWindow.Value;

    [ObservableProperty] private bool _chartAutoScale;

    /// <summary>Measurement history (chart + CSV export).</summary>
    public MeasurementBuffer Samples { get; } = new();

    public int SampleCount => Samples.Count;

    /// <summary>Opens a "save file" dialog and returns a writable stream (set by the view).</summary>
    public Func<string, Task<Stream?>>? SaveFileDialog { get; set; }

    // ---------- connection lifecycle ----------
    private async void OnConnectionChanged(object? sender, EventArgs e)
    {
        StopPolling();
        IsActive = _connection.IsConnected;
        OnPropertyChanged(nameof(VoltageText));
        OnPropertyChanged(nameof(CurrentText));
        OnPropertyChanged(nameof(PowerText));
        OnPropertyChanged(nameof(VoltageSetpointText));
        OnPropertyChanged(nameof(CurrentSetpointText));
        OnPropertyChanged(nameof(ModeText));

        if (!IsActive)
        {
            Status = null;
            IsOutputOn = false;
            DeviceVoltageSetpoint = DeviceCurrentSetpoint = null;
            return;
        }

        var model = KoradModel.FromIdentity(_connection.DeviceIdentity);
        ModelName = model.Name;
        MaxVoltage = model.MaxVoltage;
        MaxCurrent = model.MaxCurrent;
        _log(LogKind.Info, $"Model {model.Name}: zakres 0–{model.MaxVoltage:0.##} V, 0–{model.MaxCurrent:0.###} A.");

        _voltageEditDirty = _currentEditDirty = false;
        await RefreshSetpointsAsync(force: true);
        StartPolling();
    }

    private void StartPolling()
    {
        _pollCts = new CancellationTokenSource();
        _ = PollLoopAsync(_pollCts.Token);
    }

    private void StopPolling()
    {
        _pollCts?.Cancel();
        _pollCts?.Dispose();
        _pollCts = null;
    }

    private async Task PollLoopAsync(CancellationToken ct)
    {
        using var _ = _connection.Transport.BeginBackground();
        var failures = 0;
        var cycle = 0;
        while (!ct.IsCancellationRequested)
        {
            var started = DateTime.Now;
            try
            {
                var v = await Psu.GetOutputVoltageAsync(ct);
                var i = await Psu.GetOutputCurrentAsync(ct);
                var st = await Psu.GetStatusAsync(ct);
                if (++cycle % SetpointRefreshEvery == 0) await RefreshSetpointsAsync(force: false, ct);
                if (ct.IsCancellationRequested) break;

                ApplyReadings(started, v, i, st);
                if (!CommOk) _log(LogKind.Info, "Komunikacja przywrócona.");
                failures = 0;
                CommOk = true;
            }
            catch (OperationCanceledException) { break; }
            catch when (ct.IsCancellationRequested || !_connection.IsConnected) { break; } // user disconnected mid-query
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                _log(LogKind.Error, $"Utracono połączenie z portem: {ex.Message}");
                _connection.Disconnect();
                break;
            }
            catch (Exception ex)
            {
                if (++failures == FailuresBeforeWarning)
                {
                    CommOk = false;
                    _log(LogKind.Error, $"Brak odpowiedzi zasilacza ({ex.Message}).");
                }
            }

            var wait = PollIntervalMs - (int)(DateTime.Now - started).TotalMilliseconds;
            try { await Task.Delay(Math.Max(wait, 10), ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private void ApplyReadings(DateTime time, double v, double i, KoradStatus st)
    {
        MeasuredVoltage = v;
        MeasuredCurrent = i;
        _suppressCommands = true;
        try
        {
            IsOutputOn = st.OutputEnabled;
            IsLocked = st.Locked;
            BeepOn = st.BeepEnabled;
        }
        finally { _suppressCommands = false; }
        Status = st;

        Samples.Add(new MeasurementSample(time, v, i, st.Channel1Mode, st.OutputEnabled));
        OnPropertyChanged(nameof(SampleCount));
    }

    private async Task RefreshSetpointsAsync(bool force, CancellationToken ct = default)
    {
        try
        {
            var vset = await Psu.GetVoltageSetpointAsync(ct);
            var iset = await Psu.GetCurrentSetpointAsync(ct);
            DeviceVoltageSetpoint = vset;
            DeviceCurrentSetpoint = iset;

            _suppressCommands = true;
            try
            {
                if (force || !_voltageEditDirty) { VoltageSetpoint = (decimal)vset; _voltageEditDirty = false; }
                if (force || !_currentEditDirty) { CurrentSetpoint = (decimal)iset; _currentEditDirty = false; }
            }
            finally { _suppressCommands = false; }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (force)
        {
            _log(LogKind.Error, $"Nie udało się odczytać nastaw: {ex.Message}");
        }
    }

    // ---------- commands ----------
    [RelayCommand]
    private Task ApplyVoltageAsync() => RunAsync(async () =>
    {
        var v = Math.Clamp((double)VoltageSetpoint, 0, MaxVoltage);
        await Psu.SetVoltageAsync(v);
        _voltageEditDirty = false;
        await RefreshSetpointsAsync(force: false);
    }, "Nie udało się ustawić napięcia");

    [RelayCommand]
    private Task ApplyCurrentAsync() => RunAsync(async () =>
    {
        var a = Math.Clamp((double)CurrentSetpoint, 0, MaxCurrent);
        await Psu.SetCurrentAsync(a);
        _currentEditDirty = false;
        await RefreshSetpointsAsync(force: false);
    }, "Nie udało się ustawić prądu");

    [RelayCommand]
    private Task OutputOnAsync() => RunAsync(async () => { await Psu.SetOutputAsync(true); IsOutputOn = true; }, "Nie udało się włączyć wyjścia");

    [RelayCommand]
    private Task OutputOffAsync() => RunAsync(async () => { await Psu.SetOutputAsync(false); IsOutputOn = false; }, "Nie udało się wyłączyć wyjścia");

    [RelayCommand]
    private Task RecallAsync(string? memory) => RunAsync(async () =>
    {
        var m = int.Parse(memory ?? "1", CultureInfo.InvariantCulture);
        await Psu.RecallAsync(m);
        _log(LogKind.Info, $"Przywołano pamięć M{m}.");
        await Task.Delay(150);
        await RefreshSetpointsAsync(force: true);
    }, "Nie udało się przywołać pamięci");

    [RelayCommand]
    private Task SaveMemoryAsync(string? memory) => RunAsync(async () =>
    {
        var m = int.Parse(memory ?? "1", CultureInfo.InvariantCulture);
        await Psu.SaveAsync(m);
        _log(LogKind.Info, $"Zapisano bieżące nastawy w pamięci M{m}.");
    }, "Nie udało się zapisać pamięci");

    [RelayCommand]
    private void ClearChart()
    {
        Samples.Clear();
        OnPropertyChanged(nameof(SampleCount));
    }

    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        if (Samples.Count == 0)
        {
            _log(LogKind.Error, "Brak danych do eksportu.");
            return;
        }
        if (SaveFileDialog is null) return;

        var name = $"korad_{DateTime.Now:yyyyMMdd_HHmmss}.csv";
        await using var stream = await SaveFileDialog(name);
        if (stream is null) return;

        var inv = CultureInfo.InvariantCulture;
        await using var w = new StreamWriter(stream, new UTF8Encoding(false));
        await w.WriteLineAsync("time,voltage_V,current_A,power_W,mode,output");
        foreach (var s in Samples.Items.ToList())
        {
            await w.WriteLineAsync(string.Join(',',
                s.Time.ToString("yyyy-MM-dd HH:mm:ss.fff", inv),
                s.Voltage.ToString("0.00", inv),
                s.Current.ToString("0.000", inv),
                (s.Voltage * s.Current).ToString("0.000", inv),
                s.Mode == RegulationMode.ConstantVoltage ? "CV" : "CC",
                s.OutputOn ? "1" : "0"));
        }
        _log(LogKind.Info, $"Zapisano {Samples.Count} próbek do {name}.");
    }

    private async Task RunAsync(Func<Task> action, string errorPrefix)
    {
        if (!IsActive) return;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _log(LogKind.Error, $"{errorPrefix}: {ex.Message}");
        }
    }

    public void Dispose()
    {
        _connection.ConnectionChanged -= OnConnectionChanged;
        StopPolling();
    }
}

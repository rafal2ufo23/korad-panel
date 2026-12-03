using Avalonia.Threading;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KoradPanel.App.Controls;
using KoradPanel.App.Services;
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

    private readonly MemoryStore _memoryStore;

    public ControlPanelViewModel(ConnectionViewModel connection, LogSink log, int pollIntervalMs, int chartWindowSeconds,
        MemoryStore memoryStore, bool chartAutoScale = false)
    {
        _chartAutoScale = chartAutoScale;
        _memoryStore = memoryStore;
        _connection = connection;
        _log = log;
        _pollIntervalMs = Math.Clamp(pollIntervalMs, 100, 5000);
        _selectedChartWindow = ChartWindows.FirstOrDefault(o => o.Value == chartWindowSeconds) ?? ChartWindows[1];
        _connection.ConnectionChanged += OnConnectionChanged;
        Loc.LanguageChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(SampleCountText));
            OnPropertyChanged(nameof(VoltageTip));
            OnPropertyChanged(nameof(CurrentTip));
        };
    }

    private KoradPowerSupply Psu => _connection.PowerSupply;

    // ---------- state ----------
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadMemoriesCommand))]
    private bool _isActive;
    [ObservableProperty] private bool _commOk = true;

    /// <summary>
    /// Set while the programmed test runs: the test owns the supply, so manual changes (setpoints,
    /// output, protections, memories) are locked. Readouts and the chart stay active.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanControl))]
    [NotifyCanExecuteChangedFor(nameof(ReadMemoriesCommand))]
    private bool _isProgramRunning;

    public bool CanControl => !IsProgramRunning;
    [ObservableProperty] private string _modelName = KoradModel.Default.Name;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VoltageTip))]
    private double _maxVoltage = KoradModel.Default.MaxVoltage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentTip))]
    private double _maxCurrent = KoradModel.Default.MaxCurrent;

    /// <summary>Input field tooltips with the allowed range (depends on the model).</summary>
    public string VoltageTip => Loc.F("Panel.VoltageTip", Fmt(0, "0.00"), Fmt(MaxVoltage, "0.00"));
    public string CurrentTip => Loc.F("Panel.CurrentTip", Fmt(0, "0.000"), Fmt(MaxCurrent, "0.000"));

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

    // Displays use the same culture as the NumericUpDown input fields (decimal dot, see Program.UseDotDecimalSeparator).
    private const string VoltageFormat = "00.00", CurrentFormat = "0.000";
    private static string Sep => CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
    private static string Fmt(double value, string format) => value.ToString(format, CultureInfo.CurrentCulture);
    private static string VoltagePlaceholder => $"--{Sep}--";
    private static string CurrentPlaceholder => $"-{Sep}---";

    public string VoltageText => IsActive ? Fmt(MeasuredVoltage, VoltageFormat) : VoltagePlaceholder;
    public string CurrentText => IsActive ? Fmt(MeasuredCurrent, CurrentFormat) : CurrentPlaceholder;
    /// <summary>Power display: placeholder when disconnected, "OFF" when the output is off.</summary>
    public string PowerText => !IsActive ? VoltagePlaceholder : !IsOutputOn ? "OFF" : Fmt(MeasuredVoltage * MeasuredCurrent, "0.00");
    public bool PowerUnitVisible => !IsActive || IsOutputOn;
    public bool IsCv => Status is { } s && s.Channel1Mode == RegulationMode.ConstantVoltage && IsOutputOn;
    public bool IsCc => Status is { } s && s.Channel1Mode == RegulationMode.ConstantCurrent && IsOutputOn;
    public string ModeText => !IsActive || Status is null ? "—" : !IsOutputOn ? "OFF" : IsCv ? "CV" : "CC";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeText), nameof(IsCv), nameof(IsCc), nameof(PowerText), nameof(PowerUnitVisible))]
    [NotifyCanExecuteChangedFor(nameof(ReadMemoriesCommand))]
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
    public string VoltageSetpointText => IsActive && DeviceVoltageSetpoint is { } v ? Fmt(v, VoltageFormat) : VoltagePlaceholder;
    public string CurrentSetpointText => IsActive && DeviceCurrentSetpoint is { } a ? Fmt(a, CurrentFormat) : CurrentPlaceholder;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VoltageSlider))]
    private decimal? _voltageSetpoint;   // nullable: the input field is temporarily empty while typing

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentSlider))]
    private decimal? _currentSetpoint;

    public double VoltageSlider
    {
        get => (double)(VoltageSetpoint ?? (decimal)(DeviceVoltageSetpoint ?? 0));
        set => VoltageSetpoint = Math.Round((decimal)value, 2);
    }

    public double CurrentSlider
    {
        get => (double)(CurrentSetpoint ?? (decimal)(DeviceCurrentSetpoint ?? 0));
        set => CurrentSetpoint = Math.Round((decimal)value, 3);
    }

    partial void OnVoltageSetpointChanged(decimal? value)
    {
        if (_suppressCommands) return;
        _voltageEditDirty = true;
        if (LiveSetpoints) _ = LiveSendAsync(voltage: true);
    }

    partial void OnCurrentSetpointChanged(decimal? value)
    {
        if (_suppressCommands) return;
        _currentEditDirty = true;
        if (LiveSetpoints) _ = LiveSendAsync(voltage: false);
    }

    // ---------- live setpoints ----------
    /// <summary>Minimum pause between two live VSET/ISET commands while the value keeps changing
    /// (dragging the slider): intermediate values are skipped, the last one is always sent.</summary>
    private const int LiveSendIntervalMs = 120;
    private bool _liveVoltageBusy, _liveCurrentBusy;

    /// <summary>
    /// Setpoints are sent as soon as they change (slider, typing, up/down) instead of with the Set
    /// buttons, which are hidden. Configured in Settings → General.
    /// </summary>
    [ObservableProperty] private bool _liveSetpoints;

    /// <summary>UI thread. Sends the latest voltage/current setpoint; while a send is in progress,
    /// further changes are picked up by the running loop (only the newest value goes out).</summary>
    private async Task LiveSendAsync(bool voltage)
    {
        if (voltage ? _liveVoltageBusy : _liveCurrentBusy) return;
        if (voltage) _liveVoltageBusy = true; else _liveCurrentBusy = true;
        double? sent = null;
        try
        {
            while (LiveSetpoints && IsActive && !IsProgramRunning)
            {
                if ((voltage ? VoltageSetpoint : CurrentSetpoint) is not { } setpoint) break;   // empty field
                var value = voltage
                    ? Math.Round(Math.Clamp((double)setpoint, 0, MaxVoltage), 2)
                    : Math.Round(Math.Clamp((double)setpoint, 0, MaxCurrent), 3);
                if (value == sent) break;   // nothing new since the last command

                if (voltage) await Psu.SetVoltageAsync(value); else await Psu.SetCurrentAsync(value);
                sent = value;
                await Task.Delay(LiveSendIntervalMs);
            }
        }
        catch (Exception ex)
        {
            _log(LogKind.Error, $"{Loc.T(voltage ? "Err.SetVoltage" : "Err.SetCurrent")}: {Loc.Error(ex)}");
        }
        finally
        {
            if (voltage) _liveVoltageBusy = false; else _liveCurrentBusy = false;
        }

        if (sent is not { } s) return;
        // the supply now holds the value: show it in the setpoint display, let polling update the field again
        if (voltage) { DeviceVoltageSetpoint = s; if (VoltageSetpoint == (decimal)s) _voltageEditDirty = false; }
        else { DeviceCurrentSetpoint = s; if (CurrentSetpoint == (decimal)s) _currentEditDirty = false; }
        UpdateActiveMemory();
    }

    // ---------- memories ----------
    // The protocol cannot report which memory was selected (e.g. with the M1–M5 keys on the front
    // panel). The contents of the memories are therefore learned (recall/save from the app, or
    // "Read memories") and stored per device; the memory whose values equal the supply's current
    // setpoints is highlighted.
    private MemorySlot?[] _memories = new MemorySlot?[MemoryStore.Count];
    private bool _readingMemories;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Mem1Active), nameof(Mem2Active), nameof(Mem3Active), nameof(Mem4Active), nameof(Mem5Active))]
    private int? _activeMemory;

    public bool Mem1Active => ActiveMemory == 1;
    public bool Mem2Active => ActiveMemory == 2;
    public bool Mem3Active => ActiveMemory == 3;
    public bool Mem4Active => ActiveMemory == 4;
    public bool Mem5Active => ActiveMemory == 5;

    private static bool Matches(MemorySlot? slot, double v, double a) =>
        slot is not null && Math.Abs(slot.Voltage - v) < 0.005 && Math.Abs(slot.Current - a) < 0.0005;

    /// <summary>Remembers the contents of memory <paramref name="m"/> (= the current setpoints) and highlights it.</summary>
    private void LearnMemory(int m)
    {
        if (DeviceVoltageSetpoint is not { } v || DeviceCurrentSetpoint is not { } a) return;
        var slot = new MemorySlot(v, a);
        _memories[m - 1] = slot;
        _memoryStore.Set(_connection.DeviceIdentity, m, slot);
        ActiveMemory = m;
    }

    /// <summary>Highlights the memory matching the current setpoints (keeps the current one if it still matches).</summary>
    private void UpdateActiveMemory()
    {
        if (_readingMemories) return;
        if (DeviceVoltageSetpoint is not { } v || DeviceCurrentSetpoint is not { } a) { ActiveMemory = null; return; }
        if (ActiveMemory is { } cur && Matches(_memories[cur - 1], v, a)) return;
        int? found = null;
        for (var i = 0; i < _memories.Length; i++)
            if (Matches(_memories[i], v, a)) { found = i + 1; break; }
        ActiveMemory = found;
    }

    private bool CanReadMemories() => IsActive && !IsOutputOn && !_readingMemories && !IsProgramRunning;

    /// <summary>
    /// Reads M1–M5 by recalling each memory and querying VSET?/ISET?, then restores the previous
    /// setpoints. Only allowed with the output off, because recalling changes the output setpoints.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanReadMemories))]
    private Task ReadMemoriesAsync() => RunAsync(async () =>
    {
        if (DeviceVoltageSetpoint is not { } origV || DeviceCurrentSetpoint is not { } origA) return;
        _readingMemories = true;
        ReadMemoriesCommand.NotifyCanExecuteChanged();
        try
        {
            for (var m = 1; m <= MemoryStore.Count; m++)
            {
                await Psu.RecallAsync(m);
                await Task.Delay(150);
                var v = await Psu.GetVoltageSetpointAsync();
                var a = await Psu.GetCurrentSetpointAsync();
                _memories[m - 1] = new MemorySlot(v, a);
                _memoryStore.Set(_connection.DeviceIdentity, m, _memories[m - 1]!);
            }
            await Psu.SetVoltageAsync(origV);
            await Psu.SetCurrentAsync(origA);
            _log(LogKind.Info, Loc.F("Log.MemoriesRead", string.Join(", ", _memories.Select((x, i) =>
                $"M{i + 1} {x!.Voltage.ToString("0.00", CultureInfo.CurrentCulture)} V/{x.Current.ToString("0.000", CultureInfo.CurrentCulture)} A"))));
        }
        finally
        {
            _readingMemories = false;
            ReadMemoriesCommand.NotifyCanExecuteChanged();
        }
        await RefreshSetpointsAsync(force: true);
    }, Loc.T("Err.ReadMemories"));

    // ---------- toggles ----------
    [ObservableProperty] private bool _ovpOn;
    [ObservableProperty] private bool _ocpOn;
    [ObservableProperty] private bool _beepOn;

    partial void OnOvpOnChanged(bool value) => SendToggle(KoradCommands.Ovp(value), Psu.SetOvpAsync, value);
    partial void OnOcpOnChanged(bool value) => SendToggle(KoradCommands.Ocp(value), Psu.SetOcpAsync, value);
    partial void OnBeepOnChanged(bool value) => SendToggle(KoradCommands.Beep(value), Psu.SetBeepAsync, value);

    private void SendToggle(string name, Func<bool, CancellationToken, Task> send, bool value)
    {
        if (_suppressCommands || !IsActive || IsProgramRunning) return;
        _ = RunAsync(() => send(value, CancellationToken.None), Loc.F("Err.Send", name));
    }

    // ---------- polling / charts ----------
    [ObservableProperty] private int? _pollIntervalMs;   // nullable: empty input field
    private int PollInterval => PollIntervalMs is { } ms ? Math.Clamp(ms, 100, 5000) : 300;

    public IReadOnlyList<Option<int>> ChartWindows { get; } =
    [
        Option<int>.Literal(30, "30 s"), Option<int>.Literal(60, "1 min"), Option<int>.Literal(300, "5 min"),
        Option<int>.Literal(900, "15 min"), Option<int>.Literal(3600, "1 h"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChartWindowSeconds))]
    private Option<int> _selectedChartWindow;

    public double ChartWindowSeconds => SelectedChartWindow.Value;

    [ObservableProperty] private bool _chartAutoScale;

    /// <summary>Trace visibility, toggled by clicking the chart legend.</summary>
    [ObservableProperty] private bool _showVoltageTrace = true;
    [ObservableProperty] private bool _showCurrentTrace = true;
    [ObservableProperty] private bool _showPowerTrace;   // power hidden by default

    /// <summary>Measurement history (chart + CSV export).</summary>
    public MeasurementBuffer Samples { get; } = new();

    public int SampleCount => Samples.Count;
    public string SampleCountText => Loc.F("Chart.Samples", Samples.Count);

    /// <summary>Opens a "save file" dialog and returns a writable stream (set by the view).</summary>
    public Func<string, Task<Stream?>>? SaveFileDialog { get; set; }

    // ---------- connection lifecycle ----------
    // async void event handler: every exception must be handled here, otherwise it would reach
    // the dispatcher (logged by ErrorHandling, but the panel would be left half-initialised).
    private async void OnConnectionChanged(object? sender, EventArgs e)
    {
        try
        {
            await OnConnectionChangedCoreAsync();
        }
        catch (Exception ex)
        {
            _log(LogKind.Error, Loc.F("Err.ReadSetpoints", Loc.Error(ex)));
        }
    }

    private async Task OnConnectionChangedCoreAsync()
    {
        StopPolling();
        IsActive = _connection.IsConnected;
        OnPropertyChanged(nameof(VoltageText));
        OnPropertyChanged(nameof(CurrentText));
        OnPropertyChanged(nameof(PowerText));
        OnPropertyChanged(nameof(PowerUnitVisible));
        OnPropertyChanged(nameof(VoltageSetpointText));
        OnPropertyChanged(nameof(CurrentSetpointText));
        OnPropertyChanged(nameof(ModeText));

        if (!IsActive)
        {
            Status = null;
            IsOutputOn = false;
            DeviceVoltageSetpoint = DeviceCurrentSetpoint = null;
            ActiveMemory = null;
            return;
        }

        _memories = _memoryStore.Get(_connection.DeviceIdentity);
        var model = KoradModel.FromIdentity(_connection.DeviceIdentity);
        ModelName = model.Name;
        MaxVoltage = model.MaxVoltage;
        MaxCurrent = model.MaxCurrent;
        _log(LogKind.Info, Loc.F("Log.Model", model.Name, model.MaxVoltage.ToString("0.##"), model.MaxCurrent.ToString("0.###")));

        _voltageEditDirty = _currentEditDirty = false;
        await RefreshSetpointsAsync(force: true);
        StartPolling();
    }

    private void StartPolling()
    {
        _pollCts = new CancellationTokenSource();
        var ct = _pollCts.Token;
        // Polling runs on a worker thread so that UI work (rendering, chart) never delays the
        // serial communication; results are posted to the UI thread.
        _ = Task.Run(() => PollLoopAsync(ct), ct);
    }

    private void StopPolling()
    {
        _pollCts?.Cancel();
        _pollCts?.Dispose();
        _pollCts = null;
    }

    /// <summary>Runs on a worker thread; every UI/view-model update is posted to the UI thread.</summary>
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
                var v = await Psu.GetOutputVoltageAsync(ct).ConfigureAwait(false);
                var i = await Psu.GetOutputCurrentAsync(ct).ConfigureAwait(false);
                var st = await Psu.GetStatusAsync(ct).ConfigureAwait(false);
                (double V, double A)? setpoints = null;
                if (++cycle % SetpointRefreshEvery == 0)
                {
                    var vset = await Psu.GetVoltageSetpointAsync(ct).ConfigureAwait(false);
                    var iset = await Psu.GetCurrentSetpointAsync(ct).ConfigureAwait(false);
                    setpoints = (vset, iset);
                }
                if (ct.IsCancellationRequested) break;

                failures = 0;
                Dispatcher.UIThread.Post(() =>
                {
                    if (ct.IsCancellationRequested) return;
                    ApplyReadings(started, v, i, st);
                    if (setpoints is { } sp) ApplySetpoints(sp.V, sp.A, force: false);
                    if (!CommOk) _log(LogKind.Info, Loc.T("Log.CommRestored"));
                    CommOk = true;
                });
            }
            catch (OperationCanceledException) { break; }
            catch when (ct.IsCancellationRequested || !_connection.IsConnected) { break; } // user disconnected mid-query
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                // Port gone: the transport reports ConnectionLost and the connection view model
                // logs it and disconnects (which cancels this loop).
                break;
            }
            catch (Exception ex)
            {
                if (++failures == FailuresBeforeWarning)
                    Dispatcher.UIThread.Post(() =>
                    {
                        CommOk = false;
                        _log(LogKind.Error, Loc.F("Log.NoReply", Loc.Error(ex)));
                    });
            }

            // Keep at least a few ms free so that user commands (Set, ON/OFF…) get the port promptly.
            var wait = PollInterval - (int)(DateTime.Now - started).TotalMilliseconds;
            try { await Task.Delay(Math.Max(wait, 5), ct).ConfigureAwait(false); }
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
        OnPropertyChanged(nameof(SampleCountText));
    }

    /// <summary>UI thread: shows the supply's setpoints; the input fields follow unless the user is editing them.</summary>
    private void ApplySetpoints(double vset, double iset, bool force)
    {
        DeviceVoltageSetpoint = vset;
        DeviceCurrentSetpoint = iset;
        UpdateActiveMemory();

        _suppressCommands = true;
        try
        {
            if (force || !_voltageEditDirty) { VoltageSetpoint = (decimal)vset; _voltageEditDirty = false; }
            if (force || !_currentEditDirty) { CurrentSetpoint = (decimal)iset; _currentEditDirty = false; }
        }
        finally { _suppressCommands = false; }
    }

    private async Task RefreshSetpointsAsync(bool force, CancellationToken ct = default)
    {
        try
        {
            var vset = await Psu.GetVoltageSetpointAsync(ct);
            var iset = await Psu.GetCurrentSetpointAsync(ct);
            ApplySetpoints(vset, iset, force);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (force)
        {
            _log(LogKind.Error, Loc.F("Err.ReadSetpoints", Loc.Error(ex)));
        }
    }

    // ---------- API for the programmed test ----------
    /// <summary>Sets voltage and current (clamped to the model range) and refreshes the setpoint displays.
    /// Throws when not connected or on communication errors.</summary>
    public async Task ProgramSetpointsAsync(double volts, double amps, CancellationToken ct)
    {
        if (!IsActive) throw new InvalidOperationException(Loc.T("Prog.NotConnected"));
        await Psu.SetVoltageAsync(Math.Clamp(volts, 0, MaxVoltage), ct);
        await Psu.SetCurrentAsync(Math.Clamp(amps, 0, MaxCurrent), ct);
        _voltageEditDirty = _currentEditDirty = false;
        await RefreshSetpointsAsync(force: true, ct);
    }

    /// <summary>Switches the output on/off. Throws when not connected or on communication errors.</summary>
    public async Task ProgramOutputAsync(bool on, CancellationToken ct)
    {
        if (!IsActive) throw new InvalidOperationException(Loc.T("Prog.NotConnected"));
        await Psu.SetOutputAsync(on, ct);
        IsOutputOn = on;
    }

    // ---------- commands ----------
    [RelayCommand]
    private Task ApplyVoltageAsync() => RunAsync(async () =>
    {
        if (VoltageSetpoint is not { } setpoint) return;   // empty field
        var v = Math.Clamp((double)setpoint, 0, MaxVoltage);
        await Psu.SetVoltageAsync(v);
        _voltageEditDirty = false;
        await RefreshSetpointsAsync(force: false);
    }, Loc.T("Err.SetVoltage"));

    [RelayCommand]
    private Task ApplyCurrentAsync() => RunAsync(async () =>
    {
        if (CurrentSetpoint is not { } setpoint) return;   // empty field
        var a = Math.Clamp((double)setpoint, 0, MaxCurrent);
        await Psu.SetCurrentAsync(a);
        _currentEditDirty = false;
        await RefreshSetpointsAsync(force: false);
    }, Loc.T("Err.SetCurrent"));

    [RelayCommand]
    private Task OutputOnAsync() => RunAsync(async () => { await Psu.SetOutputAsync(true); IsOutputOn = true; }, Loc.T("Err.OutputOn"));

    [RelayCommand]
    private Task OutputOffAsync() => RunAsync(async () => { await Psu.SetOutputAsync(false); IsOutputOn = false; }, Loc.T("Err.OutputOff"));

    [RelayCommand]
    private Task RecallAsync(string? memory) => RunAsync(async () =>
    {
        var m = int.Parse(memory ?? "1", CultureInfo.InvariantCulture);
        await Psu.RecallAsync(m);
        _log(LogKind.Info, Loc.F("Log.Recalled", m));
        await Task.Delay(150);
        await RefreshSetpointsAsync(force: true);
        LearnMemory(m);
    }, Loc.T("Err.Recall"));

    [RelayCommand]
    private Task SaveMemoryAsync(string? memory) => RunAsync(async () =>
    {
        var m = int.Parse(memory ?? "1", CultureInfo.InvariantCulture);
        await Psu.SaveAsync(m);
        _log(LogKind.Info, Loc.F("Log.Saved", m));
        await RefreshSetpointsAsync(force: false);
        LearnMemory(m);
    }, Loc.T("Err.Save"));

    [RelayCommand]
    private void ClearChart()
    {
        Samples.Clear();
        OnPropertyChanged(nameof(SampleCount));
        OnPropertyChanged(nameof(SampleCountText));
    }

    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        if (Samples.Count == 0)
        {
            _log(LogKind.Error, Loc.T("Err.NoData"));
            return;
        }
        if (SaveFileDialog is null) return;

        // Snapshot at the moment of the click: samples arriving while the save dialog is open
        // are not exported.
        var snapshot = Samples.Items.ToList();
        var name = $"korad_{DateTime.Now:yyyyMMdd_HHmmss}.csv";
        try
        {
            await using var stream = await SaveFileDialog(name);
            if (stream is null) return;

            var inv = CultureInfo.InvariantCulture;
            await using var w = new StreamWriter(stream, new UTF8Encoding(false));
            await w.WriteLineAsync("time,voltage_V,current_A,power_W,mode,output");
            foreach (var s in snapshot)
            {
                await w.WriteLineAsync(string.Join(',',
                    s.Time.ToString("yyyy-MM-dd HH:mm:ss.fff", inv),
                    s.Voltage.ToString("0.00", inv),
                    s.Current.ToString("0.000", inv),
                    (s.Voltage * s.Current).ToString("0.000", inv),
                    s.Mode == RegulationMode.ConstantVoltage ? "CV" : "CC",
                    s.OutputOn ? "1" : "0"));
            }
            _log(LogKind.Info, Loc.F("Log.Exported", snapshot.Count, name));
        }
        catch (Exception ex)   // file not writable, disk full, …
        {
            _log(LogKind.Error, Loc.F("Err.Export", ex.Message));
        }
    }

    /// <summary>Runs a manual command (ignored while disconnected or while the programmed test runs).</summary>
    private async Task RunAsync(Func<Task> action, string errorPrefix)
    {
        if (!IsActive || IsProgramRunning) return;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _log(LogKind.Error, $"{errorPrefix}: {Loc.Error(ex)}");
        }
    }

    public void Dispose()
    {
        _connection.ConnectionChanged -= OnConnectionChanged;
        StopPolling();
    }
}

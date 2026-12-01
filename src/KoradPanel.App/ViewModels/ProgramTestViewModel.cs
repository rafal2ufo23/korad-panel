using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KoradPanel.App.Services;

namespace KoradPanel.App.ViewModels;

public enum SaveChoice { Save, Discard, Cancel }

/// <summary>
/// Programmed test: a list of steps (voltage, current, duration) executed in table order, repeated
/// N times. Disabled steps are skipped. Start switches the output on with the first step's
/// setpoints; the end of the program or Stop switches the output off.
/// </summary>
public sealed partial class ProgramTestViewModel : ViewModelBase
{
    public const int MaxRepetitions = 100;
    public const double MaxSeconds = 86_400;

    private readonly ControlPanelViewModel _panel;
    private readonly ConnectionViewModel _connection;
    private readonly LogSink _log;
    private CancellationTokenSource? _cts;

    public ProgramTestViewModel(ControlPanelViewModel panel, ConnectionViewModel connection, LogSink log)
    {
        _panel = panel;
        _connection = connection;
        _log = log;
        _repetitions = 1;
        Steps.CollectionChanged += OnStepsChanged;

        _panel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ControlPanelViewModel.IsActive))
            {
                StartStopCommand.NotifyCanExecuteChanged();
                if (!_panel.IsActive) _cts?.Cancel();   // disconnected during the test
            }
            if (e.PropertyName is nameof(ControlPanelViewModel.MaxVoltage) or nameof(ControlPanelViewModel.MaxCurrent))
            {
                OnPropertyChanged(nameof(MaxVoltage));
                OnPropertyChanged(nameof(MaxCurrent));
            }
        };
        Loc.LanguageChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(StartStopText));
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(FileTitle));
        };
    }

    // ---------- file / unsaved changes ----------
    // Steps are not stored in the settings: they are saved to / loaded from program files.

    /// <summary>File dialogs and confirmations, provided by the view.</summary>
    public Func<string, Task<string?>>? PickSavePath { get; set; }
    public Func<Task<string?>>? PickOpenPath { get; set; }
    public Func<Task<bool>>? ConfirmClear { get; set; }
    public Func<Task<SaveChoice>>? AskSaveChanges { get; set; }
    /// <summary>"Clear the chart before the test?" – true = clear.</summary>
    public Func<Task<bool>>? AskClearChart { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileTitle))]
    private string? _filePath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileTitle))]
    private bool _isDirty;

    /// <summary>File name (or "unsaved program") with * when there are unsaved changes.</summary>
    public string FileTitle => (FilePath is null ? Loc.T("Prog.Untitled") : Path.GetFileName(FilePath)) + (IsDirty ? " *" : "");

    private bool _loading;

    private void OnStepsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
            foreach (ProgramStepViewModel step in e.NewItems) step.PropertyChanged += OnStepPropertyChanged;
        if (e.OldItems is not null)
            foreach (ProgramStepViewModel step in e.OldItems) step.PropertyChanged -= OnStepPropertyChanged;
        MarkDirty();
        ClearCommand.NotifyCanExecuteChanged();
    }

    private void OnStepPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ProgramStepViewModel.IsActive)) MarkDirty();
    }

    partial void OnRepetitionsChanged(int? value) => MarkDirty();

    private void MarkDirty()
    {
        if (!_loading) IsDirty = true;
    }

    private bool CanClear() => CanEdit && Steps.Count > 0;

    [RelayCommand(CanExecute = nameof(CanClear))]
    private async Task ClearAsync()
    {
        if (ConfirmClear is not null && !await ConfirmClear()) return;
        Steps.Clear();
    }

    [RelayCommand]
    private async Task OpenAsync()
    {
        if (IsRunning || PickOpenPath is null) return;
        if (!await ConfirmUnsavedAsync()) return;
        var path = await PickOpenPath();
        if (path is null) return;
        try
        {
            var file = await ProgramFile.LoadAsync(path);
            _loading = true;
            Steps.Clear();
            foreach (var s in file.Steps) Steps.Add(ProgramStepViewModel.FromData(s));
            Repetitions = Math.Clamp(file.Repetitions, 1, MaxRepetitions);
            _loading = false;
            FilePath = path;
            IsDirty = false;
            _log(LogKind.Info, Loc.F("Prog.Loaded", path, file.Steps.Count));
        }
        catch (Exception ex)
        {
            _loading = false;
            _log(LogKind.Error, Loc.F("Prog.FileError", ex.Message));
        }
    }

    [RelayCommand]
    private Task<bool> SaveAsync() => SaveToAsync(FilePath);

    [RelayCommand]
    private Task<bool> SaveAsAsync() => SaveToAsync(null);

    private async Task<bool> SaveToAsync(string? path)
    {
        if (path is null)
        {
            if (PickSavePath is null) return false;
            var suggested = FilePath is null ? $"program.{ProgramFile.Extension}" : Path.GetFileName(FilePath);
            path = await PickSavePath(suggested);
            if (path is null) return false;
        }
        try
        {
            await new ProgramFile { Repetitions = Repetitions ?? 1, Steps = ToData() }.SaveAsync(path);
            FilePath = path;
            IsDirty = false;
            _log(LogKind.Info, Loc.F("Prog.Saved", path));
            return true;
        }
        catch (Exception ex)
        {
            _log(LogKind.Error, Loc.F("Prog.FileError", ex.Message));
            return false;
        }
    }

    /// <summary>
    /// When the table has unsaved changes asks whether to save them.
    /// Returns false when the user cancelled (or saving failed) – the caller must not continue.
    /// </summary>
    public async Task<bool> ConfirmUnsavedAsync()
    {
        if (!IsDirty || AskSaveChanges is null) return true;
        return await AskSaveChanges() switch
        {
            SaveChoice.Save => await SaveToAsync(FilePath),
            SaveChoice.Discard => true,
            _ => false,
        };
    }

    public ObservableCollection<ProgramStepViewModel> Steps { get; } = [];

    public double MaxVoltage => _panel.MaxVoltage;
    public double MaxCurrent => _panel.MaxCurrent;

    [ObservableProperty] private int? _repetitions;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartStopText), nameof(CanEdit), nameof(StatusText))]
    [NotifyCanExecuteChangedFor(nameof(ClearCommand))]
    private bool _isRunning;

    public bool CanEdit => !IsRunning;

    // Lock manual control of the supply while the test runs.
    partial void OnIsRunningChanged(bool value) => _panel.IsProgramRunning = value;
    public string StartStopText => Loc.T(IsRunning ? "Prog.Stop" : "Prog.Start");

    // ---------- progress ----------
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StatusText))] private int _currentCycle;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StatusText))] private int _currentStepNumber;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StatusText))] private double _remainingSeconds;

    /// <summary>Overall progress of the run in percent (by time: done / total duration of all cycles).</summary>
    [ObservableProperty] private double _progressPercent;

    public string StatusText => IsRunning
        ? Loc.F("Prog.Status", CurrentCycle, Repetitions ?? 1, CurrentStepNumber,
            RemainingSeconds.ToString("0.0", CultureInfo.CurrentCulture))
        : Loc.T("Prog.Idle");

    // ---------- table editing ----------
    [RelayCommand]
    private void AddStep()
    {
        var last = Steps.LastOrDefault();
        Steps.Add(new ProgramStepViewModel
        {
            Voltage = last?.Voltage ?? 5m,
            Current = last?.Current ?? 1m,
            Seconds = last?.Seconds ?? 10m,
        });
    }

    [RelayCommand]
    private void RemoveStep(ProgramStepViewModel? step)
    {
        if (step is not null && !IsRunning) Steps.Remove(step);
    }

    public void MoveStep(int from, int to)
    {
        if (IsRunning || from == to || from < 0 || to < 0 || from >= Steps.Count || to >= Steps.Count) return;
        Steps.Move(from, to);
    }

    public List<ProgramStepData> ToData() => Steps.Select(s => s.ToData()).ToList();

    // ---------- execution ----------
    private bool CanStartStop() => IsRunning || _panel.IsActive;

    // AllowConcurrentExecutions: the same command is used as "Stop" while the test runs.
    [RelayCommand(CanExecute = nameof(CanStartStop), AllowConcurrentExecutions = true)]
    private async Task StartStopAsync()
    {
        if (IsRunning)
        {
            _cts?.Cancel();
            return;
        }

        var steps = Steps.Where(s => s.Enabled).ToList();
        if (steps.Count == 0)
        {
            _log(LogKind.Error, Loc.T("Prog.NoSteps"));
            return;
        }
        if (steps.FirstOrDefault(s => !s.IsValid) is { } invalid)
        {
            _log(LogKind.Error, Loc.F("Prog.InvalidStep", Steps.IndexOf(invalid) + 1));
            return;
        }

        // Offer a clean chart for the test (only when there is something to clear).
        if (_panel.SampleCount > 0 && AskClearChart is not null && await AskClearChart())
            _panel.ClearChartCommand.Execute(null);
        if (!_panel.IsActive) return;   // disconnected while the question was open

        var reps = Math.Clamp(Repetitions ?? 1, 1, MaxRepetitions);
        if (Repetitions != reps) Repetitions = reps;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        IsRunning = true;
        ProgressPercent = 0;
        var totalSeconds = reps * steps.Sum(st => Math.Clamp((double)st.Seconds!, 0.1, MaxSeconds));
        var doneSeconds = 0.0;   // durations of the steps already finished
        _log(LogKind.Info, Loc.F("Prog.Started", steps.Count, reps));
        var outputOn = false;
        try
        {
            for (var cycle = 1; cycle <= reps; cycle++)
            {
                CurrentCycle = cycle;
                foreach (var step in steps)
                {
                    ct.ThrowIfCancellationRequested();
                    CurrentStepNumber = Steps.IndexOf(step) + 1;
                    step.IsActive = true;
                    // the step time includes sending the setpoints, so the program keeps its total duration
                    var sw = Stopwatch.StartNew();
                    try
                    {
                        await _panel.ProgramSetpointsAsync((double)step.Voltage!, (double)step.Current!, ct);
                        if (!outputOn)
                        {
                            await _panel.ProgramOutputAsync(true, ct);
                            outputOn = true;
                        }

                        var duration = TimeSpan.FromSeconds(Math.Clamp((double)step.Seconds!, 0.1, MaxSeconds));
                        while (sw.Elapsed < duration)
                        {
                            RemainingSeconds = Math.Max(0, (duration - sw.Elapsed).TotalSeconds);
                            ProgressPercent = Math.Min(100, 100 * (doneSeconds + sw.Elapsed.TotalSeconds) / totalSeconds);
                            var left = duration - sw.Elapsed;
                            await Task.Delay(left < TimeSpan.FromMilliseconds(100) ? left : TimeSpan.FromMilliseconds(100), ct);
                        }
                        RemainingSeconds = 0;
                        doneSeconds += duration.TotalSeconds;
                        ProgressPercent = Math.Min(100, 100 * doneSeconds / totalSeconds);
                    }
                    finally
                    {
                        step.IsActive = false;
                    }
                }
            }
            _log(LogKind.Info, Loc.T("Prog.Finished"));
        }
        catch (OperationCanceledException)
        {
            _log(LogKind.Info, Loc.T("Prog.Stopped"));
        }
        catch (Exception ex)
        {
            _log(LogKind.Error, Loc.F("Prog.Error", Loc.Error(ex)));
        }
        finally
        {
            if (outputOn && _connection.IsConnected)
            {
                try { await _panel.ProgramOutputAsync(false, CancellationToken.None); }
                catch (Exception ex) { _log(LogKind.Error, Loc.F("Prog.Error", Loc.Error(ex))); }
            }
            foreach (var s in Steps) s.IsActive = false;
            _cts.Dispose();
            _cts = null;
            IsRunning = false;
            StartStopCommand.NotifyCanExecuteChanged();
        }
    }

    public void Stop() => _cts?.Cancel();
}

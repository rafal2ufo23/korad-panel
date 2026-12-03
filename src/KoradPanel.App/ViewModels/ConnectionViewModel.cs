using System.Collections.ObjectModel;
using System.IO.Ports;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KoradPanel.App.Services;
using KoradPanel.Core.Protocol;
using KoradPanel.Core.Serial;

namespace KoradPanel.App.ViewModels;

/// <summary>Serial connection parameters, port list, connect/disconnect and device detection.</summary>
public sealed partial class ConnectionViewModel : ViewModelBase, IDisposable
{
    private readonly LogSink _log;
    private readonly DispatcherTimer _portWatcher;
    private CancellationTokenSource? _scanCts;
    private readonly HashSet<string> _manualPorts = [];

    public ConnectionViewModel(SerialConnectionSettings initial, LogSink log)
    {
        _log = log;
        Transport = new KoradSerialTransport();
        Transport.Traffic += OnTraffic;
        Transport.ConnectionLost += OnConnectionLost;
        PowerSupply = new KoradPowerSupply(Transport);

        _selectedParity = ParityOptions[0];
        _selectedStopBits = StopBitsOptions[0];
        _selectedHandshake = HandshakeOptions[0];
        ApplySettings(initial);

        RefreshPorts();

        // Hot-plug detection: refresh the list every 2 s while disconnected.
        _portWatcher = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) =>
        {
            if (!IsConnected && !IsBusy) RefreshPorts(quiet: true);
        });
        _portWatcher.Start();

        Loc.LanguageChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(ConnectButtonText));
            OnPropertyChanged(nameof(StatusText));
        };
    }

    public KoradSerialTransport Transport { get; }
    public KoradPowerSupply PowerSupply { get; }

    /// <summary>Raised on the UI thread after connecting (identity known) and after disconnecting.</summary>
    public event EventHandler? ConnectionChanged;

    // ---------- option lists ----------
    public ObservableCollection<SerialPortInfo> Ports { get; } = [];
    public IReadOnlyList<int> BaudRates { get; } = SerialConnectionSettings.StandardBaudRates;
    public IReadOnlyList<int> DataBitsOptions { get; } = [5, 6, 7, 8];

    public IReadOnlyList<Option<Parity>> ParityOptions { get; } =
    [
        Option<Parity>.Localized(Parity.None, "Parity.None"),
        Option<Parity>.Localized(Parity.Even, "Parity.Even"),
        Option<Parity>.Localized(Parity.Odd, "Parity.Odd"),
        Option<Parity>.Localized(Parity.Mark, "Parity.Mark"),
        Option<Parity>.Localized(Parity.Space, "Parity.Space"),
    ];

    public IReadOnlyList<Option<StopBits>> StopBitsOptions { get; } =
    [
        Option<StopBits>.Localized(StopBits.One, "Stop.One"),
        Option<StopBits>.Localized(StopBits.OnePointFive, "Stop.OneHalf"),
        Option<StopBits>.Localized(StopBits.Two, "Stop.Two"),
    ];

    public IReadOnlyList<Option<Handshake>> HandshakeOptions { get; } =
    [
        Option<Handshake>.Localized(Handshake.None, "Hs.None"),
        Option<Handshake>.Localized(Handshake.RequestToSend, "Hs.Rts"),
        Option<Handshake>.Localized(Handshake.XOnXOff, "Hs.Xon"),
        Option<Handshake>.Localized(Handshake.RequestToSendXOnXOff, "Hs.Both"),
    ];

    // ---------- parameters ----------
    private string? _preferredPortName;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusDetails))]
    private SerialPortInfo? _selectedPort;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusDetails))]
    private int _baudRate;
    [ObservableProperty] private int _dataBits;
    [ObservableProperty] private Option<Parity> _selectedParity;
    [ObservableProperty] private Option<StopBits> _selectedStopBits;
    [ObservableProperty] private Option<Handshake> _selectedHandshake;
    [ObservableProperty] private bool _dtrEnable;
    [ObservableProperty] private bool _rtsEnable;
    // nullable: the input field may be temporarily empty while typing
    [ObservableProperty] private int? _readTimeoutMs;
    [ObservableProperty] private int? _commandDelayMs;

    // ---------- state ----------
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditSettings), nameof(ConnectButtonText), nameof(StatusText), nameof(StatusDetails))]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(IdentifyCommand), nameof(ScanCommand))]
    private bool _isConnected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditSettings))]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(IdentifyCommand), nameof(ScanCommand), nameof(RefreshPortsCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private string? _deviceIdentity;

    [ObservableProperty] private string? _busyText;

    public bool CanEditSettings => !IsConnected && !IsBusy;
    public string ConnectButtonText => Loc.T(IsConnected ? "Conn.Disconnect" : "Conn.Connect");

    public string StatusText => IsConnected
        ? (DeviceIdentity ?? Loc.T("Conn.NoResponse"))
        : Loc.T(SelectedPort is null ? "Conn.DisconnectedSelectPort" : "Conn.Disconnected");

    public string StatusDetails => IsConnected
        ? Transport.Settings.ToString()
        : SelectedPort is null ? "" : $"{SelectedPort.PortName} {BaudRate} bd";

    private static readonly SerialConnectionSettings Defaults = new();

    public SerialConnectionSettings BuildSettings() => new()
    {
        PortName = SelectedPort?.PortName ?? _preferredPortName,
        BaudRate = BaudRate,
        DataBits = DataBits,
        Parity = SelectedParity.Value,
        StopBits = SelectedStopBits.Value,
        Handshake = SelectedHandshake.Value,
        DtrEnable = DtrEnable,
        RtsEnable = RtsEnable,
        ReadTimeoutMs = Math.Clamp(ReadTimeoutMs ?? Defaults.ReadTimeoutMs, 50, 10_000),
        CommandDelayMs = Math.Clamp(CommandDelayMs ?? Defaults.CommandDelayMs, 0, 2_000),
    };

    partial void OnSelectedPortChanged(SerialPortInfo? value)
    {
        if (value is not null) _preferredPortName = value.PortName;
    }

    /// <summary>Port typed by hand (e.g. /dev/pts/3 of the simulator, or a port the enumerator missed).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddManualPortCommand))]
    private string? _manualPortName;

    private bool CanAddManualPort() => !string.IsNullOrWhiteSpace(ManualPortName);

    [RelayCommand(CanExecute = nameof(CanAddManualPort))]
    private void AddManualPort()
    {
        var name = ManualPortName!.Trim();
        var existing = Ports.FirstOrDefault(p => p.PortName == name);
        if (existing is null)
        {
            existing = new SerialPortInfo(name, Loc.T("Conn.ManualPort"));
            _manualPorts.Add(name);
            Ports.Add(existing);
        }
        SelectedPort = existing;
        ManualPortName = null;
    }

    // ---------- commands ----------
    private bool CanRefreshPorts() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRefreshPorts))]
    private void RefreshPorts() => RefreshPorts(quiet: false);

    private void RefreshPorts(bool quiet)
    {
        var current = SerialPortEnumerator.GetPorts().ToList();
        current.AddRange(Ports.Where(p => _manualPorts.Contains(p.PortName) && current.All(c => c.PortName != p.PortName)));
        var changed = current.Count != Ports.Count || current.Where((p, i) => !p.Equals(Ports[i])).Any();
        if (!changed) return;

        var keep = SelectedPort?.PortName ?? _preferredPortName;
        Ports.Clear();
        foreach (var p in current) Ports.Add(p);

        SelectedPort = Ports.FirstOrDefault(p => p.PortName == keep)
                       ?? (keep is null ? Ports.FirstOrDefault() : null);
        if (keep is not null && SelectedPort is null) _preferredPortName = keep; // remember until it reappears

        if (!quiet || changed)
            _log(LogKind.Info, Ports.Count == 0
                ? Loc.T("Log.NoPorts")
                : Loc.F("Log.Ports", string.Join(", ", Ports.Select(p => p.PortName))));
    }

    /// <summary>Shows an error message box (title, message); set by the main window.</summary>
    public Func<string, string, Task>? ShowErrorDialog { get; set; }

    private async Task ReportConnectFailedAsync(string message)
    {
        if (ShowErrorDialog is null) return;
        try { await ShowErrorDialog(Loc.T("Conn.FailedTitle"), message); }
        catch (Exception ex) { _log(LogKind.Error, Loc.F("Err.Unexpected", ex.Message)); }
    }

    private bool CanConnect() => !IsBusy && (IsConnected || SelectedPort is not null);

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        if (IsConnected)
        {
            Disconnect();
            return;
        }

        var settings = BuildSettings();
        IsBusy = true;
        string? failure = null;
        try
        {
            await Task.Run(() => Transport.Open(settings));
            _log(LogKind.Info, Loc.F("Log.PortOpened", settings));

            // Only a device that answers *IDN? counts as connected: any serial port (a modem,
            // an audio interface's MIDI/UART, a different instrument) can be opened.
            var idn = await IdentifyWithRetryAsync();
            if (idn is null)
            {
                Transport.Close();
                failure = Loc.F("Log.NoIdn", settings.PortName);
                _log(LogKind.Error, failure);
            }
            else
            {
                DeviceIdentity = idn;
                IsConnected = true;
                _log(LogKind.Info, Loc.F("Log.Device", idn));
                if (!KoradDetector.LooksLikeKorad(idn))
                    _log(LogKind.Info, Loc.T("Log.UnknownDevice"));

                ConnectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex)
        {
            Transport.Close();
            IsConnected = false;
            failure = Loc.F("Log.OpenFailed", settings.PortName, Loc.Error(ex));
            _log(LogKind.Error, failure);
            if (ex is UnauthorizedAccessException)
            {
                var hint = OperatingSystem.IsLinux() ? Loc.T("Log.HintLinux") : Loc.T("Log.HintOther");
                _log(LogKind.Info, hint);
                failure += "\n\n" + hint;
            }
        }
        finally
        {
            IsBusy = false;
            BusyText = null;
        }
        if (failure is not null) await ReportConnectFailedAsync(failure);
    }

    /// <summary>Returns the *IDN? reply, or null when the device stays silent or answers with garbage.
    /// Asked twice: the first command after opening the port is occasionally lost.</summary>
    private async Task<string?> IdentifyWithRetryAsync()
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                var idn = (await PowerSupply.GetIdentityAsync()).Trim();
                if (idn.Length >= 3 && idn.All(c => c >= ' ' && c < (char)127)) return idn;
            }
            catch (TimeoutException) { }
            catch (InvalidDataException) { }
        }
        return null;
    }

    public void Disconnect()
    {
        if (!IsConnected) return;
        Transport.Close();
        IsConnected = false;
        DeviceIdentity = null;
        _log(LogKind.Info, Loc.T("Log.Disconnected"));
        ConnectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private bool CanIdentify() => IsConnected && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanIdentify))]
    private async Task IdentifyAsync()
    {
        try
        {
            DeviceIdentity = await PowerSupply.GetIdentityAsync();
            var status = await PowerSupply.GetStatusAsync();
            _log(LogKind.Info, Loc.F("Log.Status", status));
        }
        catch (Exception ex)
        {
            _log(LogKind.Error, Loc.Error(ex));
        }
    }

    private bool CanScan() => !IsConnected && !IsBusy;

    /// <summary>Probes all ports with *IDN? (at the selected baud rate, then the other standard ones).</summary>
    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task ScanAsync()
    {
        RefreshPorts(quiet: true);
        if (Ports.Count == 0)
        {
            _log(LogKind.Error, Loc.T("Log.NoPortsToScan"));
            return;
        }

        IsBusy = true;
        _scanCts = new CancellationTokenSource();
        try
        {
            var rates = new[] { BaudRate }.Concat(BaudRates.Where(b => b != BaudRate).OrderByDescending(b => b == 9600)).ToArray();
            var template = BuildSettings();
            template.ReadTimeoutMs = Math.Min(template.ReadTimeoutMs, 300);
            var progress = new Progress<string>(s => BusyText = Loc.F("Conn.Searching", s));
            _log(LogKind.Info, Loc.T("Log.Searching"));

            var found = await KoradDetector.ScanAsync(Ports.ToList(), template, rates, progress, _scanCts.Token);
            if (found.Count == 0)
            {
                _log(LogKind.Error, Loc.T("Log.NotFound"));
                return;
            }

            foreach (var d in found)
                _log(LogKind.Info, Loc.F("Log.Found", d.Identity, d.Port.PortName, d.BaudRate));

            var first = found[0];
            SelectedPort = Ports.FirstOrDefault(p => p.PortName == first.Port.PortName);
            BaudRate = first.BaudRate;
        }
        catch (OperationCanceledException)
        {
            _log(LogKind.Info, Loc.T("Log.ScanCancelled"));
        }
        catch (Exception ex)
        {
            _log(LogKind.Error, Loc.Error(ex));
        }
        finally
        {
            _scanCts.Dispose();
            _scanCts = null;
            IsBusy = false;
            BusyText = null;
        }
    }

    [RelayCommand]
    private void CancelScan() => _scanCts?.Cancel();

    [RelayCommand]
    private void RestoreDefaults()
    {
        var d = new SerialConnectionSettings { PortName = SelectedPort?.PortName ?? _preferredPortName };
        ApplySettings(d);
    }

    /// <summary>Loads parameters into the editor (startup, "restore defaults", cancel in the settings window).</summary>
    public void ApplySettings(SerialConnectionSettings s)
    {
        BaudRate = s.BaudRate;
        DataBits = s.DataBits;
        SelectedParity = ParityOptions.FirstOrDefault(o => o.Value == s.Parity) ?? ParityOptions[0];
        SelectedStopBits = StopBitsOptions.FirstOrDefault(o => o.Value == s.StopBits) ?? StopBitsOptions[0];
        SelectedHandshake = HandshakeOptions.FirstOrDefault(o => o.Value == s.Handshake) ?? HandshakeOptions[0];
        DtrEnable = s.DtrEnable;
        RtsEnable = s.RtsEnable;
        ReadTimeoutMs = s.ReadTimeoutMs;
        CommandDelayMs = s.CommandDelayMs;
        _preferredPortName = s.PortName;
        var port = Ports.FirstOrDefault(p => p.PortName == s.PortName);
        if (port is not null) SelectedPort = port;
    }

    /// <summary>The device disappeared or the port failed (e.g. power supply switched off): disconnect cleanly.</summary>
    private void OnConnectionLost(object? sender, Exception ex) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (!IsConnected) return;
            _log(LogKind.Error, Loc.F("Log.PortLost", Loc.Error(ex)));
            Disconnect();
        });

    private void OnTraffic(object? sender, TrafficEvent e) =>
        Dispatcher.UIThread.Post(() => _log(e.Direction == TrafficDirection.Tx ? LogKind.Tx : LogKind.Rx, FormatTraffic(e), e.IsBackground));

    private static string FormatTraffic(TrafficEvent e)
    {
        // STATUS? reply is a binary byte – show hex for non-printable data.
        var printable = e.Data.All(b => b is >= 0x20 and < 0x7F);
        return printable ? e.Text : $"{e.Text}  [{Convert.ToHexString(e.Data)}]";
    }

    public void Dispose()
    {
        _portWatcher.Stop();
        _scanCts?.Cancel();
        Transport.Traffic -= OnTraffic;
        Transport.ConnectionLost -= OnConnectionLost;
        Transport.Dispose();
    }
}

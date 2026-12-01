using System.ComponentModel;
using System.Globalization;
using System.Windows.Threading;
using ArgeusBTC.Core.Engine;
using ArgeusBTC.Core.Economics;
using ArgeusBTC.Core.Formatting;
using ArgeusBTC.Core.Safety;
using ArgeusBTC.Desktop.Mvvm;
using ArgeusBTC.Desktop.Services;

namespace ArgeusBTC.Desktop.ViewModels;

public sealed class DashboardViewModel : ObservableObject, IDisposable
{
    private const int HistoryLength = 90;
    private const double SimulatedShareDifficulty = 0.005;
    private const string StaleTemperatureStatus = "El sensor dejó de actualizar; revisá HWiNFO o las zonas térmicas de Windows.";

    private readonly AppState _app;
    private readonly DispatcherTimer _timer;
    private readonly Func<TemperatureObservation> _readTemperature;
    private readonly Random _rng = new(7730);
    private readonly List<double> _rate = [];
    private readonly List<double> _temp = [];

    private DateTime _lastTick;
    private long _tickCount;
    private bool _consent;
    private bool _running;
    private DateTime _startedAt;
    private double _hashrate;
    private double? _temperature;
    private TemperatureObservation _temperatureObservation = new(null, "Esperando lectura del sensor.");
    private bool _temperaturePolling;
    private bool _disposed;
    private ulong _hashes;
    private ulong _candidates;
    private ulong _submitted;
    private ulong _accepted;
    private ulong _rejected;
    private IReadOnlyList<GateCheck> _gates = [];

    public DashboardViewModel(AppState app) : this(app, app.TemperatureMonitor.Read)
    {
    }

    internal DashboardViewModel(AppState app, Func<TemperatureObservation> readTemperature)
    {
        _app = app;
        _readTemperature = readTemperature;
        _app.PropertyChanged += OnAppChanged;
        StartCommand = new RelayCommand(Start, () => CanStart && !_running);
        StopCommand = new RelayCommand(Stop, () => _running);
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, async (_, _) => await TickAsync(), Dispatcher.CurrentDispatcher);
        _timer.Start();
        RefreshGates();
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        _app.PropertyChanged -= OnAppChanged;
        _app.TemperatureMonitor.Dispose();
    }

    public AppState App => _app;

    public RelayCommand StartCommand { get; }

    public RelayCommand StopCommand { get; }

    public bool Consent
    {
        get => _consent;
        set
        {
            if (Set(ref _consent, value))
            {
                RefreshGates();
            }
        }
    }

    public bool IsRunning
    {
        get => _running;
        private set
        {
            if (Set(ref _running, value))
            {
                OnPropertyChanged(nameof(SessionLabel));
            }
        }
    }

    public string SessionLabel => (_running, _app.IsDemo) switch
    {
        (true, true) => "SESIÓN SIMULADA",
        (true, false) => "MINANDO",
        _ => "DETENIDA",
    };

    public double Hashrate
    {
        get => _hashrate;
        private set
        {
            if (Set(ref _hashrate, value))
            {
                OnPropertyChanged(nameof(HashrateValue));
                OnPropertyChanged(nameof(HashrateUnit));
                OnPropertyChanged(nameof(GapText));
                OnPropertyChanged(nameof(ProgressText));
            }
        }
    }

    public string HashrateValue => _hashrate > 0 ? HashrateFormatter.Split(_hashrate, CultureInfo.GetCultureInfo("es-AR")).Value : "0";

    public string HashrateUnit => _hashrate > 0 ? HashrateFormatter.Split(_hashrate).Unit : "H/s";

    public string GapText => HashrateFormatter.GapFactor(_hashrate) is { } gap
        ? $"×{gap.ToString("N0", CultureInfo.GetCultureInfo("es-AR"))}"
        : "—";

    public string ProgressText =>
        $"{HashrateFormatter.LogProgressToTarget(_hashrate) * 100:0.0} % de la escala log";

    public IReadOnlyList<double> RateHistory => [.. _rate];

    public IReadOnlyList<double> TempHistory => [.. _temp];

    public double? Temperature
    {
        get => _temperature;
        private set
        {
            if (Set(ref _temperature, value))
            {
                OnPropertyChanged(nameof(TemperatureText));
            }
        }
    }

    public string TemperatureText => _temperature is { } t ? t.ToString("0.0", CultureInfo.GetCultureInfo("es-AR")) : "—";

    public string TemperatureSource => _app.IsDemo
        ? "Lectura simulada"
        : _temperatureObservation.Reading?.Source ?? "Sin lectura de temperatura";

    public string TemperatureStatus => _app.IsDemo
        ? "Solo vista previa; no es una medición."
        : _temperatureObservation.Status;

    public string Hashes => Format(_hashes);

    public string Candidates => Format(_candidates);

    public string Submitted => Format(_submitted);

    public string Accepted => Format(_accepted);

    public string Rejected => Format(_rejected);

    public string Elapsed => _running ? (DateTime.Now - _startedAt).ToString(@"hh\:mm\:ss") : "00:00:00";

    public string PoolState => _app.IsDemo && _running ? "Autorizado (simulado)" : "Desconectado";

    public string ProfileSummary =>
        $"{_app.Workers} workers · tope CPU {_app.CpuCap} % · kernel {KernelName(_app.Kernel)}";

    public IReadOnlyList<GateCheck> Gates
    {
        get => _gates;
        private set => Set(ref _gates, value);
    }

    public bool CanStart => SafetyGateEvaluator.CanStart(_gates);

    public string StartHint
    {
        get
        {
            if (_running)
            {
                return _app.IsDemo ? "Sesión simulada en curso. Detener es inmediato." : "Sesión en curso.";
            }

            var blocking = _gates.Where(g => g.Status != GateStatus.Pass).Select(g => g.Title).ToList();
            return blocking.Count == 0
                ? "Todas las compuertas de seguridad están en verde."
                : $"Bloqueado por: {string.Join(", ", blocking)}.";
        }
    }

    public static string KernelName(KernelKind kind) => kind switch
    {
        KernelKind.Scalar => "escalar",
        KernelKind.Midstate => "midstate",
        KernelKind.Avx2 => "AVX2",
        KernelKind.ShaNi => "SHA-NI",
        _ => kind.ToString(),
    };

    private static string Format(ulong n) => n.ToString("N0", CultureInfo.GetCultureInfo("es-AR"));

    private void OnAppChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppState.IsDemo))
        {
            if (_running)
            {
                Stop();
            }

            OnPropertyChanged(nameof(TemperatureSource));
            OnPropertyChanged(nameof(TemperatureStatus));
            OnPropertyChanged(nameof(SessionLabel));
            ResetReadouts();
        }

        OnPropertyChanged(nameof(ProfileSummary));
        RefreshGates();
    }

    private void Start()
    {
        if (!_app.IsDemo)
        {
            // Real sessions are wired in phase 2; the preview engine always refuses.
            _app.Log("ERROR", "Motor", _app.Engine.Capabilities.Status);
            return;
        }

        _startedAt = DateTime.Now;
        _lastTick = DateTime.Now;
        _app.NewLedger();
        IsRunning = true;
        _app.Log("AVISO", "Sesión", $"Sesión simulada iniciada · {ProfileSummary}.");
        var a = _app.Assumptions;
        _app.Term("calc", $"supuestos · D = {a.NetworkDifficulty.ToString("N0", Fmt.Es)} · subsidio {a.BlockSubsidyBtc.ToString("0.###", Fmt.Es)} BTC · BTC = {Fmt.Usd(a.BtcPriceUsd)}", "dim");
        _app.Term("calc", $"energía · {a.PowerWatts.ToString("0.#", Fmt.Es)} W supuestos · {a.EnergyLabel}{(a.CountEnergyCost ? string.Empty : " · costo NO contado")}", a.CountEnergyCost ? "dim" : "amber");
        _app.Term("calc", "E[sat] = hashes ÷ (D × 2³²) × subsidio × 10⁸ · costo = W × s ÷ 3,6e6 × US$/kWh", "dim");
        RaiseCounters();
        RefreshGates();
    }

    private void Stop()
    {
        if (!_running)
        {
            return;
        }

        IsRunning = false;
        Hashrate = 0;
        var l = _app.Ledger;
        if (_app.IsDemo && l.Seconds > 0)
        {
            _app.Sessions.Insert(0, new SessionRecord(_startedAt, DateTime.Now - _startedAt, l.Hashes, l.AcceptedShares,
                l.ExpectedSats, l.ShareSats, l.GrossUsd, l.EnergyCostUsd, true, l.UncountedKwh == 0));
            _app.Term("total", $"sesión cerrada · {Fmt.Count(l.Hashes)} hashes · {Fmt.Sats(l.ExpectedSats)} esperados · neto {Fmt.Usd(l.NetUsd)}", l.NetUsd < 0 ? "fail" : "pass");
        }

        _app.Log("INFO", "Sesión", _app.IsDemo ? "Sesión simulada detenida." : "Sesión detenida.");
        _app.RaiseLedgerChanged();
        RaiseCounters();
        RefreshGates();
    }

    private void ResetReadouts()
    {
        _rate.Clear();
        _temp.Clear();
        _hashes = _candidates = _submitted = _accepted = _rejected = 0;
        Hashrate = 0;
        Temperature = null;
        _temperatureObservation = new(null, "Esperando lectura del sensor.");
        OnPropertyChanged(nameof(TemperatureSource));
        OnPropertyChanged(nameof(TemperatureStatus));
        OnPropertyChanged(nameof(RateHistory));
        OnPropertyChanged(nameof(TempHistory));
        RaiseCounters();
    }

    private async Task TickAsync()
    {
        if (_app.IsDemo)
        {
            SimulateTick();
        }
        else
        {
            if (_temperatureObservation.Reading is { } current &&
                !HwinfoTemperatureMonitor.IsFresh(current.Timestamp, DateTimeOffset.UtcNow))
            {
                ApplyTemperature(new(null, StaleTemperatureStatus));
            }
        }

        RefreshGates();
        OnPropertyChanged(nameof(Elapsed));
        if (!_app.IsDemo)
        {
            await UpdateTemperatureAsync();
        }
    }

    internal async Task UpdateTemperatureAsync()
    {
        if (_disposed || _temperaturePolling || _app.IsDemo)
        {
            return;
        }

        _temperaturePolling = true;
        try
        {
            var observation = await Task.Run(_readTemperature);
            if (!_disposed && !_app.IsDemo)
            {
                ApplyTemperature(observation);
            }
        }
        catch (ObjectDisposedException) when (_disposed)
        {
        }
        finally
        {
            _temperaturePolling = false;
        }
    }

    private void ApplyTemperature(TemperatureObservation observation)
    {
        if (observation.Reading is { } reading &&
            !HwinfoTemperatureMonitor.IsFresh(reading.Timestamp, DateTimeOffset.UtcNow))
        {
            observation = new(null, StaleTemperatureStatus);
        }

        _temperatureObservation = observation;
        Temperature = observation.Reading?.Celsius;
        if (observation.Reading is { } current)
        {
            Push(_temp, current.Celsius);
        }
        else
        {
            _temp.Clear();
        }

        OnPropertyChanged(nameof(TemperatureSource));
        OnPropertyChanged(nameof(TemperatureStatus));
        OnPropertyChanged(nameof(TempHistory));
    }

    private void SimulateTick()
    {
        var idle = 46 + _rng.NextDouble() * 2;
        var load = 58 + _app.Workers * 1.6 + _app.CpuCap * 0.12 + _rng.NextDouble() * 1.8;
        var previous = _temperature ?? idle;
        var temperature = previous + ((_running ? load : idle) - previous) * 0.18;
        Temperature = Math.Round(temperature, 1);
        Push(_temp, temperature);

        if (_running)
        {
            var now = DateTime.Now;
            var seconds = Math.Clamp((now - _lastTick).TotalSeconds, 0, 5);
            _lastTick = now;

            // Illustrative figures only; not a performance claim.
            var rate = 3.1e6 * _app.Workers * (_app.CpuCap / 20.0) * (0.96 + _rng.NextDouble() * 0.08);
            Hashrate = rate;
            Push(_rate, rate);
            var hashes = rate * seconds;
            _hashes += (ulong)hashes;

            var a = _app.Assumptions;
            var l = _app.Ledger;
            var tick = l.Record(seconds, hashes, a);
            _app.Term("hash", $"{HashrateFormatter.Format(rate, Fmt.Es)} · +{Fmt.Count(hashes)} hashes en {seconds.ToString("0.000", Fmt.Es)} s · Σ {Fmt.Count(l.Hashes)}", "sim");
            _app.Term("calc", $"E[sat] +{Fmt.Sig(tick.ExpectedSats)} · Σ {Fmt.Sats(l.ExpectedSats)} · bruto Σ {Fmt.Usd(l.GrossUsd)}", "text");
            _app.Term("kwh", a.CountEnergyCost
                ? $"+{Fmt.Sig(tick.EnergyKwh * 1000)} Wh · costo +{Fmt.Usd(tick.EnergyCostUsd)} · Σ {Fmt.Usd(l.EnergyCostUsd)} · neto {Fmt.Usd(l.NetUsd)}"
                : $"+{Fmt.Sig(tick.EnergyKwh * 1000)} Wh · costo no contado · neto {Fmt.Usd(l.NetUsd)} (solo bruto)", l.NetUsd < 0 ? "fail" : "pass");

            if (_rng.NextDouble() < 0.18)
            {
                _candidates++;
                _submitted++;
                var accepted = _rng.NextDouble() < 0.94;
                if (accepted) _accepted++; else _rejected++;
                var credited = l.RecordShare(accepted, SimulatedShareDifficulty, a);
                _app.Term("share", accepted
                    ? $"#{_submitted} candidato → enviado → ACEPTADO · diff {SimulatedShareDifficulty.ToString("0.###", Fmt.Es)} · +{Fmt.Sats(credited)} (PPS equiv.)"
                    : $"#{_submitted} candidato → enviado → RECHAZADO (stale) · sin crédito", accepted ? "pass" : "fail");
            }

            if (++_tickCount % 10 == 0)
            {
                _app.Term("total", $"{TimeSpan.FromSeconds(l.Seconds):hh\\:mm\\:ss} · {Fmt.Sats(l.ExpectedSats)} esperados · {Fmt.Sats(l.ShareSats)} por shares · neto {Fmt.Usd(l.NetUsd)}", "amber");
            }

            _app.RaiseLedgerChanged();
            RaiseCounters();
        }
        else
        {
            Push(_rate, 0);
        }

        OnPropertyChanged(nameof(RateHistory));
        OnPropertyChanged(nameof(TempHistory));
    }

    private static void Push(List<double> list, double value)
    {
        list.Add(value);
        if (list.Count > HistoryLength)
        {
            list.RemoveAt(0);
        }
    }

    private void RaiseCounters()
    {
        OnPropertyChanged(nameof(Hashes));
        OnPropertyChanged(nameof(Candidates));
        OnPropertyChanged(nameof(Submitted));
        OnPropertyChanged(nameof(Accepted));
        OnPropertyChanged(nameof(Rejected));
        OnPropertyChanged(nameof(Elapsed));
        OnPropertyChanged(nameof(PoolState));
    }

    private void RefreshGates()
    {
        var now = DateTimeOffset.Now;
        var demo = _app.IsDemo;
        var snapshot = new SafetySnapshot(
            EngineAvailable: demo || _app.Engine.Capabilities.IsAvailable,
            SupervisorReady: demo,
            OnAcPower: demo ? true : _app.Power.IsOnAcPower(),
            CpuTemperature: demo && _temperature is { } t
                ? new TemperatureReading(t, now, "simulado")
                : _app.Temperature.TryRead(),
            UserConsent: _consent,
            Policy: _app.Policy,
            Now: now);

        Gates = SafetyGateEvaluator.Evaluate(snapshot);
        if (_running && !CanStart)
        {
            _app.Log("AVISO", "Seguridad", "Una compuerta dejó de cumplirse: sesión detenida.");
            Stop();
        }

        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(StartHint));
    }
}

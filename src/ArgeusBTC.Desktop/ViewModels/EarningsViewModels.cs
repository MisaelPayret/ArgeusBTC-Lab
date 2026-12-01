using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using ArgeusBTC.Core.Wallet;
using ArgeusBTC.Desktop.Mvvm;

namespace ArgeusBTC.Desktop.ViewModels;

public sealed class TerminalViewModel : ObservableObject
{
    private readonly AppState _app;
    private bool _follow = true;

    public TerminalViewModel(AppState app)
    {
        _app = app;
        _app.Terminal.CollectionChanged += (_, _) => OnPropertyChanged(nameof(LineCount));
        _app.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppState.IsDemo))
            {
                OnPropertyChanged(nameof(IsDemo));
            }
        };
        ClearCommand = new RelayCommand(() => _app.Terminal.Clear(), () => _app.Terminal.Count > 0);
        CopyCommand = new RelayCommand(() =>
        {
            Clipboard.SetText(string.Join(Environment.NewLine, _app.Terminal));
            _app.Term("sys", $"{_app.Terminal.Count - 1} líneas copiadas al portapapeles", "dim");
        }, () => _app.Terminal.Count > 0);
    }

    public IReadOnlyList<TerminalLine> Lines => _app.Terminal;

    public bool IsDemo => _app.IsDemo;

    public bool Follow { get => _follow; set => Set(ref _follow, value); }

    public string Prompt => $"argeus@{Environment.MachineName.ToLowerInvariant()}:~$";

    public string LineCount => $"{_app.Terminal.Count.ToString("N0", Fmt.Es)} / {AppState.TerminalCapacity.ToString("N0", Fmt.Es)} líneas";

    public RelayCommand ClearCommand { get; }

    public RelayCommand CopyCommand { get; }
}

public sealed record PipelineStage(int Number, string Title, string Value, string Detail, bool IsReal, bool IsAvailable);

public sealed record SessionRow(string Started, string Duration, string Hashes, string Shares, string Sats, string Net, bool IsNegative, string NetNote);

public sealed class EarningsViewModel : ObservableObject
{
    private readonly AppState _app;
    private readonly DashboardViewModel _dashboard;
    private string _addressInput = string.Empty;
    private AddressInfo? _candidate;
    private string _validation = "Pegá una dirección pública: bc1…, 1… o 3…";
    private bool? _isValid;

    public EarningsViewModel(AppState app, DashboardViewModel dashboard)
    {
        _app = app;
        _dashboard = dashboard;
        _app.LedgerChanged += (_, _) => Refresh();
        _app.Sessions.CollectionChanged += OnSessionsChanged;
        _app.PropertyChanged += OnAppChanged;
        _addressInput = _app.Payout?.Address ?? string.Empty;
        SaveCommand = new RelayCommand(() => _app.Payout = _candidate, () => _candidate is not null && _candidate != _app.Payout);
        RemoveCommand = new RelayCommand(() =>
        {
            _app.Payout = null;
            AddressInput = string.Empty;
        }, () => _app.Payout is not null);
        Validate();
    }

    public bool IsDemo => _app.IsDemo;

    public string ModeText => _app.IsDemo
        ? "SIMULADO · ilustrativo, no es dinero"
        : "SIN SESIONES REALES · el motor llega en la fase 2";

    // Current / last session
    public string SessionNet => Fmt.Usd(_app.Ledger.NetUsd);

    public bool IsNegative => _app.Ledger.NetUsd < 0;

    public string SessionSats => Fmt.Sig(_app.Ledger.ExpectedSats);

    public string SessionShareSats => Fmt.Sig(_app.Ledger.ShareSats);

    public string SessionGross => Fmt.Usd(_app.Ledger.GrossUsd);

    public string SessionEnergy => $"{Fmt.Sig(_app.Ledger.EnergyKwh * 1000)} Wh";

    public string SessionCost => _app.Ledger switch
    {
        { UncountedKwh: > 0 } l when l.UncountedKwh >= l.EnergyKwh => "no contado",
        { UncountedKwh: > 0 } l => $"{Fmt.Usd(l.EnergyCostUsd)}*",
        var l => Fmt.Usd(l.EnergyCostUsd),
    };

    public bool CountEnergy
    {
        get => _app.CountEnergyCost;
        set => _app.CountEnergyCost = value;
    }

    public string NetFormula => _app.CountEnergyCost ? "bruto − energía" : "solo bruto · luz no contada";

    public string SessionHashes => Fmt.Count(_app.Ledger.Hashes);

    public string SessionTime => TimeSpan.FromSeconds(_app.Ledger.Seconds).ToString(@"hh\:mm\:ss");

    public string SessionShares => $"{_app.Ledger.AcceptedShares.ToString("N0", Fmt.Es)} acept. · {_app.Ledger.RejectedShares.ToString("N0", Fmt.Es)} rech.";

    public string SessionState => _dashboard.IsRunning ? "EN CURSO" : _app.Ledger.Seconds > 0 ? "ÚLTIMA SESIÓN" : "SIN DATOS";

    // Accumulated
    public string TotalSats => Fmt.Sats(Totals().Sats);

    public string TotalNet => Fmt.Usd(Totals().Net);

    public bool TotalNegative => Totals().Net < 0;

    public string TotalTime => Totals().Time;

    public string AssumptionsText
    {
        get
        {
            var a = _app.Assumptions;
            return $"D {a.NetworkDifficulty.ToString("N0", Fmt.Es)} · BTC {Fmt.Usd(a.BtcPriceUsd)} · {a.PowerWatts.ToString("0.#", Fmt.Es)} W · {a.EnergyLabel}{(a.CountEnergyCost ? string.Empty : " · costo de luz NO contado")}";
        }
    }

    public IReadOnlyList<PipelineStage> Pipeline =>
    [
        new(1, "Estimado", TotalSats, "Esperanza estadística de los hashes calculados. Lo que muestra la terminal.", false, true),
        new(2, "Acreditado por el pool", "—", "Saldo que el pool reconoce por shares aceptadas. Requiere la API del pool (fase 5).", false, false),
        new(3, "Pagado on-chain", "—", "Transacción del pool a tu dirección, con confirmaciones. Requiere seguimiento de la dirección (fase 6).", true, false),
        new(4, "En tu wallet", _app.Payout is null ? "sin dirección" : "—", _app.Payout is null
            ? "Configurá una dirección de cobro a la derecha."
            : $"Saldo observado de {BitcoinAddress.Abbreviate(_app.Payout.Address)} en modo solo lectura (fase 6).", true, false),
    ];

    public IReadOnlyList<SessionRow> SessionRows => _app.Sessions.Select(s => new SessionRow(
        s.Started.ToString("dd/MM HH:mm"),
        s.Duration.ToString(@"hh\:mm\:ss"),
        Fmt.Count(s.Hashes),
        s.AcceptedShares.ToString("N0", Fmt.Es),
        Fmt.Sig(s.ExpectedSats),
        Fmt.Usd(s.NetUsd) + (s.EnergyFullyCounted ? string.Empty : "*"),
        s.NetUsd < 0,
        s.EnergyFullyCounted ? "neto con costo de luz" : "* neto sin (todo) el costo de luz")).ToList();

    public bool HasSessions => _app.Sessions.Count > 0;

    // Wallet (watch-only)
    public string AddressInput
    {
        get => _addressInput;
        set
        {
            if (Set(ref _addressInput, value))
            {
                Validate();
            }
        }
    }

    public string Validation { get => _validation; private set => Set(ref _validation, value); }

    public bool? IsValid { get => _isValid; private set => Set(ref _isValid, value); }

    public bool HasPayout => _app.Payout is not null;

    public string PayoutAddress => _app.Payout?.Address ?? "—";

    public string PayoutKind => _app.Payout is { } p ? $"{p.KindLabel} · {p.NetworkLabel}" : string.Empty;

    public string PoolWorkerHint => _app.Payout is { } p
        ? $"{p.Address}.argeus"
        : "—";

    public string TrackerStatus => _app.PayoutTracker.Name;

    public RelayCommand SaveCommand { get; }

    public RelayCommand RemoveCommand { get; }

    private (double Sats, double Net, string Time) Totals()
    {
        double sats = 0, net = 0, seconds = 0;
        foreach (var s in _app.Sessions)
        {
            sats += s.ExpectedSats;
            net += s.NetUsd;
            seconds += s.Duration.TotalSeconds;
        }

        if (_dashboard.IsRunning)
        {
            sats += _app.Ledger.ExpectedSats;
            net += _app.Ledger.NetUsd;
            seconds += _app.Ledger.Seconds;
        }

        return (sats, net, TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss"));
    }

    private void Validate()
    {
        if (string.IsNullOrWhiteSpace(_addressInput))
        {
            _candidate = null;
            IsValid = null;
            Validation = "Pegá una dirección pública: bc1…, 1… o 3…";
        }
        else if (BitcoinAddress.TryParse(_addressInput, out var info, out var error))
        {
            _candidate = info;
            IsValid = true;
            Validation = info!.Network == BitcoinNetwork.Mainnet
                ? $"Válida · {info.KindLabel} · {info.NetworkLabel}"
                : $"Válida · {info.KindLabel} · {info.NetworkLabel} (no es la red principal: sirve solo para pruebas)";
        }
        else
        {
            _candidate = null;
            IsValid = false;
            Validation = error;
        }
    }

    private void OnSessionsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();

    private void OnAppChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppState.IsDemo):
                OnPropertyChanged(nameof(IsDemo));
                OnPropertyChanged(nameof(ModeText));
                Refresh();
                break;
            case nameof(AppState.Payout):
                foreach (var name in new[] { nameof(HasPayout), nameof(PayoutAddress), nameof(PayoutKind), nameof(PoolWorkerHint), nameof(Pipeline) })
                {
                    OnPropertyChanged(name);
                }

                break;
            case nameof(AppState.Assumptions):
                OnPropertyChanged(nameof(AssumptionsText));
                break;
            case nameof(AppState.CountEnergyCost):
                OnPropertyChanged(nameof(CountEnergy));
                OnPropertyChanged(nameof(NetFormula));
                Refresh();
                break;
        }
    }

    private void Refresh()
    {
        foreach (var name in new[]
                 {
                     nameof(SessionNet), nameof(IsNegative), nameof(SessionSats), nameof(SessionShareSats), nameof(SessionGross),
                     nameof(SessionEnergy), nameof(SessionCost), nameof(SessionHashes), nameof(SessionTime), nameof(SessionShares),
                     nameof(SessionState), nameof(TotalSats), nameof(TotalNet), nameof(TotalNegative), nameof(TotalTime),
                     nameof(Pipeline), nameof(SessionRows), nameof(HasSessions),
                 })
        {
            OnPropertyChanged(name);
        }
    }
}

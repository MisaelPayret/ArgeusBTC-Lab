using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using ArgeusBTC.Core.Economics;
using ArgeusBTC.Core.Engine;
using ArgeusBTC.Core.Formatting;
using ArgeusBTC.Core.Pool;
using ArgeusBTC.Desktop.Mvvm;

namespace ArgeusBTC.Desktop.ViewModels;

public sealed record StepItem(string Title, string Detail);

public sealed record NumberedStep(int Number, string Title, string Detail);

public sealed record KeyValueItem(string Key, string Value);

public sealed record TariffRow(string Code, string Schedule, string Price, string Hours, string Monthly, bool IsBest, bool IsCurrent);

public sealed class PoolViewModel : ObservableObject
{
    private readonly AppState _app;
    private string _url = string.Empty;
    private string _worker = string.Empty;
    private string _password = "x";
    private IReadOnlyList<string> _errors = [];
    private string? _endpointSummary;

    public PoolViewModel(AppState app)
    {
        _app = app;
        _app.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppState.IsDemo))
            {
                OnPropertyChanged(nameof(JobFields));
                OnPropertyChanged(nameof(StateLabel));
            }
        };
        SaveCommand = new RelayCommand(Save, () => IsValid);
        TestCommand = new RelayCommand(() => { }, () => false);
        Validate();
    }

    public RelayCommand SaveCommand { get; }

    public RelayCommand TestCommand { get; }

    public string Url
    {
        get => _url;
        set { if (Set(ref _url, value)) Validate(); }
    }

    public string Worker
    {
        get => _worker;
        set { if (Set(ref _worker, value)) Validate(); }
    }

    public string Password
    {
        get => _password;
        set => Set(ref _password, value);
    }

    public IReadOnlyList<string> Errors
    {
        get => _errors;
        private set => Set(ref _errors, value);
    }

    public bool IsValid => _errors.Count == 0;

    public string? EndpointSummary
    {
        get => _endpointSummary;
        private set => Set(ref _endpointSummary, value);
    }

    public string StateLabel => _app.IsDemo ? "AUTORIZADO · SIMULADO" : "DESCONECTADO";

    public IReadOnlyList<NumberedStep> Steps { get; } =
    [
        new(1, "Conexión TCP / TLS", "Abrir socket al host y puerto configurados"),
        new(2, "mining.subscribe", "Recibir extranonce1 y tamaño de extranonce2"),
        new(3, "mining.authorize", "Autenticar el worker ante el pool"),
        new(4, "mining.set_difficulty", "Fijar la dificultad de share para trabajos siguientes"),
        new(5, "mining.notify", "Recibir el trabajo: prevhash, coinbase, ramas merkle, nBits, nTime"),
    ];

    public IReadOnlyList<KeyValueItem> JobFields => _app.IsDemo
        ?
        [
            new("job_id", "6f1a (simulado)"),
            new("dificultad", "1 (simulado)"),
            new("extranonce1", "08000002"),
            new("extranonce2_size", "4"),
            new("nBits", "17025ced"),
            new("clean_jobs", "true"),
        ]
        :
        [
            new("job_id", "—"),
            new("dificultad", "—"),
            new("extranonce1", "—"),
            new("extranonce2_size", "—"),
            new("nBits", "—"),
            new("clean_jobs", "—"),
        ];

    private void Validate()
    {
        Errors = PoolSettingsValidator.Validate(new PoolSettings(_url, _worker, _password), out var endpoint);
        EndpointSummary = endpoint is null
            ? null
            : $"{endpoint.Host}:{endpoint.Port} · {(endpoint.UseTls ? "TLS" : "TCP sin cifrar")}";
        OnPropertyChanged(nameof(IsValid));
    }

    private void Save() =>
        _app.Log("INFO", "Pool", $"Configuración guardada en memoria ({EndpointSummary}). Persistencia cifrada con DPAPI en fase 2.");
}

public sealed record BenchmarkRow(string Kernel, string Workers, string Duration, string Rate, string MaxTemp, string Status);

public sealed record VectorTest(string Name, string Detail);

public sealed class LabViewModel : ObservableObject
{
    private readonly AppState _app;
    private string _duration = "60 s";

    public LabViewModel(AppState app)
    {
        _app = app;
        var hw = app.Hardware;
        Kernels = Choice<KernelKind>.Group(
        [
            (KernelKind.Scalar, "Escalar", "Referencia portable, base de corrección", true),
            (KernelKind.Midstate, "Midstate", "Reusa el primer bloque: 2 de 3 compresiones por nonce", true),
            (KernelKind.Avx2, "AVX2", hw.HasAvx2 ? "8 nonces por instrucción vectorial" : "No soportado por esta CPU", hw.HasAvx2),
            (KernelKind.ShaNi, "SHA-NI", hw.HasShaNi ? "Extensiones SHA de x86 en hardware" : "No soportado por esta CPU", hw.HasShaNi),
        ], app.Kernel, k => app.Kernel = k);
        Durations = Choice<string>.Group(["10 s", "60 s", "5 min", "60 min"], d => d, _duration, d => Duration = d);
        RunCommand = new RelayCommand(() => { }, () => false);
        _app.PropertyChanged += OnAppChanged;
    }

    public AppState App => _app;

    public IReadOnlyList<Choice<KernelKind>> Kernels { get; }

    public IReadOnlyList<Choice<string>> Durations { get; }

    public string Duration
    {
        get => _duration;
        set => Set(ref _duration, value);
    }

    public string SelectedKernelDetail => Kernels.FirstOrDefault(k => k.IsSelected)?.Detail ?? string.Empty;

    public RelayCommand RunCommand { get; }

    public IReadOnlyList<VectorTest> Vectors { get; } =
    [
        new("SHA-256 \"abc\"", "NIST FIPS 180-4, un bloque"),
        new("SHA-256 mensaje vacío", "Relleno de bloque completo"),
        new("Límites de relleno", "Mensajes de 55, 56 y 64 bytes"),
        new("SHA-256d bloque génesis", "Cabecera de 80 bytes, nonce 2083236893"),
        new("Midstate ≡ escalar", "Diferencial sobre nonces aleatorios"),
        new("Vectorial ≡ escalar", "AVX2 / SHA-NI contra referencia"),
    ];

    public IReadOnlyList<BenchmarkRow> Results => _app.IsDemo
        ?
        [
            new("Escalar", "2", "60 s", "3.04 MH/s", "61.2 °C", "SIMULADO"),
            new("Midstate", "2", "60 s", "4.38 MH/s", "61.8 °C", "SIMULADO"),
            new("SHA-NI", "2", "60 s", "6.71 MH/s", "62.4 °C", "SIMULADO"),
        ]
        : [];

    public bool HasResults => Results.Count > 0;

    private void OnAppChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppState.IsDemo))
        {
            OnPropertyChanged(nameof(Results));
            OnPropertyChanged(nameof(HasResults));
        }
        else if (e.PropertyName == nameof(AppState.Kernel))
        {
            OnPropertyChanged(nameof(SelectedKernelDetail));
        }
    }
}

public sealed record LockedRule(string Title, string Detail, bool Enabled);

public sealed class SafetyViewModel : ObservableObject
{
    public SafetyViewModel(AppState app)
    {
        App = app;
        ResetCommand = new RelayCommand(app.ResetToSafeDefaults);
    }

    public AppState App { get; }

    public RelayCommand ResetCommand { get; }

    public IReadOnlyList<LockedRule> Rules { get; } =
    [
        new("Requerir alimentación AC", "Con batería no se autoriza carga; al desconectar se detiene.", true),
        new("Detener al suspender", "Suspensión o hibernación detienen la sesión de inmediato.", true),
        new("Reanudación automática", "Nunca se reanuda sola tras desconexión o suspensión.", false),
        new("Iniciar con Windows", "Sin servicios ocultos ni autoarranque.", false),
        new("GPU integrada", "Comparte presupuesto térmico con la CPU; fuera del MVP.", false),
        new("Overclock / voltajes / MSR", "Nunca se modifica el hardware ni la BIOS.", false),
    ];

    public IReadOnlyList<StepItem> SensorCandidates { get; } =
    [
        new("Driver del fabricante (AMD)", "Requiere revisar licencia y permisos"),
        new("Biblioteca de monitoreo de hardware", "Driver en modo kernel: evaluar confianza y firma"),
        new("WMI / ACPI genérico", "No reporta CPU en este equipo: no se usará como sustituto"),
    ];
}

public sealed class EconomicsViewModel : ObservableObject
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-AR");

    private string _rate = "100";
    private string _unit = "MH/s";
    private string _difficulty = "134823837323273";
    private string _price = "60179.24";
    private string _watts = "15";
    private string _kwh = "0.10";
    private string _days = "30";
    private bool _useUte = true;
    private UteTariffKind _tariff = UteTariffKind.ResidencialSimple;
    private MiningSchedule _schedule = MiningSchedule.AllDay;
    private string _baseKwh = "250";
    private string _uyuPerUsd = "40.0";
    private bool _includeVat = true;
    private string? _error;
    private EconomicsResult? _result;
    private TariffQuote? _quote;
    private double _fx;
    private readonly AppState? _app;
    private bool _countEnergyLocal = true;

    public EconomicsViewModel(AppState? app = null)
    {
        _app = app;
        Units = Choice<string>.Group(["kH/s", "MH/s", "GH/s", "TH/s"], u => u, _unit, u => Unit = u);
        Sources = Choice<bool>.Group([(true, "Tarifa UTE", "", true), (false, "Manual USD/kWh", "", true)], _useUte, v => UseUte = v);
        Tariffs = Choice<UteTariffKind>.Group(
            UteTariffs.All.Select(t => (t.Kind, t.Code, $"{t.Name}: {t.Detail}", true)), _tariff, k => Tariff = k);
        Schedules = Choice<MiningSchedule>.Group(
            [
                (MiningSchedule.AllDay, "24/7", "", true),
                (MiningSchedule.AvoidPeak, "Pausar en punta", "", true),
                (MiningSchedule.ValleOnly, "Solo valle", "", true),
            ],
            _schedule, s => Schedule = s);
        PresetCommand = new RelayCommand(p =>
        {
            if (p is string s && s.Split(' ') is [var value, var unit])
            {
                Rate = value;
                foreach (var choice in Units)
                {
                    choice.IsSelected = choice.Value == unit;
                }
            }
        });
        if (_app is not null)
        {
            _app.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(AppState.CountEnergyCost))
                {
                    OnPropertyChanged(nameof(CountEnergy));
                    Recalculate();
                }
            };
        }

        Recalculate();
    }

    public RelayCommand PresetCommand { get; }

    public IReadOnlyList<Choice<string>> Units { get; }

    public string Rate { get => _rate; set { if (Set(ref _rate, value)) Recalculate(); } }

    public string Unit { get => _unit; set { if (Set(ref _unit, value)) Recalculate(); } }

    public string Difficulty { get => _difficulty; set { if (Set(ref _difficulty, value)) Recalculate(); } }

    public string Price { get => _price; set { if (Set(ref _price, value)) Recalculate(); } }

    public string Watts { get => _watts; set { if (Set(ref _watts, value)) Recalculate(); } }

    public string Kwh { get => _kwh; set { if (Set(ref _kwh, value)) Recalculate(); } }

    public string Days { get => _days; set { if (Set(ref _days, value)) Recalculate(); } }

    public IReadOnlyList<Choice<bool>> Sources { get; }

    public IReadOnlyList<Choice<UteTariffKind>> Tariffs { get; }

    public IReadOnlyList<Choice<MiningSchedule>> Schedules { get; }

    public bool UseUte { get => _useUte; set { if (Set(ref _useUte, value)) Recalculate(); } }

    public bool CountEnergy
    {
        get => _app?.CountEnergyCost ?? _countEnergyLocal;
        set
        {
            if (_app is not null)
            {
                _app.CountEnergyCost = value;
            }
            else if (Set(ref _countEnergyLocal, value))
            {
                Recalculate();
            }
        }
    }

    public string NetCaption => CountEnergy
        ? "Ingreso bruto esperado menos costo eléctrico del período"
        : "Ingreso bruto esperado · costo de la luz NO contado";

    public UteTariffKind Tariff { get => _tariff; set { if (Set(ref _tariff, value)) Recalculate(); } }

    public MiningSchedule Schedule { get => _schedule; set { if (Set(ref _schedule, value)) Recalculate(); } }

    public string BaseKwh { get => _baseKwh; set { if (Set(ref _baseKwh, value)) Recalculate(); } }

    public string UyuPerUsd { get => _uyuPerUsd; set { if (Set(ref _uyuPerUsd, value)) Recalculate(); } }

    public bool IncludeVat { get => _includeVat; set { if (Set(ref _includeVat, value)) Recalculate(); } }

    public bool IsTiered => !UteTariffs.Get(_tariff).IsTimeOfUse;

    public string TariffName => UteTariffs.Get(_tariff) is var t ? $"{t.Name} — {t.Detail}" : string.Empty;

    public string TariffSource => UteTariffs.Source + " · precios sin IVA; IVA 22 % opcional";

    public string TariffPrice => _quote is { } q ? $"$ {q.UyuPerKwh.ToString("N3", Es)} /kWh" : "—";

    public string TariffUsd => _quote is { } q && _fx > 0 ? $"≈ US$ {(q.UyuPerKwh / _fx).ToString("N4", Es)} /kWh" : "—";

    public string ActiveHours => _quote is { } q ? $"{(q.ActiveFraction * 24).ToString("N1", Es)} h/día" : "—";

    public string MonthlyUyu => _quote is { } q ? $"$ {q.MonthlyCostUyu.ToString("N0", Es)} /mes · {q.MonthlyKwh.ToString("N1", Es)} kWh" : "—";

    public string ScheduleNote => _quote is not { } q ? string.Empty : q.Schedule != _schedule
        ? $"{UteTariffs.Get(_tariff).Code} no tiene esa franja: se aplica «{ScheduleLabel(q.Schedule)}»."
        : q.Schedule == MiningSchedule.AllDay
            ? "Mina todo el día; en tarifas horarias paga la punta de lun–vie."
            : "Menos horas minando: baja el costo por kWh, pero también los hashes y el ingreso.";

    public IReadOnlyList<TariffRow> Comparison { get; private set; } = [];

    public string? Error { get => _error; private set => Set(ref _error, value); }

    public string Sats => _result is { } r ? r.ExpectedSatoshis.ToString(r.ExpectedSatoshis < 10 ? "N4" : "N2", Es) : "—";

    public string Gross => _result is { } r ? Usd(r.GrossUsd) : "—";

    public string EnergyCost => _result is not { } r ? "—" : CountEnergy ? Usd(r.EnergyCostUsd) : "no contado";

    public string Net => _result is { } r ? Usd(r.NetUsd) : "—";

    public bool IsNegative => _result is { NetUsd: < 0 };

    public string Energy => _result is { } r ? $"{r.EnergyKwh.ToString("N2", Es)} kWh" : "—";

    public string YearsPerBlock => _result is { } r
        ? Years(r.ExpectedYearsPerBlock)
        : "—";

    public string BreakEven => _result is not { } r ? "—" : !CountEnergy ? "no aplica sin costo de luz" : HashrateFormatter.Format(r.BreakEvenHashesPerSecond, Es);

    private static string Years(double y) => y switch
    {
        double.PositiveInfinity => "∞",
        >= 1e9 => $"{(y / 1e9).ToString("N1", Es)} mil mill. de años",
        >= 1e6 => $"{(y / 1e6).ToString("N1", Es)} mill. de años",
        >= 1000 => $"{y.ToString("N0", Es)} años",
        >= 1 => $"{y.ToString("N1", Es)} años",
        _ => $"{(y * 365.25).ToString("N1", Es)} días",
    };

    private static string Usd(double v) => (v < 0 ? "−US$ " : "US$ ") +
        Math.Abs(v).ToString(Math.Abs(v) < 0.01 ? "N6" : "N2", Es);

    private static string ScheduleLabel(MiningSchedule s) => s switch
    {
        MiningSchedule.AvoidPeak => "Pausar en punta",
        MiningSchedule.ValleOnly => "Solo valle",
        _ => "24/7",
    };

    private void Recalculate()
    {
        double multiplier = _unit switch { "kH/s" => 1e3, "MH/s" => 1e6, "GH/s" => 1e9, "TH/s" => 1e12, _ => 1 };
        _quote = null;
        Comparison = [];
        if (!TryParse(_rate, out var rate) || !TryParse(_difficulty, out var diff) || diff <= 0 ||
            !TryParse(_price, out var price) || !TryParse(_watts, out var watts) ||
            !TryParse(_kwh, out var kwh) || !TryParse(_days, out var days))
        {
            Error = "Revisá los valores: usá números positivos con punto decimal.";
            _result = null;
        }
        else if (_useUte && (!TryParse(_baseKwh, out _) || !TryParse(_uyuPerUsd, out var fx) || fx <= 0))
        {
            Error = "Revisá el consumo base del hogar y la cotización UYU/USD.";
            _result = null;
        }
        else
        {
            Error = null;
            var activeDays = days;
            if (_useUte)
            {
                TryParse(_baseKwh, out var baseKwh);
                TryParse(_uyuPerUsd, out _fx);
                _quote = UteTariffs.Quote(_tariff, _schedule, watts, baseKwh, _includeVat);
                kwh = _quote.UyuPerKwh / _fx;
                activeDays = days * _quote.ActiveFraction;
                var best = double.NaN;
                Comparison = UteTariffs.Compare(watts, baseKwh, _includeVat)
                    .Select(q =>
                    {
                        best = double.IsNaN(best) ? q.UyuPerKwh : best;
                        return new TariffRow(
                            UteTariffs.Get(q.Kind).Code,
                            ScheduleLabel(q.Schedule),
                            $"$ {q.UyuPerKwh.ToString("N3", Es)}",
                            $"{(q.ActiveFraction * 24).ToString("N1", Es)} h",
                            $"$ {q.MonthlyCostUyu.ToString("N0", Es)}",
                            q.UyuPerKwh == best,
                            q.Kind == _tariff && q.Schedule == _quote.Schedule);
                    })
                    .ToList();
            }

            _result = BitcoinEconomics.Estimate(new EconomicsInput(rate * multiplier, diff, 3.125, price, watts, CountEnergy ? kwh : 0, activeDays));
            if (_app is not null)
            {
                var label = _quote is { } q
                    ? $"UTE {UteTariffs.Get(_tariff).Code} {ScheduleLabel(q.Schedule)} · $ {q.UyuPerKwh.ToString("N3", Es)}/kWh{(_includeVat ? " c/IVA" : "")} ≈ US$ {kwh.ToString("N4", Es)}"
                    : $"manual US$ {kwh.ToString("N4", Es)}/kWh";
                _app.Assumptions = new EconomicsAssumptions(diff, 3.125, price, kwh, watts, label);
            }
        }

        foreach (var name in new[]
                 {
                     nameof(Sats), nameof(Gross), nameof(EnergyCost), nameof(Net), nameof(IsNegative), nameof(Energy),
                     nameof(YearsPerBlock), nameof(BreakEven), nameof(IsTiered), nameof(TariffName), nameof(TariffPrice), nameof(TariffUsd),
                     nameof(ActiveHours), nameof(MonthlyUyu), nameof(ScheduleNote), nameof(Comparison), nameof(NetCaption),
                 })
        {
            OnPropertyChanged(name);
        }
    }

    private static bool TryParse(string s, out double value) =>
        double.TryParse(s.Replace(",", string.Empty).Trim(), NumberStyles.Float, Inv, out value) && value >= 0 && double.IsFinite(value);
}

public sealed class LogViewModel : ObservableObject
{
    private readonly AppState _app;
    private string _filter = "TODOS";

    public LogViewModel(AppState app)
    {
        _app = app;
        _app.Entries.CollectionChanged += (_, _) => OnPropertyChanged(nameof(Visible));
        ClearCommand = new RelayCommand(() => _app.Entries.Clear(), () => _app.Entries.Count > 0);
        ExportCommand = new RelayCommand(() => { }, () => false);
        Filters = Choice<string>.Group(["TODOS", "INFO", "AVISO", "ERROR"], f => f, _filter, f => Filter = f);
    }

    public IReadOnlyList<Choice<string>> Filters { get; }

    public string Filter
    {
        get => _filter;
        set { if (Set(ref _filter, value)) OnPropertyChanged(nameof(Visible)); }
    }

    public IEnumerable<LogEntry> Visible => _filter == "TODOS" ? _app.Entries : _app.Entries.Where(e => e.Level == _filter);

    public RelayCommand ClearCommand { get; }

    public RelayCommand ExportCommand { get; }
}

public sealed class AboutViewModel
{
    public AboutViewModel(AppState app)
    {
        Hardware = app.Hardware;
    }

    public HardwareInfo Hardware { get; }

    public string Version => "0.1.0-preview";

    public IReadOnlyList<StepItem> Principles { get; } =
    [
        new("Hashes reales o nada", "Cada H/s mostrado será SHA-256d completo y verificado; nada de cifras infladas."),
        new("Cuatro contadores distintos", "Candidato ≠ share enviada ≠ share aceptada ≠ pago."),
        new("La seguridad bloquea, no sugiere", "Sin sensor válido, sin AC o sin consentimiento no hay carga."),
        new("La meta de 1 TH/s es una pregunta abierta", "Se medirá la brecha real; un resultado negativo también es un resultado."),
    ];

    public IReadOnlyList<StepItem> Phases { get; } =
    [
        new("Fase 1 · Interfaz", "Completa y navegable, sin motor. ← estás acá"),
        new("Fase 2 · Núcleo", "SHA-256d escalar con vectores NIST y bloque génesis."),
        new("Fase 3 · Supervisión", "Proceso worker, Job Object, heartbeat, sensor y AC."),
        new("Fase 4 · Línea base", "Benchmarks limitados y comparación con kernels conocidos."),
        new("Fase 5 · Pool", "Stratum V1 real, shares enviadas y aceptadas."),
    ];
}

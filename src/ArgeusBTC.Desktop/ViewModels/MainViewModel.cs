using ArgeusBTC.Desktop.Mvvm;

namespace ArgeusBTC.Desktop.ViewModels;

public sealed class NavItem : ObservableObject
{
    private readonly Action<NavItem> _activate;
    private bool _isSelected;

    public NavItem(string title, string glyph, string subtitle, object page, Action<NavItem> activate)
    {
        Title = title;
        Glyph = glyph;
        Subtitle = subtitle;
        Page = page;
        _activate = activate;
    }

    public string Title { get; }

    public string Glyph { get; }

    public string Subtitle { get; }

    public object Page { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (Set(ref _isSelected, value) && value)
            {
                _activate(this);
            }
        }
    }
}

public sealed class MainViewModel : ObservableObject
{
    private NavItem _current;

    public MainViewModel()
    {
        App = new AppState();
        Dashboard = new DashboardViewModel(App);

        Items =
        [
            new("Panel", "\uE80F", "Sesión, compuertas de seguridad y contadores", Dashboard, Activate),
            new("Terminal", "\uE756", "Cálculos en tiempo real: hashes, energía, shares y ganancia", new TerminalViewModel(App), Activate),
            new("Ganancias", "\uE8C7", "De la estimación al cobro, sesiones y wallet de solo lectura", new EarningsViewModel(App, Dashboard), Activate),
            new("Pool", "\uE774", "Conexión Stratum V1 y trabajo actual", new PoolViewModel(App), Activate),
            new("Laboratorio", "\uEC4A", "Kernels SHA-256d, vectores y benchmarks", new LabViewModel(App), Activate),
            new("Seguridad", "\uEA18", "Límites de CPU, política térmica y reglas fijas", new SafetyViewModel(App), Activate),
            new("Economía", "\uE8EF", "Estimación estadística con datos editables", new EconomicsViewModel(App), Activate),
            new("Registro", "\uE81C", "Eventos de la aplicación", new LogViewModel(App), Activate),
            new("Acerca", "\uE946", "Principios, fases y equipo detectado", new AboutViewModel(App), Activate),
        ];

        _current = Items[0];
        _current.IsSelected = true;
        App.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppState.IsDemo))
            {
                OnPropertyChanged(nameof(ModeLabel));
            }
        };
    }

    public AppState App { get; }

    public DashboardViewModel Dashboard { get; }

    public IReadOnlyList<NavItem> Items { get; }

    public NavItem Current
    {
        get => _current;
        private set => Set(ref _current, value);
    }

    public string ModeLabel => App.IsDemo ? "DATOS SIMULADOS" : "VISTA PREVIA · MOTOR NO IMPLEMENTADO";

    private void Activate(NavItem item)
    {
        foreach (var other in Items ?? [])
        {
            if (!ReferenceEquals(other, item))
            {
                other.IsSelected = false;
            }
        }

        Current = item;
    }
}

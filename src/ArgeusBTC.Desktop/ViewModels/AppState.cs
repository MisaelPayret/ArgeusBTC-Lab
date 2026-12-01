using System.Collections.ObjectModel;
using System.Runtime.Intrinsics.X86;
using ArgeusBTC.Core.Economics;
using ArgeusBTC.Core.Engine;
using ArgeusBTC.Core.Safety;
using ArgeusBTC.Core.Wallet;
using ArgeusBTC.Desktop.Mvvm;
using ArgeusBTC.Desktop.Services;
using Microsoft.Win32;

namespace ArgeusBTC.Desktop.ViewModels;

public sealed record LogEntry(DateTime Time, string Level, string Source, string Message)
{
    public string TimeText => Time.ToString("HH:mm:ss");
}

/// <summary>One line of the live terminal. Tone: dim, text, amber, pass, fail, sim.</summary>
public sealed record TerminalLine(DateTime Time, string Tag, string Text, string Tone)
{
    public string TimeText => Time.ToString("HH:mm:ss.fff");

    public override string ToString() => $"{TimeText} [{Tag}] {Text}";
}

public sealed record SessionRecord(
    DateTime Started,
    TimeSpan Duration,
    double Hashes,
    long AcceptedShares,
    double ExpectedSats,
    double ShareSats,
    double GrossUsd,
    double EnergyCostUsd,
    bool IsSimulated,
    bool EnergyFullyCounted = true)
{
    public double NetUsd => GrossUsd - EnergyCostUsd;
}

public sealed record HardwareInfo(string CpuName, int LogicalProcessors, bool HasAvx2, bool HasShaNi)
{
    public static HardwareInfo Detect()
    {
        var name = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
            "ProcessorNameString", null) as string;

        var sha = false;
        if (X86Base.IsSupported)
        {
            var (_, ebx, _, _) = X86Base.CpuId(7, 0);
            sha = (ebx & (1 << 29)) != 0;
        }

        return new HardwareInfo(name?.Trim() ?? "CPU desconocida", Environment.ProcessorCount, Avx2.IsSupported, sha);
    }
}

/// <summary>Settings and services shared by every page.</summary>
public sealed class AppState : ObservableObject
{
    public const int SafeWorkers = 2;
    public const int SafeCpuCap = 20;
    public const int TerminalCapacity = 1500;

    private int _workers = SafeWorkers;
    private int _cpuCap = SafeCpuCap;
    private KernelKind _kernel = KernelKind.Scalar;
    private double _targetC = 65;
    private double _reduceC = 70;
    private double _pauseC = 80;
    private double _resumeC = 65;
    private bool _isDemo;
    private EconomicsAssumptions _assumptions = EconomicsAssumptions.Default;
    private AddressInfo? _payout;
    private bool _countEnergyCost = true;

    public AppState()
    {
        Hardware = HardwareInfo.Detect();
        MaxWorkers = Math.Max(1, Math.Min(8, Hardware.LogicalProcessors / 2));
        _payout = WalletStore.Load();
        _countEnergyCost = PreferencesStore.Load().CountEnergyCost;
        _assumptions = _assumptions with { CountEnergyCost = _countEnergyCost };
        Term("sys", "argeus btc lab · terminal de cálculo en vivo", "amber");
        Term("sys", "esperando sesión · el motor real llega en la fase 2; activá «Datos simulados» para ver el flujo", "dim");
        Log("INFO", "App", "Interfaz iniciada en modo vista previa.");
        Log("AVISO", "Motor", Engine.Capabilities.Status);
        Log("AVISO", "Sensor", "No hay proveedor de temperatura de CPU validado; la carga queda bloqueada.");
        Log("INFO", "CPU", $"{Hardware.CpuName} · {Hardware.LogicalProcessors} hilos · AVX2 {(Hardware.HasAvx2 ? "sí" : "no")} · SHA-NI {(Hardware.HasShaNi ? "sí" : "no")}");
    }

    public IMiningEngine Engine { get; } = new PreviewMiningEngine();

    public ITemperatureProvider Temperature { get; } = new PreviewTemperatureProvider();

    internal CpuTemperatureMonitor TemperatureMonitor { get; } = new();

    public IPowerStatusProvider Power { get; } = new WindowsPowerStatusProvider();

    public IPoolClient Pool { get; } = new PreviewPoolClient();

    public HardwareInfo Hardware { get; }

    public int MaxWorkers { get; }

    public ObservableCollection<LogEntry> Entries { get; } = [];

    public ObservableCollection<TerminalLine> Terminal { get; } = [];

    /// <summary>Totals of the current (or last) session.</summary>
    public EarningsLedger Ledger { get; private set; } = new();

    public ObservableCollection<SessionRecord> Sessions { get; } = [];

    public IPayoutTracker PayoutTracker { get; } = new PreviewPayoutTracker();

    /// <summary>Published by the Economics page so live accounting uses the user's tariff and market data.</summary>
    public EconomicsAssumptions Assumptions
    {
        get => _assumptions;
        set => Set(ref _assumptions, value with { CountEnergyCost = _countEnergyCost });
    }

    /// <summary>When off, kWh are still tracked but their price is left out of every net figure.</summary>
    public bool CountEnergyCost
    {
        get => _countEnergyCost;
        set
        {
            if (Set(ref _countEnergyCost, value))
            {
                PreferencesStore.Save(new PreferencesStore.Preferences(value));
                Assumptions = _assumptions;
                Term("calc", value
                    ? "costo de la luz CONTADO · neto = bruto − kWh · tarifa"
                    : "costo de la luz NO contado · neto = bruto (los kWh se siguen midiendo, pero no se restan)", "amber");
                Log("INFO", "Economía", value
                    ? "Costo de la electricidad incluido en el neto."
                    : "Costo de la electricidad excluido del neto: el resultado ya no refleja tu factura.");
            }
        }
    }

    /// <summary>Watch-only payout address; never a private key.</summary>
    public AddressInfo? Payout
    {
        get => _payout;
        set
        {
            if (Set(ref _payout, value))
            {
                WalletStore.Save(value);
                Log("INFO", "Wallet", value is null
                    ? "Dirección de cobro eliminada."
                    : $"Dirección de cobro guardada: {BitcoinAddress.Abbreviate(value.Address)} ({value.KindLabel}, {value.NetworkLabel}).");
            }
        }
    }

    public event EventHandler? LedgerChanged;

    public void NewLedger()
    {
        Ledger = new EarningsLedger();
        LedgerChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RaiseLedgerChanged() => LedgerChanged?.Invoke(this, EventArgs.Empty);

    public void ClearSimulatedData()
    {
        Sessions.Clear();
        Terminal.Clear();
        NewLedger();
    }

    public void Term(string tag, string text, string tone = "text")
    {
        Terminal.Add(new TerminalLine(DateTime.Now, tag, text, tone));
        while (Terminal.Count > TerminalCapacity)
        {
            Terminal.RemoveAt(0);
        }
    }

    public bool IsDemo
    {
        get => _isDemo;
        set
        {
            if (Set(ref _isDemo, value))
            {
                ClearSimulatedData();
                Term("sys", value
                    ? "modo SIMULADO · los valores siguientes son ilustrativos, no hay hashes reales ni dinero"
                    : "modo vista previa · sin motor real, no se generan cálculos", value ? "sim" : "dim");
                Log(value ? "AVISO" : "INFO", "App", value
                    ? "Datos simulados activados: solo visual, no hay minería real."
                    : "Datos simulados desactivados.");
            }
        }
    }

    public int Workers
    {
        get => _workers;
        set => Set(ref _workers, Math.Clamp(value, 1, MaxWorkers));
    }

    public int CpuCap
    {
        get => _cpuCap;
        set => Set(ref _cpuCap, Math.Clamp(value, 10, 50));
    }

    public KernelKind Kernel
    {
        get => _kernel;
        set => Set(ref _kernel, value);
    }

    public double TargetC
    {
        get => _targetC;
        set { if (Set(ref _targetC, value)) PolicyChanged(); }
    }

    public double ReduceC
    {
        get => _reduceC;
        set { if (Set(ref _reduceC, value)) PolicyChanged(); }
    }

    public double PauseC
    {
        get => _pauseC;
        set { if (Set(ref _pauseC, value)) PolicyChanged(); }
    }

    public double ResumeC
    {
        get => _resumeC;
        set { if (Set(ref _resumeC, value)) PolicyChanged(); }
    }

    public ThermalPolicy Policy => new(TargetC, ReduceC, PauseC, ResumeC);

    public bool IsPolicyCoherent => Policy.IsCoherent;

    public void ResetToSafeDefaults()
    {
        Workers = SafeWorkers;
        CpuCap = SafeCpuCap;
        TargetC = 65;
        ReduceC = 70;
        PauseC = 80;
        ResumeC = 65;
        Log("INFO", "Seguridad", "Valores seguros restaurados.");
    }

    public void Log(string level, string source, string message)
    {
        Entries.Insert(0, new LogEntry(DateTime.Now, level, source, message));
        Term(source.ToLowerInvariant(), message, level switch { "ERROR" => "fail", "AVISO" => "amber", "OK" => "pass", _ => "dim" });
    }

    private void PolicyChanged()
    {
        OnPropertyChanged(nameof(Policy));
        OnPropertyChanged(nameof(IsPolicyCoherent));
    }
}

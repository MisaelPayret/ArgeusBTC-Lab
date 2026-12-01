namespace ArgeusBTC.Core.Safety;

public enum GateStatus
{
    Pass,
    Fail,
    Unknown,
}

public sealed record GateCheck(string Id, string Title, GateStatus Status, string Detail);

public sealed record TemperatureReading(double Celsius, DateTimeOffset Timestamp, string Source);

public sealed record ThermalPolicy(
    double TargetCelsius = 65,
    double ReduceCelsius = 70,
    double PauseCelsius = 80,
    double ResumeBelowCelsius = 65,
    int ResumeHoldSeconds = 60,
    int StaleAfterSeconds = 5)
{
    public bool IsCoherent =>
        TargetCelsius >= 0 &&
        TargetCelsius < ReduceCelsius &&
        ReduceCelsius < PauseCelsius &&
        ResumeBelowCelsius >= 0 &&
        ResumeBelowCelsius < PauseCelsius &&
        PauseCelsius <= 90 &&
        ResumeHoldSeconds > 0 &&
        StaleAfterSeconds > 0;
}

public sealed record SafetySnapshot(
    bool EngineAvailable,
    bool SupervisorReady,
    bool? OnAcPower,
    TemperatureReading? CpuTemperature,
    bool UserConsent,
    ThermalPolicy Policy,
    DateTimeOffset Now);

public static class SafetyGateEvaluator
{
    private static readonly string[] RequiredGateIds = ["engine", "supervisor", "power", "sensor", "policy", "consent"];

    public static IReadOnlyList<GateCheck> Evaluate(SafetySnapshot s)
    {
        return
        [
            new("engine", "Motor SHA-256d",
                s.EngineAvailable ? GateStatus.Pass : GateStatus.Fail,
                s.EngineAvailable ? "Kernel verificado con vectores de prueba" : "Aún no implementado"),

            new("supervisor", "Proceso supervisado",
                s.SupervisorReady ? GateStatus.Pass : GateStatus.Fail,
                s.SupervisorReady ? "Job Object y heartbeat activos" : "Supervisor no disponible"),

            s.OnAcPower switch
            {
                true => new("power", "Alimentación AC", GateStatus.Pass, "Conectado a la red"),
                false => new("power", "Alimentación AC", GateStatus.Fail, "Funcionando con batería"),
                null => new("power", "Alimentación AC", GateStatus.Unknown, "Estado de energía desconocido"),
            },

            EvaluateTemperature(s),

            new("policy", "Política térmica",
                s.Policy.IsCoherent ? GateStatus.Pass : GateStatus.Fail,
                s.Policy.IsCoherent
                    ? $"Reduce {s.Policy.ReduceCelsius:0} °C · pausa {s.Policy.PauseCelsius:0} °C"
                    : "Umbrales incoherentes"),

            new("consent", "Consentimiento explícito",
                s.UserConsent ? GateStatus.Pass : GateStatus.Fail,
                s.UserConsent ? "Sesión autorizada por el usuario" : "Confirmá la sesión antes de iniciar"),
        ];
    }

    public static bool CanStart(IEnumerable<GateCheck> checks)
    {
        ArgumentNullException.ThrowIfNull(checks);

        var statuses = new Dictionary<string, GateStatus>(StringComparer.Ordinal);
        foreach (var check in checks)
        {
            if (check is null || string.IsNullOrEmpty(check.Id) || !statuses.TryAdd(check.Id, check.Status) ||
                check.Status != GateStatus.Pass)
            {
                return false;
            }
        }

        return RequiredGateIds.All(statuses.ContainsKey);
    }

    private static GateCheck EvaluateTemperature(SafetySnapshot s)
    {
        const string id = "sensor";
        const string title = "Sensor térmico de CPU";

        if (s.CpuTemperature is not { } reading)
        {
            return new(id, title, GateStatus.Unknown, "Sin proveedor de temperatura validado");
        }

        var age = s.Now - reading.Timestamp;
        if (age < TimeSpan.Zero || age > TimeSpan.FromSeconds(s.Policy.StaleAfterSeconds))
        {
            return new(id, title, GateStatus.Fail, "Lectura obsoleta");
        }

        if (double.IsNaN(reading.Celsius) || reading.Celsius is < 5 or > 110)
        {
            return new(id, title, GateStatus.Fail, "Lectura implausible");
        }

        if (reading.Celsius >= s.Policy.PauseCelsius)
        {
            return new(id, title, GateStatus.Fail, $"{reading.Celsius:0.0} °C — sobre el umbral de pausa");
        }

        return new(id, title, GateStatus.Pass, $"{reading.Celsius:0.0} °C · {reading.Source}");
    }
}

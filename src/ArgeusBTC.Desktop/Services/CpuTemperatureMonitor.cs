namespace ArgeusBTC.Desktop.Services;

/// <summary>
/// Display-only CPU temperature: prefers the HWiNFO die sensor and falls back to the
/// approximate ACPI thermal zone so a value stays visible even without HWiNFO.
/// </summary>
internal sealed class CpuTemperatureMonitor : IDisposable
{
    private readonly Func<TemperatureObservation> _primary;
    private readonly Func<TemperatureObservation> _fallback;
    private readonly IDisposable[] _owned;

    public CpuTemperatureMonitor()
    {
        var hwinfo = new HwinfoTemperatureMonitor();
        var acpi = new AcpiThermalZoneMonitor();
        _primary = hwinfo.Read;
        _fallback = acpi.Read;
        _owned = [hwinfo, acpi];
    }

    internal CpuTemperatureMonitor(Func<TemperatureObservation> primary, Func<TemperatureObservation> fallback)
    {
        _primary = primary;
        _fallback = fallback;
        _owned = [];
    }

    public TemperatureObservation Read()
    {
        var primary = _primary();
        if (primary.Reading is not null)
        {
            return primary;
        }

        var fallback = _fallback();
        return fallback.Reading is not null ? fallback : primary;
    }

    public void Dispose()
    {
        foreach (var item in _owned)
        {
            item.Dispose();
        }
    }
}

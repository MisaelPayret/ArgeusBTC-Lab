using System.Runtime.InteropServices;
using ArgeusBTC.Core.Safety;

namespace ArgeusBTC.Desktop.Services;

internal sealed record ThermalZoneSample(string Instance, double TenthsKelvin);

/// <summary>
/// Reads the firmware-defined ACPI thermal zones through the Windows performance counters.
/// No driver or elevation is needed, but the zone is not guaranteed to be the CPU die and
/// firmware typically refreshes it every several seconds in 1 °C steps.
/// </summary>
internal sealed class AcpiThermalZoneMonitor : IDisposable
{
    private const string CounterPath = @"\Thermal Zone Information(*)\High Precision Temperature";
    private const uint PdhFmtDouble = 0x00000200;
    private const uint PdhMoreData = 0x800007D2;

    private readonly object _gate = new();
    private IntPtr _query;
    private IntPtr _counter;
    private bool _unavailable;
    private bool _disposed;

    public TemperatureObservation Read()
    {
        lock (_gate)
        {
            if (_disposed || _unavailable || !EnsureQuery())
            {
                return new(null, "Windows no expone zonas térmicas ACPI en este equipo.");
            }

            return Interpret(Collect(), DateTimeOffset.UtcNow);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            if (_query != IntPtr.Zero)
            {
                PdhCloseQuery(_query);
                _query = IntPtr.Zero;
            }
        }
    }

    internal static TemperatureObservation Interpret(IReadOnlyList<ThermalZoneSample> samples, DateTimeOffset now)
    {
        // The hottest valid zone is shown so the approximation never understates heat.
        ThermalZoneSample? hottest = null;
        double hottestCelsius = double.MinValue;
        foreach (var sample in samples)
        {
            var celsius = sample.TenthsKelvin / 10.0 - 273.15;
            if (!double.IsFinite(celsius) || celsius is < 5 or > 125 || celsius <= hottestCelsius)
            {
                continue;
            }

            hottest = sample;
            hottestCelsius = celsius;
        }

        if (hottest is null)
        {
            return new(null, "Las zonas térmicas ACPI no publican un valor válido.");
        }

        return new(
            new TemperatureReading(hottestCelsius, now, $"ACPI · {hottest.Instance}"),
            $"Aproximada · zona térmica ACPI · {now.ToLocalTime():HH:mm:ss} · el firmware la actualiza cada ~8 s; abrí HWiNFO para leer el núcleo. No habilita minería.");
    }

    private bool EnsureQuery()
    {
        if (_query != IntPtr.Zero)
        {
            return true;
        }

        if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0)
        {
            _query = IntPtr.Zero;
            _unavailable = true;
            return false;
        }

        if (PdhAddEnglishCounter(_query, CounterPath, IntPtr.Zero, out _counter) != 0)
        {
            PdhCloseQuery(_query);
            _query = IntPtr.Zero;
            _unavailable = true;
            return false;
        }

        return true;
    }

    private List<ThermalZoneSample> Collect()
    {
        var samples = new List<ThermalZoneSample>();
        if (PdhCollectQueryData(_query) != 0)
        {
            return samples;
        }

        uint size = 0;
        var status = PdhGetFormattedCounterArray(_counter, PdhFmtDouble, ref size, out var count, IntPtr.Zero);
        if (status != PdhMoreData || size == 0)
        {
            return samples;
        }

        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(_counter, PdhFmtDouble, ref size, out count, buffer) != 0)
            {
                return samples;
            }

            var stride = Marshal.SizeOf<PdhFmtCounterValueItemDouble>();
            for (var i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<PdhFmtCounterValueItemDouble>(buffer + i * stride);
                if (item.CStatus == 0 && Marshal.PtrToStringUni(item.Name) is { } name)
                {
                    samples.Add(new(name, item.DoubleValue));
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        return samples;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhFmtCounterValueItemDouble
    {
        public IntPtr Name;
        public uint CStatus;
        public double DoubleValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string counterPath, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhGetFormattedCounterArrayW")]
    private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr itemBuffer);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);
}

using System.IO;
using ArgeusBTC.Core.Safety;
using Hwinfo.SharedMemory;

namespace ArgeusBTC.Desktop.Services;

internal sealed record TemperatureObservation(TemperatureReading? Reading, string Status);

internal sealed class HwinfoTemperatureMonitor : IDisposable
{
    private static readonly TimeSpan MaximumAge = TimeSpan.FromSeconds(5);
    internal const string StaleStatus = "HWiNFO dejó de actualizar; revisá los sensores y la memoria compartida.";

    private readonly SharedMemoryReader _reader = new(new SharedMemoryReaderOptions
    {
        MutexTimeout = TimeSpan.FromMilliseconds(100),
        StalenessTimeout = MaximumAge,
        ReuseUnchangedPolls = true,
    });

    public TemperatureObservation Read()
    {
        try
        {
            return Interpret(_reader.TryReadLocal(out var readings) ? readings : null, DateTimeOffset.UtcNow);
        }
        catch (UnauthorizedAccessException)
        {
            return new(null, "HWiNFO: acceso denegado a la memoria compartida.");
        }
        catch (InvalidDataException)
        {
            return new(null, "HWiNFO: los datos compartidos del sensor son inválidos.");
        }
        catch (TimeoutException)
        {
            return new(null, "HWiNFO: se agotó el tiempo de espera del sensor.");
        }
        catch (IOException)
        {
            return new(null, "HWiNFO: error al leer la memoria compartida.");
        }
    }

    public void Dispose() => _reader.Dispose();

    internal static TemperatureObservation Interpret(SensorReadings? sample, DateTimeOffset now)
    {
        if (sample is not { } values)
        {
            return new(null, "Abrí HWiNFO en modo sensores y activá Shared Memory Support.");
        }

        if (!IsFresh(values.PollTime, now))
        {
            return new(null, StaleStatus);
        }

        SensorReading? selected = null;
        var bestPriority = int.MaxValue;
        foreach (var reading in values.Readings)
        {
            if (reading.Sensor is not { } sensor ||
                !sensor.NameOrig.StartsWith("CPU [#0]:", StringComparison.OrdinalIgnoreCase) ||
                reading.ReadingType != SensorType.Temp ||
                !string.Equals(reading.Unit?.Trim(), "°C", StringComparison.OrdinalIgnoreCase) ||
                !double.IsFinite(reading.Value) || reading.Value is < 5 or > 125)
            {
                continue;
            }

            var priority = Priority(reading.LabelOrig);
            if (priority < bestPriority)
            {
                selected = reading;
                bestPriority = priority;
            }
        }

        if (selected is not { } match)
        {
            return new(null, "HWiNFO no publica un sensor de CPU compatible en °C.");
        }

        return new(
            new TemperatureReading(match.Value, values.PollTime, $"HWiNFO · {match.LabelOrig}"),
            $"Lectura real · {values.PollTime.ToLocalTime():HH:mm:ss} · solo consulta; no habilita minería.");
    }

    internal static bool IsFresh(DateTimeOffset timestamp, DateTimeOffset now)
    {
        var age = now - timestamp;
        return age >= TimeSpan.Zero && age <= MaximumAge;
    }

    private static int Priority(string label) => label.Trim().ToUpperInvariant() switch
    {
        "CPU (TCTL/TDIE)" => 0,
        "CPU (TDIE)" => 1,
        "CPU DIE (AVERAGE)" => 2,
        "CPU PACKAGE" => 3,
        _ => int.MaxValue,
    };
}

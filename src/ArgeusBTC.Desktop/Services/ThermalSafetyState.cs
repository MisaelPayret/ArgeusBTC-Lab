using System.Threading;
using ArgeusBTC.Core.Safety;

namespace ArgeusBTC.Desktop.Services;

internal sealed class ThermalSafetyState(bool userConsent, TimeProvider? timeProvider = null)
{
    private int _hasConsent = userConsent ? 1 : 0;
    private ThermalSafetyObservation _temperature = new(null, null, default, 0, false);

    internal TimeProvider Clock { get; } = timeProvider ?? TimeProvider.System;

    internal bool HasConsent => Volatile.Read(ref _hasConsent) == 1;

    internal ThermalSafetyObservation Temperature => Volatile.Read(ref _temperature);

    public void RevokeConsent() => Interlocked.Exchange(ref _hasConsent, 0);

    public void PublishTemperature(TemperatureReading? reading) =>
        Publish(reading, null);

    public void ReportSensorFailure(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        Publish(null, error);
    }

    private void Publish(TemperatureReading? reading, Exception? error)
    {
        var timestamp = Clock.GetTimestamp();
        var now = Clock.GetUtcNow();
        var next = new ThermalSafetyObservation(reading, error, now, timestamp, reading is null);
        while (true)
        {
            var current = Volatile.Read(ref _temperature);
            if (current.IsTerminal)
            {
                throw new InvalidOperationException("The thermal safety state is already unavailable.");
            }

            if (ReferenceEquals(Interlocked.CompareExchange(ref _temperature, next, current), current))
            {
                return;
            }
        }
    }
}

internal sealed record ThermalSafetyObservation(
    TemperatureReading? Reading,
    Exception? Error,
    DateTimeOffset PublishedAt,
    long PublishedTimestamp,
    bool IsTerminal);

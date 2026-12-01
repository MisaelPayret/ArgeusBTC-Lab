using System.Threading;
using System.Threading.Channels;
using ArgeusBTC.Core.Safety;

namespace ArgeusBTC.Desktop.Services;

internal sealed class ThermalSafetyState(bool userConsent, TimeProvider? timeProvider = null)
{
    internal const int ObservationCapacity = 64;
    private int _hasConsent = userConsent ? 1 : 0;
    private int _sensorUnavailable;
    private Exception? _sensorError;
    private readonly Channel<ThermalSafetyObservation> _observations =
        Channel.CreateBounded<ThermalSafetyObservation>(new BoundedChannelOptions(ObservationCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false,
        });

    internal TimeProvider Clock { get; } = timeProvider ?? TimeProvider.System;

    internal bool HasConsent => Volatile.Read(ref _hasConsent) == 1;

    internal bool IsSensorUnavailable => Volatile.Read(ref _sensorUnavailable) == 1;

    internal Exception? SensorError => Volatile.Read(ref _sensorError);

    internal bool TryReadTemperature(out ThermalSafetyObservation observation) =>
        _observations.Reader.TryRead(out observation!);

    internal async Task WaitForTemperatureAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var timeoutCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCancellation.CancelAfter(timeout);
        try
        {
            await _observations.Reader.WaitToReadAsync(timeoutCancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }
    }

    public void RevokeConsent()
    {
        if (Interlocked.Exchange(ref _hasConsent, 0) == 1)
        {
            _observations.Writer.TryWrite(new(null, Clock.GetUtcNow(), Clock.GetTimestamp()));
        }
    }

    public void PublishTemperature(TemperatureReading? reading)
    {
        if (reading is null)
        {
            if (Interlocked.Exchange(ref _sensorUnavailable, 1) == 0)
            {
                _observations.Writer.TryWrite(new(null, Clock.GetUtcNow(), Clock.GetTimestamp()));
            }

            return;
        }

        ThrowIfUnavailable();
        var timestamp = Clock.GetTimestamp();
        var now = Clock.GetUtcNow();
        if (!_observations.Writer.TryWrite(new(reading, now, timestamp)))
        {
            var error = new InvalidOperationException(
                "Thermal observation queue overflowed; the worker must stop for safety.");
            ReportSensorFailure(error);
            throw error;
        }
    }

    public void ReportSensorFailure(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (Interlocked.CompareExchange(ref _sensorError, error, null) is null)
        {
            _observations.Writer.TryWrite(new(null, Clock.GetUtcNow(), Clock.GetTimestamp()));
        }
    }

    private void ThrowIfUnavailable()
    {
        var error = SensorError;
        if (error is not null)
        {
            throw new InvalidOperationException("The thermal safety state has failed.", error);
        }

        if (IsSensorUnavailable)
        {
            throw new InvalidOperationException("The thermal safety state is unavailable.");
        }
    }
}

internal sealed record ThermalSafetyObservation(
    TemperatureReading? Reading,
    DateTimeOffset PublishedAt,
    long PublishedTimestamp);

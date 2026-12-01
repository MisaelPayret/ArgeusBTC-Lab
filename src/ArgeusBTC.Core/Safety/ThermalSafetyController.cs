namespace ArgeusBTC.Core.Safety;

public enum ThermalAction
{
    Continue,
    ReduceWork,
    Pause,
    ResumeAtReducedWork,
    Stop,
}

/// <summary>One instance belongs to one session; a stop decision remains latched for its lifetime.</summary>
public sealed class ThermalSafetyController(TimeProvider? timeProvider = null)
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private bool _isPaused;
    private bool _isStopped;
    private long? _coolSinceTimestamp;

    public ThermalAction Evaluate(
        TemperatureReading? reading,
        ThermalPolicy policy,
        DateTimeOffset now,
        bool userConsent)
    {
        if (_isStopped)
        {
            return ThermalAction.Stop;
        }

        if (!userConsent || !policy.IsCoherent || !IsReadingValid(reading, policy, now))
        {
            _isStopped = true;
            ClearThermalPause();
            return ThermalAction.Stop;
        }

        var celsius = reading!.Celsius;
        if (celsius >= policy.PauseCelsius)
        {
            _isPaused = true;
            _coolSinceTimestamp = null;
            return ThermalAction.Pause;
        }

        if (_isPaused)
        {
            if (celsius >= policy.ResumeBelowCelsius)
            {
                _coolSinceTimestamp = null;
                return ThermalAction.Pause;
            }

            var timestamp = _timeProvider.GetTimestamp();
            if (_coolSinceTimestamp is not { } coolSince)
            {
                _coolSinceTimestamp = timestamp;
                return ThermalAction.Pause;
            }

            if (_timeProvider.GetElapsedTime(coolSince, timestamp) < TimeSpan.FromSeconds(policy.ResumeHoldSeconds))
            {
                return ThermalAction.Pause;
            }

            ClearThermalPause();
            return ThermalAction.ResumeAtReducedWork;
        }

        return celsius >= policy.ReduceCelsius
            ? ThermalAction.ReduceWork
            : ThermalAction.Continue;
    }

    private void ClearThermalPause()
    {
        _isPaused = false;
        _coolSinceTimestamp = null;
    }

    private static bool IsReadingValid(
        TemperatureReading? reading,
        ThermalPolicy policy,
        DateTimeOffset now)
    {
        if (reading is not { } value)
        {
            return false;
        }

        var age = now - value.Timestamp;
        return age >= TimeSpan.Zero &&
               age <= TimeSpan.FromSeconds(policy.StaleAfterSeconds) &&
               double.IsFinite(value.Celsius) &&
               value.Celsius is >= 5 and <= 110;
    }
}

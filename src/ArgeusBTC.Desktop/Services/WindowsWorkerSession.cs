using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.ExceptionServices;
using System.Threading;
using ArgeusBTC.Core.Engine;
using ArgeusBTC.Core.Safety;

namespace ArgeusBTC.Desktop.Services;

internal sealed class WindowsWorkerSession : IDisposable
{
    private readonly NamedPipeServerStream _heartbeatPipe;
    private readonly WindowsJobObjectSupervisor _supervisor;
    private readonly Process _process;
    private readonly CancellationTokenSource _monitorCancellation = new();
    private readonly TimeSpan _heartbeatTimeout;
    private readonly object _sync = new();
    private bool _stopped;
    private bool _disposed;

    private WindowsWorkerSession(
        NamedPipeServerStream heartbeatPipe,
        WindowsJobObjectSupervisor supervisor,
        Process process,
        TimeSpan heartbeatTimeout)
    {
        _heartbeatPipe = heartbeatPipe;
        _supervisor = supervisor;
        _process = process;
        _heartbeatTimeout = heartbeatTimeout;
        Completion = MonitorAsync();
    }

    public Task Completion { get; }

    public Task ProcessExit => _process.WaitForExitAsync();

    public async Task MonitorAcPowerSafetyAsync(
        IPowerStatusProvider powerStatusProvider,
        TimeSpan sampleInterval,
        CancellationToken cancellationToken)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(powerStatusProvider);
            if (sampleInterval <= TimeSpan.Zero || sampleInterval > TimeSpan.FromSeconds(1))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(sampleInterval),
                    "AC power must be checked at least once per second.");
            }

            using var powerCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                _monitorCancellation.Token);
            while (true)
            {
                powerCancellation.Token.ThrowIfCancellationRequested();
                var powerRead = Task.Run(powerStatusProvider.IsOnAcPower);
                bool? isOnAcPower;
                try
                {
                    isOnAcPower = await powerRead
                        .WaitAsync(TimeSpan.FromSeconds(1), powerCancellation.Token)
                        .ConfigureAwait(false);
                }
                catch (TimeoutException error)
                {
                    throw new TimeoutException(
                        "AC power status provider did not respond within one second.",
                        error);
                }

                if (isOnAcPower != true)
                {
                    Stop();
                    return;
                }

                await Task.Delay(sampleInterval, powerCancellation.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (_monitorCancellation.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception safetyError)
        {
            try
            {
                Stop();
            }
            catch (Exception stopError) when (stopError is Win32Exception or ObjectDisposedException)
            {
                throw new AggregateException(
                    "AC power safety monitoring failed and the worker could not be stopped.",
                    safetyError,
                    stopError);
            }

            throw;
        }
    }

    public async Task<ThermalAction> MonitorThermalSafetyAsync(
        ThermalSafetyState state,
        ThermalPolicy policy,
        TimeSpan sampleInterval,
        CancellationToken cancellationToken)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(state);
            ArgumentNullException.ThrowIfNull(policy);
            if (!policy.IsCoherent)
            {
                throw new ArgumentException("Thermal policy is incoherent.", nameof(policy));
            }

            var maximumInterval = TimeSpan.FromSeconds(policy.StaleAfterSeconds).Ticks / 2;
            if (sampleInterval <= TimeSpan.Zero || sampleInterval.Ticks > maximumInterval)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(sampleInterval),
                    "Thermal samples must be checked at least twice within the sensor freshness window.");
            }

            using var thermalCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                _monitorCancellation.Token);
            var controller = new ThermalSafetyController();
            var freshnessWindow = TimeSpan.FromSeconds(policy.StaleAfterSeconds);
            ThermalSafetyObservation? latestObservation = null;
            DateTimeOffset? lastReadingTimestamp = null;
            long freshnessStart = 0;
            var freshnessBudget = TimeSpan.Zero;
            while (true)
            {
                thermalCancellation.Token.ThrowIfCancellationRequested();
                if (state.SensorError is { } sensorError)
                {
                    ExceptionDispatchInfo.Capture(sensorError).Throw();
                }

                if (state.IsSensorUnavailable)
                {
                    Stop();
                    return ThermalAction.Stop;
                }

                var observationsRead = 0;
                while (observationsRead < ThermalSafetyState.ObservationCapacity &&
                       state.TryReadTemperature(out var observation))
                {
                    observationsRead++;
                    if (observation.Reading is not { } reading)
                    {
                        continue;
                    }

                    latestObservation = observation;
                    var readingTimestamp = reading.Timestamp;
                    var action = controller.Evaluate(
                        reading,
                        policy,
                        state.Clock.GetUtcNow(),
                        state.HasConsent);
                    if (action != ThermalAction.Continue)
                    {
                        Stop();
                        return action;
                    }

                    if (lastReadingTimestamp is { } last && readingTimestamp < last)
                    {
                        Stop();
                        return ThermalAction.Stop;
                    }

                    if (lastReadingTimestamp is null || readingTimestamp > lastReadingTimestamp)
                    {
                        var ageAtPublication = observation.PublishedAt - readingTimestamp;
                        if (ageAtPublication < TimeSpan.Zero || ageAtPublication >= freshnessWindow ||
                            (lastReadingTimestamp is not null &&
                             state.Clock.GetElapsedTime(freshnessStart, observation.PublishedTimestamp) >=
                             freshnessBudget))
                        {
                            Stop();
                            return ThermalAction.Stop;
                        }

                        lastReadingTimestamp = readingTimestamp;
                        freshnessStart = observation.PublishedTimestamp;
                        freshnessBudget = freshnessWindow - ageAtPublication;
                    }
                }

                if (latestObservation?.Reading is not { } latestReading)
                {
                    Stop();
                    return ThermalAction.Stop;
                }

                if (state.SensorError is { } producerError)
                {
                    ExceptionDispatchInfo.Capture(producerError).Throw();
                }

                if (state.IsSensorUnavailable)
                {
                    Stop();
                    return ThermalAction.Stop;
                }

                var latestAction = controller.Evaluate(
                    latestReading,
                    policy,
                    state.Clock.GetUtcNow(),
                    state.HasConsent);
                if (latestAction != ThermalAction.Continue)
                {
                    Stop();
                    return latestAction;
                }

                var remaining = freshnessBudget - state.Clock.GetElapsedTime(
                    freshnessStart, state.Clock.GetTimestamp());
                if (remaining <= TimeSpan.Zero)
                {
                    Stop();
                    return ThermalAction.Stop;
                }

                await state.WaitForTemperatureAsync(
                    remaining < sampleInterval ? remaining : sampleInterval,
                    thermalCancellation.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (_monitorCancellation.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception safetyError)
        {
            try
            {
                Stop();
            }
            catch (Exception stopError) when (stopError is Win32Exception or ObjectDisposedException)
            {
                throw new AggregateException(
                    "Thermal safety monitoring failed and the worker could not be stopped.",
                    safetyError,
                    stopError);
            }

            throw;
        }
    }

    public static async Task<WindowsWorkerSession> StartAsync(
        string executablePath,
        Func<string, IReadOnlyList<string>> buildArguments,
        int cpuCapPercent,
        TimeSpan heartbeatTimeout,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        ArgumentNullException.ThrowIfNull(buildArguments);
        if (heartbeatTimeout <= TimeSpan.Zero || heartbeatTimeout > TimeSpan.FromMinutes(1))
        {
            throw new ArgumentOutOfRangeException(nameof(heartbeatTimeout));
        }

        var pipeName = WorkerHeartbeatClient.CreatePipeName();
        var pipe = new NamedPipeServerStream(
            pipeName,
            PipeDirection.In,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly,
            WorkerHeartbeatProtocol.FrameLength,
            0);
        var supervisor = new WindowsJobObjectSupervisor(cpuCapPercent);
        Process? process = null;
        try
        {
            var arguments = buildArguments(pipeName);
            process = supervisor.StartInJob(executablePath, arguments, Path.GetDirectoryName(executablePath));

            using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connectTimeout.CancelAfter(heartbeatTimeout);
            try
            {
                await pipe.WaitForConnectionAsync(connectTimeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException error) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("Worker did not connect to its heartbeat pipe.", error);
            }

            return new WindowsWorkerSession(pipe, supervisor, process, heartbeatTimeout);
        }
        catch
        {
            supervisor.Dispose();
            pipe.Dispose();
            process?.Dispose();
            throw;
        }
    }

    public void Stop()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_stopped)
            {
                return;
            }

            _monitorCancellation.Cancel();
            try
            {
                _supervisor.Stop();
                _stopped = true;
            }
            finally
            {
                _heartbeatPipe.Dispose();
            }
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _monitorCancellation.Cancel();
            try
            {
                _supervisor.Dispose();
            }
            finally
            {
                _heartbeatPipe.Dispose();
                _process.Dispose();
                _monitorCancellation.Dispose();
            }
        }
    }

    private async Task MonitorAsync()
    {
        try
        {
            await _supervisor.MonitorHeartbeatsAsync(
                _heartbeatPipe,
                _heartbeatTimeout,
                _monitorCancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_monitorCancellation.IsCancellationRequested)
        {
        }
        finally
        {
            lock (_sync)
            {
                if (!_disposed)
                {
                    _monitorCancellation.Cancel();
                }
            }
        }
    }
}

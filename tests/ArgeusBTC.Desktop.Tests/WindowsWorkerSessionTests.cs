using System.IO;
using ArgeusBTC.Core.Engine;
using ArgeusBTC.Core.Safety;
using ArgeusBTC.Desktop.Services;

namespace ArgeusBTC.Desktop.Tests;

public class WindowsWorkerSessionTests
{
    [Fact]
    public async Task Session_keeps_a_healthy_worker_alive_until_stopped()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        await Task.Delay(TimeSpan.FromMilliseconds(1500));

        Assert.False(session.Completion.IsCompleted);

        session.Stop();
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
        await session.Completion.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Session_stops_a_worker_that_stops_heartbeating()
    {
        using var session = await StartWorkerAsync(pipeName => ConnectOnlyScript(pipeName), TimeSpan.FromSeconds(2));

        var error = await Assert.ThrowsAsync<TimeoutException>(() =>
            session.Completion.WaitAsync(TimeSpan.FromSeconds(4)));

        Assert.Equal("Worker heartbeat timed out.", error.Message);
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Session_stops_a_worker_that_sends_an_invalid_sequence()
    {
        using var session = await StartWorkerAsync(pipeName => HeartbeatScript(pipeName, 2), TimeSpan.FromSeconds(2));

        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            session.Completion.WaitAsync(TimeSpan.FromSeconds(2)));

        Assert.Equal("Worker heartbeat frame or sequence is invalid.", error.Message);
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Thermal_guard_stops_worker_at_reduce_threshold_when_work_cannot_be_adjusted()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var state = FreshThermalState(65);

        var guard = session.MonitorThermalSafetyAsync(
            state,
            new ThermalPolicy(),
            TimeSpan.FromMilliseconds(25),
            CancellationToken.None);
        state.PublishTemperature(new TemperatureReading(70, DateTimeOffset.UtcNow, "test sensor"));
        var action = await guard.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(ThermalAction.ReduceWork, action);
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Thermal_guard_stops_worker_when_sensor_reading_is_missing()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));

        var action = await session.MonitorThermalSafetyAsync(
            new ThermalSafetyState(userConsent: true),
            new ThermalPolicy(),
            TimeSpan.FromMilliseconds(25),
            CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(ThermalAction.Stop, action);
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Stopping_session_cancels_its_thermal_guard()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var thermalGuard = session.MonitorThermalSafetyAsync(
            FreshThermalState(65),
            new ThermalPolicy(),
            TimeSpan.FromMilliseconds(100),
            CancellationToken.None);
        await Task.Delay(TimeSpan.FromMilliseconds(25));

        session.Stop();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            thermalGuard.WaitAsync(TimeSpan.FromSeconds(1)));
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Invalid_thermal_guard_configuration_stops_the_running_worker(bool invalidPolicy)
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var policy = invalidPolicy ? new ThermalPolicy(ReduceCelsius: 90) : new ThermalPolicy();
        var interval = invalidPolicy ? TimeSpan.FromMilliseconds(100) : TimeSpan.FromSeconds(3);

        await Assert.ThrowsAnyAsync<ArgumentException>(() => session.MonitorThermalSafetyAsync(
            FreshThermalState(55),
            policy,
            interval,
            CancellationToken.None));

        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Lost_heartbeat_cancels_the_thermal_guard()
    {
        using var session = await StartWorkerAsync(pipeName => ConnectOnlyScript(pipeName), TimeSpan.FromSeconds(2));
        var thermalGuard = session.MonitorThermalSafetyAsync(
            FreshThermalState(55),
            new ThermalPolicy(),
            TimeSpan.FromMilliseconds(100),
            CancellationToken.None);

        await Assert.ThrowsAsync<TimeoutException>(() => session.Completion.WaitAsync(TimeSpan.FromSeconds(4)));
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => thermalGuard.WaitAsync(TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public async Task Thermal_sensor_exception_stops_the_worker_and_is_reported()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var state = FreshThermalState(55);
        state.ReportSensorFailure(new InvalidOperationException("Sensor failed."));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => session.MonitorThermalSafetyAsync(
            state,
            new ThermalPolicy(),
            TimeSpan.FromMilliseconds(100),
            CancellationToken.None));

        Assert.Equal("Sensor failed.", error.Message);
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Thermal_guard_stops_when_sensor_read_blocks_after_a_fresh_sample()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        using var sensorBlocked = new ManualResetEventSlim();
        using var releaseSensor = new ManualResetEventSlim();
        var state = new ThermalSafetyState(userConsent: true);
        var producer = Task.Factory.StartNew(
            () =>
            {
                state.PublishTemperature(new TemperatureReading(55, DateTimeOffset.UtcNow, "test sensor"));
                sensorBlocked.Set();
                releaseSensor.Wait();
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        try
        {
            Assert.True(sensorBlocked.Wait(TimeSpan.FromSeconds(2)));
            var guard = session.MonitorThermalSafetyAsync(
                state,
                new ThermalPolicy(StaleAfterSeconds: 1),
                TimeSpan.FromMilliseconds(100),
                CancellationToken.None);
            Assert.Equal(ThermalAction.Stop, await guard.WaitAsync(TimeSpan.FromSeconds(2)));
            await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
        }
        finally
        {
            releaseSensor.Set();
            await producer.WaitAsync(TimeSpan.FromSeconds(2));
        }
    }

    [Fact]
    public async Task Power_guard_stops_when_ac_power_is_lost_during_the_session()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var power = new SequencePowerStatusProvider(true, false);

        await session.MonitorAcPowerSafetyAsync(power, TimeSpan.FromMilliseconds(50), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(2));

        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(2, power.ReadCount);
    }

    [Fact]
    public async Task Power_guard_stops_when_ac_power_status_is_unknown()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var power = new SequencePowerStatusProvider(new bool?[] { null });

        await session.MonitorAcPowerSafetyAsync(power, TimeSpan.FromMilliseconds(50), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(2));

        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(1, power.ReadCount);
    }

    [Fact]
    public async Task Power_provider_failure_stops_the_worker_and_is_reported()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var error = new InvalidOperationException("Power status failed.");

        var reportedError = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            session.MonitorAcPowerSafetyAsync(
                new ThrowingPowerStatusProvider(error),
                TimeSpan.FromMilliseconds(50),
                CancellationToken.None));

        Assert.Same(error, reportedError);
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Power_guard_stops_when_status_provider_blocks()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        using var providerStarted = new ManualResetEventSlim();
        using var releaseProvider = new ManualResetEventSlim();
        using var providerFinished = new ManualResetEventSlim();
        var power = new BlockingPowerStatusProvider(providerStarted, releaseProvider, providerFinished);

        try
        {
            var guard = session.MonitorAcPowerSafetyAsync(
                power, TimeSpan.FromMilliseconds(50), CancellationToken.None);
            Assert.True(providerStarted.Wait(TimeSpan.FromSeconds(1)));
            var error = await Assert.ThrowsAsync<TimeoutException>(() =>
                guard.WaitAsync(TimeSpan.FromSeconds(2)));
            Assert.Equal("AC power status provider did not respond within one second.", error.Message);
            await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
        }
        finally
        {
            releaseProvider.Set();
            Assert.True(providerFinished.Wait(TimeSpan.FromSeconds(1)));
        }
    }

    [Fact]
    public async Task Thermal_guard_does_not_miss_a_hot_sample_followed_by_a_cool_sample()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var state = FreshThermalState(55);
        state.PublishTemperature(new TemperatureReading(70, DateTimeOffset.UtcNow, "test sensor"));
        state.PublishTemperature(new TemperatureReading(55, DateTimeOffset.UtcNow, "test sensor"));

        var action = await session.MonitorThermalSafetyAsync(
            state, new ThermalPolicy(), TimeSpan.FromMilliseconds(100), CancellationToken.None);

        Assert.Equal(ThermalAction.ReduceWork, action);
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Thermal_observation_queue_overflow_fails_closed_and_stops_the_worker()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var state = FreshThermalState(55);
        for (var i = 1; i < ThermalSafetyState.ObservationCapacity; i++)
        {
            state.PublishTemperature(new TemperatureReading(55, DateTimeOffset.UtcNow, "test sensor"));
        }

        var error = Assert.Throws<InvalidOperationException>(() =>
            state.PublishTemperature(new TemperatureReading(55, DateTimeOffset.UtcNow, "test sensor")));

        Assert.Equal("Thermal observation queue overflowed; the worker must stop for safety.", error.Message);
        var monitorError = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            session.MonitorThermalSafetyAsync(
                state, new ThermalPolicy(), TimeSpan.FromMilliseconds(100), CancellationToken.None));

        Assert.Same(error, monitorError);
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Sensor_failure_cannot_be_overwritten_before_the_guard_observes_it()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var state = FreshThermalState(55);
        state.ReportSensorFailure(new InvalidOperationException("Sensor failed."));
        Assert.Throws<InvalidOperationException>(() =>
            state.PublishTemperature(new TemperatureReading(55, DateTimeOffset.UtcNow, "test sensor")));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => session.MonitorThermalSafetyAsync(
            state, new ThermalPolicy(), TimeSpan.FromMilliseconds(25), CancellationToken.None));

        Assert.Equal("Sensor failed.", error.Message);
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Sensor_failure_wakes_a_guard_waiting_for_the_next_sample()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var state = FreshThermalState(55);
        var guard = session.MonitorThermalSafetyAsync(
            state, new ThermalPolicy(), TimeSpan.FromSeconds(2), CancellationToken.None);
        await Task.Delay(100);

        state.ReportSensorFailure(new InvalidOperationException("Sensor failed."));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            guard.WaitAsync(TimeSpan.FromSeconds(1)));
        Assert.Equal("Sensor failed.", error.Message);
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Missing_sensor_sample_cannot_be_overwritten_before_the_guard_observes_it()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var state = FreshThermalState(55);
        state.PublishTemperature(null);
        Assert.Throws<InvalidOperationException>(() =>
            state.PublishTemperature(new TemperatureReading(55, DateTimeOffset.UtcNow, "test sensor")));

        var action = await session.MonitorThermalSafetyAsync(
            state, new ThermalPolicy(), TimeSpan.FromMilliseconds(25), CancellationToken.None);

        Assert.Equal(ThermalAction.Stop, action);
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Canceling_the_thermal_guard_stops_the_worker()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        using var cancellation = new CancellationTokenSource();
        var guard = session.MonitorThermalSafetyAsync(
            FreshThermalState(55), new ThermalPolicy(), TimeSpan.FromMilliseconds(25), cancellation.Token);

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => guard.WaitAsync(TimeSpan.FromSeconds(2)));
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Thermal_guard_stops_when_consent_is_revoked()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var state = FreshThermalState(55);
        var guard = session.MonitorThermalSafetyAsync(
            state, new ThermalPolicy(), TimeSpan.FromSeconds(2), CancellationToken.None);

        state.RevokeConsent();

        Assert.Equal(ThermalAction.Stop, await guard.WaitAsync(TimeSpan.FromSeconds(1)));
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Repeated_old_sample_cannot_extend_freshness_when_wall_clock_moves_back()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var clock = new AdjustableTimeProvider();
        var reading = new TemperatureReading(55, clock.GetUtcNow(), "test sensor");
        var state = new ThermalSafetyState(userConsent: true, clock);
        state.PublishTemperature(reading);
        var guard = session.MonitorThermalSafetyAsync(
            state, new ThermalPolicy(StaleAfterSeconds: 1), TimeSpan.FromMilliseconds(25), CancellationToken.None);

        clock.Advance(TimeSpan.FromMilliseconds(600));
        clock.SetUtcNow(reading.Timestamp);
        state.PublishTemperature(reading);
        await Task.Delay(100);
        clock.Advance(TimeSpan.FromMilliseconds(500));

        Assert.Equal(ThermalAction.Stop, await guard.WaitAsync(TimeSpan.FromSeconds(2)));
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task A_new_sample_cannot_hide_a_gap_past_the_freshness_deadline()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var clock = new AdjustableTimeProvider();
        var state = new ThermalSafetyState(userConsent: true, clock);
        state.PublishTemperature(new TemperatureReading(55, clock.GetUtcNow(), "test sensor"));
        var guard = session.MonitorThermalSafetyAsync(
            state, new ThermalPolicy(StaleAfterSeconds: 1), TimeSpan.FromMilliseconds(500), CancellationToken.None);

        clock.Advance(TimeSpan.FromMilliseconds(1100));
        state.PublishTemperature(new TemperatureReading(55, clock.GetUtcNow(), "test sensor"));

        Assert.Equal(ThermalAction.Stop, await guard.WaitAsync(TimeSpan.FromSeconds(2)));
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Freshness_deadline_accounts_for_the_age_at_publication()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var clock = new AdjustableTimeProvider();
        var initialTime = clock.GetUtcNow();
        var state = new ThermalSafetyState(userConsent: true, clock);
        state.PublishTemperature(new TemperatureReading(55, initialTime.AddMilliseconds(-500), "test sensor"));
        var guard = session.MonitorThermalSafetyAsync(
            state, new ThermalPolicy(StaleAfterSeconds: 1), TimeSpan.FromMilliseconds(25), CancellationToken.None);

        clock.Advance(TimeSpan.FromMilliseconds(400));
        clock.SetUtcNow(initialTime);
        await Task.Delay(100);
        clock.Advance(TimeSpan.FromMilliseconds(200));

        Assert.Equal(ThermalAction.Stop, await guard.WaitAsync(TimeSpan.FromSeconds(2)));
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task New_fresh_samples_allow_the_guard_to_continue_until_consent_is_revoked()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));
        var state = FreshThermalState(55);
        var guard = session.MonitorThermalSafetyAsync(
            state, new ThermalPolicy(StaleAfterSeconds: 1), TimeSpan.FromMilliseconds(100), CancellationToken.None);

        for (var i = 0; i < 6; i++)
        {
            await Task.Delay(200);
            state.PublishTemperature(new TemperatureReading(55, DateTimeOffset.UtcNow, "test sensor"));
            Assert.False(guard.IsCompleted);
        }

        state.RevokeConsent();
        Assert.Equal(ThermalAction.Stop, await guard.WaitAsync(TimeSpan.FromSeconds(2)));
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    private static ThermalSafetyState FreshThermalState(double celsius)
    {
        var state = new ThermalSafetyState(userConsent: true);
        state.PublishTemperature(new TemperatureReading(celsius, DateTimeOffset.UtcNow, "test sensor"));
        return state;
    }

    private sealed class SequencePowerStatusProvider(params bool?[] statuses) : IPowerStatusProvider
    {
        private int _readCount;

        public int ReadCount => Volatile.Read(ref _readCount);

        public bool? IsOnAcPower()
        {
            var index = Interlocked.Increment(ref _readCount) - 1;
            return statuses[Math.Min(index, statuses.Length - 1)];
        }
    }

    private sealed class ThrowingPowerStatusProvider(Exception error) : IPowerStatusProvider
    {
        public bool? IsOnAcPower() => throw error;
    }

    private sealed class BlockingPowerStatusProvider(
        ManualResetEventSlim started,
        ManualResetEventSlim release,
        ManualResetEventSlim finished) : IPowerStatusProvider
    {
        public bool? IsOnAcPower()
        {
            started.Set();
            try
            {
                release.Wait();
                return true;
            }
            finally
            {
                finished.Set();
            }
        }
    }

    private sealed class AdjustableTimeProvider : TimeProvider
    {
        private long _utcTicks = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).Ticks;
        private long _timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref _timestamp);
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _utcTicks), TimeSpan.Zero);

        public void Advance(TimeSpan amount)
        {
            Interlocked.Add(ref _timestamp, amount.Ticks);
            Interlocked.Add(ref _utcTicks, amount.Ticks);
        }

        public void SetUtcNow(DateTimeOffset value) => Interlocked.Exchange(ref _utcTicks, value.Ticks);
    }

    private static Task<WindowsWorkerSession> StartWorkerAsync(
        Func<string, string> scriptFactory,
        TimeSpan heartbeatTimeout) =>
        WindowsWorkerSession.StartAsync(
            PowerShellExecutable,
            pipeName => ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", scriptFactory(pipeName)],
            cpuCapPercent: 20,
            heartbeatTimeout,
            CancellationToken.None);

    private static Task<WindowsWorkerSession> StartApplicationWorkerAsync(TimeSpan heartbeatTimeout) =>
        WindowsWorkerSession.StartAsync(
            Path.Combine(AppContext.BaseDirectory, "ArgeusBTCLab.exe"),
            pipeName => [WorkerHeartbeatClient.WorkerModeArgument, pipeName],
            cpuCapPercent: 20,
            heartbeatTimeout,
            CancellationToken.None);

    private static string PowerShellExecutable => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        "WindowsPowerShell",
        "v1.0",
        "powershell.exe");

    private static string HeartbeatScript(string pipeName, ulong firstSequence) =>
        $"$pipe = [IO.Pipes.NamedPipeClientStream]::new('.', '{pipeName}', [IO.Pipes.PipeDirection]::Out); " +
        "$pipe.Connect(); " +
        $"$sequence = [UInt64]{firstSequence}; " +
        "$frame = [byte[]]::new(12); $frame[0]=65; $frame[1]=82; $frame[2]=71; $frame[3]=72; " +
        "while($true) { $sequence++; [Array]::Copy([BitConverter]::GetBytes($sequence),0,$frame,4,8); " +
        "$pipe.Write($frame,0,12); $pipe.Flush(); Start-Sleep -Milliseconds 100 }";

    private static string ConnectOnlyScript(string pipeName) =>
        $"$pipe = [IO.Pipes.NamedPipeClientStream]::new('.', '{pipeName}', [IO.Pipes.PipeDirection]::Out); " +
        "$pipe.Connect(); Start-Sleep -Seconds 30";
}

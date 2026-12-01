using System.IO;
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
        var readings = 0;

        var action = await session.MonitorThermalSafetyAsync(
            () => new TemperatureReading(
                Interlocked.Increment(ref readings) > 1 ? 70 : 65,
                DateTimeOffset.UtcNow,
                "test sensor"),
            () => true,
            new ThermalPolicy(),
            TimeSpan.FromMilliseconds(25),
            CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(ThermalAction.ReduceWork, action);
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Thermal_guard_stops_worker_when_sensor_reading_is_missing()
    {
        using var session = await StartApplicationWorkerAsync(TimeSpan.FromSeconds(3));

        var action = await session.MonitorThermalSafetyAsync(
            () => null,
            () => true,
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
            () => new TemperatureReading(65, DateTimeOffset.UtcNow, "test sensor"),
            () => true,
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
            () => new TemperatureReading(55, DateTimeOffset.UtcNow, "test sensor"),
            () => true,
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
            () => new TemperatureReading(55, DateTimeOffset.UtcNow, "test sensor"),
            () => true,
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
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => session.MonitorThermalSafetyAsync(
            () => throw new InvalidOperationException("Sensor failed."),
            () => true,
            new ThermalPolicy(),
            TimeSpan.FromMilliseconds(100),
            CancellationToken.None));

        Assert.Equal("Sensor failed.", error.Message);
        await session.ProcessExit.WaitAsync(TimeSpan.FromSeconds(1));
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

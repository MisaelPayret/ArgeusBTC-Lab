using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace ArgeusBTC.Desktop.Tests;

public class WindowsJobObjectSupervisorTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Rejects_cpu_caps_outside_one_to_one_hundred_percent(int cpuCapPercent)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Services.WindowsJobObjectSupervisor(cpuCapPercent));
    }

    [Fact]
    public void Stop_terminates_an_assigned_process_within_one_second()
    {
        using var job = new Services.WindowsJobObjectSupervisor(20);
        using var process = job.StartInJob(IdleProcessExecutable, IdleProcessArguments);
        Assert.False(process.HasExited);

        job.Stop();

        Assert.True(process.WaitForExit(1000));
    }

    [Fact]
    public void Disposing_the_job_terminates_its_assigned_process()
    {
        var job = new Services.WindowsJobObjectSupervisor(20);
        using var process = job.StartInJob(IdleProcessExecutable, IdleProcessArguments);
        Assert.False(process.HasExited);

        job.Dispose();

        Assert.True(process.WaitForExit(1000));
    }

    [Fact]
    public void Start_suspended_rejects_nonexistent_executable_without_leaking_a_process()
    {
        using var job = new Services.WindowsJobObjectSupervisor(20);

        Assert.Throws<Win32Exception>(() => job.StartInJob(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "missing-worker.exe"),
            []));
    }

    [Fact]
    public void Stopped_job_rejects_later_worker_start()
    {
        using var job = new Services.WindowsJobObjectSupervisor(20);
        job.Stop();

        Assert.Throws<InvalidOperationException>(() =>
            job.StartInJob(IdleProcessExecutable, IdleProcessArguments));
    }

    private static string IdleProcessExecutable => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell",
            "v1.0",
            "powershell.exe");

    private static string[] IdleProcessArguments =>
        ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", "Start-Sleep -Seconds 30"];
}

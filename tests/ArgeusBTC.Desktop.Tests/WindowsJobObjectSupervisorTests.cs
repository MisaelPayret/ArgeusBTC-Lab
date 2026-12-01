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
        using var process = StartIdleProcess();
        job.Assign(process);

        job.Stop();

        Assert.True(process.WaitForExit(1000));
    }

    [Fact]
    public void Disposing_the_job_terminates_its_assigned_process()
    {
        var job = new Services.WindowsJobObjectSupervisor(20);
        using var process = StartIdleProcess();
        job.Assign(process);

        job.Dispose();

        Assert.True(process.WaitForExit(1000));
    }

    private static Process StartIdleProcess()
    {
        var executable = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell",
            "v1.0",
            "powershell.exe");
        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("-NoLogo");
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-Command");
        startInfo.ArgumentList.Add("Start-Sleep -Seconds 30");

        return Process.Start(startInfo) ?? throw new InvalidOperationException("Failed to start the idle test process.");
    }
}

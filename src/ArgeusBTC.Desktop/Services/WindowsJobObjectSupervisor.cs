using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace ArgeusBTC.Desktop.Services;

internal sealed class WindowsJobObjectSupervisor : IDisposable
{
    private const uint JobObjectLimitActiveProcess = 0x00000008;
    private const uint JobObjectLimitKillOnJobClose = 0x00002000;
    private const uint CpuRateControlEnable = 0x00000001;
    private const uint CpuRateControlHardCap = 0x00000004;
    private const int JobObjectExtendedLimitInformationClass = 9;
    private const int JobObjectCpuRateControlInformationClass = 15;
    private const uint CreateSuspended = 0x00000004;
    private const uint CreateNoWindow = 0x08000000;
    private const uint TerminationExitCode = 1;

    private readonly SafeJobObjectHandle _job;
    private readonly object _sync = new();
    private bool _stopped;
    private bool _disposed;

    public WindowsJobObjectSupervisor(int cpuCapPercent)
    {
        if (cpuCapPercent is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(cpuCapPercent), "CPU cap must be between 1 and 100 percent.");
        }

        _job = NativeMethods.CreateJobObject(IntPtr.Zero, null);
        if (_job.IsInvalid)
        {
            _job.Dispose();
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        try
        {
            var limits = new JobObjectExtendedLimitInformation
            {
                BasicLimitInformation = new JobObjectBasicLimitInformation
                {
                    LimitFlags = JobObjectLimitActiveProcess | JobObjectLimitKillOnJobClose,
                    ActiveProcessLimit = 1,
                },
            };
            SetInformation(limits);

            var cpuRate = new JobObjectCpuRateControlInformation
            {
                ControlFlags = CpuRateControlEnable | CpuRateControlHardCap,
                CpuRate = (uint)(cpuCapPercent * 100),
            };
            SetInformation(cpuRate);
        }
        catch
        {
            _job.Dispose();
            throw;
        }
    }

    public Process StartInJob(
        string executablePath,
        IReadOnlyList<string> arguments,
        string? workingDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        ArgumentNullException.ThrowIfNull(arguments);
        if (!Path.IsPathFullyQualified(executablePath))
        {
            throw new ArgumentException("The worker executable path must be absolute.", nameof(executablePath));
        }
        if (workingDirectory is not null && !Path.IsPathFullyQualified(workingDirectory))
        {
            throw new ArgumentException("The worker working directory must be absolute.", nameof(workingDirectory));
        }

        var commandLine = BuildCommandLine(executablePath, arguments);
        var mutableCommandLine = new StringBuilder(commandLine);
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_stopped)
            {
                throw new InvalidOperationException("The job has already been stopped.");
            }

            var startupInfo = new StartupInfo
            {
                Size = (uint)Marshal.SizeOf<StartupInfo>(),
            };
            if (!NativeMethods.CreateProcess(
                    executablePath,
                    mutableCommandLine,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    false,
                    CreateSuspended | CreateNoWindow,
                    IntPtr.Zero,
                    workingDirectory,
                    ref startupInfo,
                    out var processInformation))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            using var processHandle = new SafeProcessHandle(processInformation.Process, true);
            using var threadHandle = new SafeThreadHandle(processInformation.Thread, true);
            if (!NativeMethods.AssignProcessToJobObject(_job, processHandle))
            {
                var error = Marshal.GetLastWin32Error();
                NativeMethods.TerminateProcess(processHandle, TerminationExitCode);
                throw new Win32Exception(error);
            }

            var previousSuspendCount = NativeMethods.ResumeThread(threadHandle);
            if (previousSuspendCount != 1)
            {
                var error = previousSuspendCount == uint.MaxValue ? Marshal.GetLastWin32Error() : 0;
                NativeMethods.TerminateProcess(processHandle, TerminationExitCode);
                if (error != 0)
                {
                    throw new Win32Exception(error);
                }

                throw new InvalidOperationException("Worker process did not have the expected suspended state.");
            }

            try
            {
                return Process.GetProcessById((int)processInformation.ProcessId);
            }
            catch
            {
                NativeMethods.TerminateProcess(processHandle, TerminationExitCode);
                throw;
            }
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

            if (!NativeMethods.TerminateJobObject(_job, TerminationExitCode))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            _stopped = true;
        }
    }

    public async Task MonitorHeartbeatsAsync(
        Stream heartbeatStream,
        TimeSpan heartbeatTimeout,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(heartbeatStream);
        if (!heartbeatStream.CanRead)
        {
            throw new ArgumentException("Heartbeat stream must be readable.", nameof(heartbeatStream));
        }
        if (heartbeatTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(heartbeatTimeout));
        }

        var frame = new byte[WorkerHeartbeatProtocol.FrameLength];
        ulong expectedSequence = 1;
        while (true)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(heartbeatTimeout);
            try
            {
                await ReadFrameAsync(heartbeatStream, frame, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException error) when (!cancellationToken.IsCancellationRequested)
            {
                var timeoutError = new TimeoutException("Worker heartbeat timed out.", error);
                StopAfterHeartbeatFailure(timeoutError);
                throw timeoutError;
            }
            catch (EndOfStreamException error)
            {
                StopAfterHeartbeatFailure(error);
                throw;
            }
            catch (IOException error)
            {
                StopAfterHeartbeatFailure(error);
                throw;
            }

            if (!WorkerHeartbeatProtocol.TryRead(frame, out var sequence) ||
                sequence != expectedSequence ||
                sequence == ulong.MaxValue)
            {
                var error = new InvalidDataException("Worker heartbeat frame or sequence is invalid.");
                StopAfterHeartbeatFailure(error);
                throw error;
            }

            expectedSequence++;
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
            _job.Dispose();
        }
    }

    private void SetInformation(JobObjectExtendedLimitInformation information)
    {
        if (!NativeMethods.SetInformationJobObject(
                _job,
                JobObjectExtendedLimitInformationClass,
                ref information,
                (uint)Marshal.SizeOf<JobObjectExtendedLimitInformation>()))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    private void SetInformation(JobObjectCpuRateControlInformation information)
    {
        if (!NativeMethods.SetInformationJobObject(
                _job,
                JobObjectCpuRateControlInformationClass,
                ref information,
                (uint)Marshal.SizeOf<JobObjectCpuRateControlInformation>()))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    private static string BuildCommandLine(string executablePath, IReadOnlyList<string> arguments)
    {
        var commandLine = new StringBuilder();
        AppendQuotedArgument(commandLine, executablePath);
        foreach (var argument in arguments)
        {
            if (argument is null)
            {
                throw new ArgumentException("Worker arguments cannot contain null values.", nameof(arguments));
            }

            commandLine.Append(' ');
            AppendQuotedArgument(commandLine, argument);
            if (commandLine.Length >= 32_767)
            {
                throw new ArgumentException("Worker command line exceeds the Windows limit.", nameof(arguments));
            }
        }

        if (commandLine.Length >= 32_767)
        {
            throw new ArgumentException("Worker command line exceeds the Windows limit.", nameof(arguments));
        }

        return commandLine.ToString();
    }

    private static void AppendQuotedArgument(StringBuilder commandLine, string argument)
    {
        commandLine.Append('"');
        var backslashes = 0;
        foreach (var character in argument)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }

            if (character == '"')
            {
                commandLine.Append('\\', checked(backslashes * 2 + 1));
                commandLine.Append('"');
            }
            else
            {
                commandLine.Append('\\', backslashes);
                commandLine.Append(character);
            }

            backslashes = 0;
        }

        commandLine.Append('\\', checked(backslashes * 2));
        commandLine.Append('"');
    }

    private static async Task ReadFrameAsync(Stream stream, byte[] frame, CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < frame.Length)
        {
            var read = await stream.ReadAsync(frame.AsMemory(offset), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                throw new EndOfStreamException("Worker heartbeat stream closed.");
            }

            offset += read;
        }
    }

    private void StopAfterHeartbeatFailure(Exception failure)
    {
        try
        {
            Stop();
        }
        catch (Exception stopError) when (stopError is Win32Exception or ObjectDisposedException)
        {
            throw new AggregateException("Heartbeat failed and the worker could not be stopped.", failure, stopError);
        }
    }

    private sealed class SafeJobObjectHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        private SafeJobObjectHandle() : base(true)
        {
        }

        protected override bool ReleaseHandle() => NativeMethods.CloseHandle(handle);
    }

    private sealed class SafeThreadHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeThreadHandle(IntPtr handle, bool ownsHandle) : base(ownsHandle) => SetHandle(handle);

        protected override bool ReleaseHandle() => NativeMethods.CloseHandle(handle);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public uint Size;
        public IntPtr Reserved;
        public IntPtr Desktop;
        public IntPtr Title;
        public uint X;
        public uint Y;
        public uint XSize;
        public uint YSize;
        public uint XCountChars;
        public uint YCountChars;
        public uint FillAttribute;
        public uint Flags;
        public ushort ShowWindow;
        public ushort Reserved2;
        public IntPtr Reserved2Pointer;
        public IntPtr StandardInput;
        public IntPtr StandardOutput;
        public IntPtr StandardError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr Process;
        public IntPtr Thread;
        public uint ProcessId;
        public uint ThreadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInformation
    {
        public JobObjectBasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectCpuRateControlInformation
    {
        public uint ControlFlags;
        public uint CpuRate;
    }

    private static class NativeMethods
    {
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateJobObjectW", SetLastError = true)]
        internal static extern SafeJobObjectHandle CreateJobObject(IntPtr jobAttributes, string? name);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateProcessW", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CreateProcess(
            string applicationName,
            StringBuilder commandLine,
            IntPtr processAttributes,
            IntPtr threadAttributes,
            [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
            uint creationFlags,
            IntPtr environment,
            string? currentDirectory,
            ref StartupInfo startupInfo,
            out ProcessInformation processInformation);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetInformationJobObject(
            SafeJobObjectHandle job,
            int informationClass,
            ref JobObjectExtendedLimitInformation information,
            uint informationLength);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "SetInformationJobObject")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetInformationJobObject(
            SafeJobObjectHandle job,
            int informationClass,
            ref JobObjectCpuRateControlInformation information,
            uint informationLength);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool TerminateJobObject(SafeJobObjectHandle job, uint exitCode);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern uint ResumeThread(SafeThreadHandle thread);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool AssignProcessToJobObject(SafeJobObjectHandle job, SafeProcessHandle process);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool TerminateProcess(SafeProcessHandle process, uint exitCode);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CloseHandle(IntPtr handle);
    }
}

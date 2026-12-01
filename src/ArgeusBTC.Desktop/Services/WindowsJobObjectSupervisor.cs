using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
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

    public void Assign(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_stopped)
            {
                throw new InvalidOperationException("The job has already been stopped.");
            }

            if (!NativeMethods.AssignProcessToJobObject(_job, process.SafeHandle))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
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

    private sealed class SafeJobObjectHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        private SafeJobObjectHandle() : base(true)
        {
        }

        protected override bool ReleaseHandle() => NativeMethods.CloseHandle(handle);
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
        internal static extern bool AssignProcessToJobObject(SafeJobObjectHandle job, SafeProcessHandle process);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool TerminateJobObject(SafeJobObjectHandle job, uint exitCode);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CloseHandle(IntPtr handle);
    }
}

using System.Runtime.InteropServices;
using ArgeusBTC.Core.Engine;

namespace ArgeusBTC.Desktop.Services;

internal sealed class WindowsPowerStatusProvider : IPowerStatusProvider
{
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    public bool? IsOnAcPower()
    {
        if (!GetSystemPowerStatus(out var status))
        {
            return null;
        }

        return status.AcLineStatus switch
        {
            0 => false,
            1 => true,
            _ => null,
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte AcLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }
}

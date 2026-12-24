using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using Windows.Devices.Power;

namespace Percentage.App.Services;

/// <summary>
///     Reads the OS battery state: pulls a snapshot from the Win32
///     <c>GetSystemPowerStatus</c> function together with
///     <see cref="Battery.AggregateBattery" />'s <see cref="BatteryReport" /> so both legs read in
///     lockstep on each refresh.
/// </summary>
internal static partial class SystemBatterySource
{
    /// <summary>Reads one synchronised <see cref="BatteryReadings" /> snapshot.</summary>
    /// <exception cref="Win32Exception">Windows could not report the power status.</exception>
    public static BatteryReadings Read()
    {
        if (!GetSystemPowerStatus(out var powerStatus))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        var report = Battery.AggregateBattery.GetReport();

        return new BatteryReadings(
            ToChargeStatus(powerStatus.BatteryFlag, powerStatus.BatteryLifePercent),
            (PowerLineStatus)powerStatus.AcLineStatus,
            powerStatus.BatteryLifePercent / 100f,
            powerStatus.BatteryLifeTime,
            report.ChargeRateInMilliwatts,
            report.FullChargeCapacityInMilliwattHours,
            report.RemainingCapacityInMilliwattHours,
            report.DesignCapacityInMilliwattHours);
    }

    /// <summary>
    ///     Returns the charge status flags, or <see cref="BatteryChargeStatus.Unknown" /> when there is
    ///     a battery but Windows does not know its percentage, which it reports as 255.
    /// </summary>
    internal static BatteryChargeStatus ToChargeStatus(byte batteryFlag, byte batteryLifePercent)
    {
        var status = (BatteryChargeStatus)batteryFlag;
        return batteryLifePercent == byte.MaxValue && status != BatteryChargeStatus.NoSystemBattery
            ? BatteryChargeStatus.Unknown
            : status;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out SystemPowerStatus status);

    /// <summary>The Win32 <c>SYSTEM_POWER_STATUS</c> structure.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte AcLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }
}

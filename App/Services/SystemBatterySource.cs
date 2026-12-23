using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using Windows.Devices.Power;

namespace Percentage.App.Services;

/// <summary>
///     Default <see cref="IBatterySource" />: pulls a snapshot from the Win32
///     <c>GetSystemPowerStatus</c> function together with
///     <see cref="Battery.AggregateBattery" />'s <see cref="BatteryReport" /> so both legs read in
///     lockstep on each refresh.
/// </summary>
internal sealed partial class SystemBatterySource : IBatterySource
{
    private SystemBatterySource()
    {
    }

    /// <summary>Singleton instance; the source is stateless so a single shared reader is enough.</summary>
    public static SystemBatterySource Instance { get; } = new();

    /// <summary>Reads one synchronised <see cref="BatteryReadings" /> snapshot.</summary>
    /// <exception cref="Win32Exception">Windows could not report the power status.</exception>
    public BatteryReadings Read()
    {
        if (!GetSystemPowerStatus(out var powerStatus))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        var report = Battery.AggregateBattery.GetReport();

        return new BatteryReadings(
            (BatteryChargeStatus)powerStatus.BatteryFlag,
            (PowerLineStatus)powerStatus.AcLineStatus,
            ToLifeFraction(powerStatus.BatteryLifePercent),
            powerStatus.BatteryLifeTime,
            report.ChargeRateInMilliwatts,
            report.FullChargeCapacityInMilliwattHours,
            report.RemainingCapacityInMilliwattHours,
            report.DesignCapacityInMilliwattHours);
    }

    /// <summary>
    ///     Converts the Win32 battery percentage to a 0.0 - 1.0 fraction. Windows reports 255 when the
    ///     percentage is unknown, which is capped at 1.0.
    /// </summary>
    internal static float ToLifeFraction(byte batteryLifePercent) => Math.Min(batteryLifePercent / 100f, 1f);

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

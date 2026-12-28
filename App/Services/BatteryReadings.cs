using System.Windows;

namespace Percentage.App.Services;

/// <summary>
///     Plain-data snapshot of the operating-system battery state at a single instant. Decoupled from
///     the Win32 <c>GetSystemPowerStatus</c> function and
///     <c>Windows.Devices.Power.Battery.AggregateBattery</c> so the evaluator can be unit tested
///     without a live OS battery.
/// </summary>
/// <param name="ChargeStatus">Charge status flags from <c>GetSystemPowerStatus</c>.</param>
/// <param name="LineStatus">AC vs battery from <c>GetSystemPowerStatus</c>.</param>
/// <param name="BatteryLifePercent">0.0 - 1.0 fraction of remaining capacity; meaningless when there is no battery or its state is unknown.</param>
/// <param name="BatteryLifeRemainingSeconds">Seconds remaining as reported by Windows; 0 / -1 when unknown.</param>
/// <param name="ChargeRateInMilliwatts">
///     Aggregate charge rate (positive = charging, 0 = idle, &lt;0 = discharging); null
///     when not reported.
/// </param>
/// <param name="FullChargeCapacityInMilliwattHours">Full charge capacity; null when not reported.</param>
/// <param name="RemainingCapacityInMilliwattHours">Remaining charge capacity; null when not reported.</param>
/// <param name="DesignCapacityInMilliwattHours">Battery design capacity; null when not reported.</param>
internal readonly record struct BatteryReadings(
    BatteryChargeStatus ChargeStatus,
    PowerLineStatus LineStatus,
    float BatteryLifePercent,
    int BatteryLifeRemainingSeconds,
    int? ChargeRateInMilliwatts,
    int? FullChargeCapacityInMilliwattHours,
    int? RemainingCapacityInMilliwattHours,
    int? DesignCapacityInMilliwattHours)
{
    /// <summary>Full charge capacity as a fraction of the design capacity, at most 1; null when not reported.</summary>
    public double? Health =>
        FullChargeCapacityInMilliwattHours is { } full && DesignCapacityInMilliwattHours is { } design and > 0
            ? Math.Min(1, (double)full / design)
            : null;

    /// <summary>Until the battery is empty; null when not known.</summary>
    public TimeSpan? TimeRemaining
    {
        get
        {
            if (BatteryLifeRemainingSeconds > 0)
            {
                return TimeSpan.FromSeconds(BatteryLifeRemainingSeconds);
            }

            // Windows does not know it right after the charger is disconnected, and on some PCs never. A rate close
            // to 0 would give weeks.
            return LineStatus != PowerLineStatus.Online && ChargeRateInMilliwatts is < 0 and var rate &&
                   RemainingCapacityInMilliwattHours is > 0 and var remaining &&
                   remaining / -(double)rate is < 100 and var hours
                ? TimeSpan.FromHours(hours)
                : null;
        }
    }

    /// <summary>How long a full battery lasts at the current use; null when the remaining time is not known.</summary>
    public TimeSpan? TimeWhenFull =>
        TimeRemaining is { } time && BatteryLifePercent is > 0 and <= 1
            // Rounded, because 0.8f is not exactly 0.8 and 5 hours would show as 4 hours 59 minutes.
            ? TimeSpan.FromSeconds(Math.Round(time.TotalSeconds / BatteryLifePercent))
            : null;
}
